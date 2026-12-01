using Microsoft.EntityFrameworkCore;
using TrainingLog.Core.Data;
using TrainingLog.Core.Models;

namespace TrainingLog.Core.Repositories;

public sealed class TrainingPlanRepository(IDbContextFactory<TrainingLogDbContext> contextFactory)
    : ITrainingPlanRepository
{
    /// <summary>Имя таблицы для сверки отказа по уникальности наименования.</summary>
    private const string TrainingPlansTableName = "TrainingPlans";

    public async Task<IReadOnlyList<TrainingPlan>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Порядок выполнения лежит в строках связи, поэтому состав упорядочивается и при
        // выборке, а не только при показе: иначе показ зависел бы от того, как база вернула
        // строки.
        var plans = await context.TrainingPlans
            .AsNoTracking()
            .Include(plan => plan.PlanExercises.OrderBy(link => link.Order))
                .ThenInclude(link => link.Exercise)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var plan in plans)
        {
            NormalizeOrder(plan);
        }

        return plans;
    }

    /// <summary>Проставляет строкам связи номера с единицы без пропусков.</summary>
    /// <remarks>
    /// Каскадное удаление упражнения убирает его строку связи, но номера у оставшихся не трогает:
    /// в плане из двух упражнений после удаления первого у второго остаётся номер 2. Чинить это
    /// записью в чужую таблицу не хочется — упражнения тогда должны знать про планы, — поэтому
    /// плотность восстанавливается при чтении, а настоящей опорой порядка остаётся
    /// последовательность строк. Второй ключ сортировки — идентификатор упражнения: без него две
    /// строки с одинаковым номером переставлялись бы произвольно.
    /// </remarks>
    private static void NormalizeOrder(TrainingPlan plan)
    {
        var order = 1;

        foreach (var link in plan.PlanExercises.OrderBy(link => link.Order).ThenBy(link => link.ExerciseId))
        {
            link.Order = order++;
        }
    }

    public async Task<AddTrainingPlanOutcome> AddAsync(TrainingPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var name = plan.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return AddTrainingPlanOutcome.NameIsEmpty;
        }

        if (await ExistsByNameAsync(name, excludeId: null, cancellationToken).ConfigureAwait(false))
        {
            return AddTrainingPlanOutcome.DuplicateName;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var exercises = await ResolveExistingAsync(context, plan, cancellationToken).ConfigureAwait(false);

        var parentCheck = await CheckParentAsync(context, plan.Id, plan.ParentPlanId, cancellationToken)
            .ConfigureAwait(false);

        if (parentCheck != ParentCheck.Ok)
        {
            return parentCheck == ParentCheck.ParentNotFound
                ? AddTrainingPlanOutcome.ParentNotFound
                : AddTrainingPlanOutcome.InvalidParent;
        }

        plan.Name = name;
        ReplaceExercises(plan, exercises);
        context.TrainingPlans.Add(plan);
        context.Entry(plan)
            .Property(TrainingLogDbContext.NameKeyPropertyName)
            .CurrentValue = TrainingLogDbContext.NormalizeNameKey(name);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (
            SqliteConstraintErrors.IsUniqueViolation(
                exception,
                TrainingPlansTableName,
                TrainingLogDbContext.NameKeyPropertyName))
        {
            // Предварительная проверка могла разойтись с базой: ту же проверку из другого окна
            // или процесса успели выполнить раньше. Уникальный индекс — последний рубеж.
            return AddTrainingPlanOutcome.DuplicateName;
        }

        return AddTrainingPlanOutcome.Added;
    }

    public async Task<UpdateTrainingPlanOutcome> UpdateAsync(
        TrainingPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var name = plan.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return UpdateTrainingPlanOutcome.NameIsEmpty;
        }

        if (await ExistsByNameAsync(name, plan.Id, cancellationToken).ConfigureAwait(false))
        {
            return UpdateTrainingPlanOutcome.DuplicateName;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var stored = await context.TrainingPlans
            .Include(p => p.PlanExercises)
            .FirstOrDefaultAsync(p => p.Id == plan.Id, cancellationToken)
            .ConfigureAwait(false);

        if (stored is null)
        {
            return UpdateTrainingPlanOutcome.NotFound;
        }

        var exercises = await ResolveExistingAsync(context, plan, cancellationToken).ConfigureAwait(false);

        var parentCheck = await CheckParentAsync(context, stored.Id, plan.ParentPlanId, cancellationToken)
            .ConfigureAwait(false);

        if (parentCheck != ParentCheck.Ok)
        {
            return parentCheck == ParentCheck.ParentNotFound
                ? UpdateTrainingPlanOutcome.ParentNotFound
                : UpdateTrainingPlanOutcome.InvalidParent;
        }

        stored.Name = name;
        stored.ParentPlanId = plan.ParentPlanId;
        context.Entry(stored)
            .Property(TrainingLogDbContext.NameKeyPropertyName)
            .CurrentValue = TrainingLogDbContext.NormalizeNameKey(name);
        ReplaceExercises(stored, exercises);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (
            SqliteConstraintErrors.IsUniqueViolation(
                exception,
                TrainingPlansTableName,
                TrainingLogDbContext.NameKeyPropertyName))
        {
            return UpdateTrainingPlanOutcome.DuplicateName;
        }

        plan.Name = name;

        return UpdateTrainingPlanOutcome.Updated;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var stored = await context.TrainingPlans
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (stored is null)
        {
            return false;
        }

        // Строки связи удалятся каскадом от самой базы: в модели за это отвечает
        // DeleteBehavior.Cascade на обоих внешних ключах, заданный в TrainingLogDbContext.
        context.TrainingPlans.Remove(stored);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return true;
    }

    public async Task<bool> ExistsByNameAsync(
        string name,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var key = TrainingLogDbContext.NormalizeNameKey(name.Trim());

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        return await context.TrainingPlans
            .AsNoTracking()
            .AnyAsync(
                p => p.Id != excludeId
                     && EF.Property<string>(p, TrainingLogDbContext.NameKeyPropertyName) == key,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Исход проверки базового плана.</summary>
    private enum ParentCheck
    {
        Ok,
        ParentNotFound,
        InvalidParent,
    }

    /// <summary>
    /// Базовый план <c>null</c> — ок; иначе он должен существовать, быть положительным, не
    /// совпадать с самим планом и не замыкать цикл по цепочке «на основе». Сопоставление при
    /// этом читает ровно один уровень; проверка лишь держит данные целостными.
    /// </summary>
    private static async Task<ParentCheck> CheckParentAsync(
        TrainingLogDbContext context,
        int entityId,
        int? parentId,
        CancellationToken cancellationToken)
    {
        if (parentId is null)
        {
            return ParentCheck.Ok;
        }

        if (parentId is not > 0 || parentId == entityId)
        {
            return ParentCheck.InvalidParent;
        }

        var parents = await context.TrainingPlans
            .AsNoTracking()
            .Select(plan => new { plan.Id, plan.ParentPlanId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byId = parents.ToDictionary(item => item.Id, item => item.ParentPlanId);

        if (!byId.ContainsKey(parentId.Value))
        {
            return ParentCheck.ParentNotFound;
        }

        return InheritanceRules.WouldCreateCycle(entityId, parentId.Value, id => byId.GetValueOrDefault(id))
            ? ParentCheck.InvalidParent
            : ParentCheck.Ok;
    }

    /// <summary>
    /// Находит в справочнике те упражнения, на которые ссылается план, и возвращает их в том же
    /// порядке. Упражнение, удалённое из справочника, пока открыто окно правки, молча выпадает
    /// из состава: блокировать сохранение плана из-за чужого окна нельзя, а порядок оставшихся
    /// сохраняется — иначе перестановка, сделанная в окне, потеряла бы смысл.
    /// </summary>
    private static async Task<List<Exercise>> ResolveExistingAsync(
        TrainingLogDbContext context,
        TrainingPlan plan,
        CancellationToken cancellationToken)
    {
        // Порядок приходит из ссылок плана, а не из коллекции: коллекция не упорядочена.
        // Группировка идёт по упражнению из ссылки, а не по свойству ExerciseId: до того как
        // сущности взял контекст, внешний ключ в связи ещё равен нулю, и группировка по нему
        // схлопнула бы все упражнения плана в одну строку.
        var requested = plan.PlanExercises
            .Where(link => link.Exercise is not null && link.Exercise.Id > 0)
            .GroupBy(link => link.Exercise.Id)
            .Select(group => (Id: group.Key, Order: group.Min(link => link.Order)))
            .OrderBy(item => item.Order)
            .Select(item => item.Id)
            .ToArray();

        if (requested.Length == 0)
        {
            return [];
        }

        var found = await context.Exercises
            .Where(exercise => requested.Contains(exercise.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byId = found.ToDictionary(exercise => exercise.Id);
        var resolved = new List<Exercise>(requested.Length);

        foreach (var id in requested)
        {
            if (byId.TryGetValue(id, out var exercise))
            {
                resolved.Add(exercise);
            }
        }

        return resolved;
    }

    /// <summary>
    /// Переписывает состав плана, перенумеровывая упражнения с единицы по порядку, в котором
    /// они переданы: номера приходят из окна правки, где пользователь двигал упражнения
    /// кнопками, и там могли остаться пропуски и совпадения.
    /// </summary>
    private static void ReplaceExercises(TrainingPlan plan, IEnumerable<Exercise> exercises)
    {
        // Коллекция заменяется на месте, а не присваивается заново: у отслеживаемой навигации
        // EF не должно меняться сам экземпляр коллекции.
        plan.PlanExercises.Clear();

        var order = 1;

        foreach (var exercise in exercises)
        {
            plan.PlanExercises.Add(new PlanExercise { Exercise = exercise, Order = order++ });
        }
    }
}
