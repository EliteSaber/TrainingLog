using Microsoft.EntityFrameworkCore;
using TrainingLog.Core.Data;
using TrainingLog.Core.Models;

namespace TrainingLog.Core.Repositories;

public sealed class ExerciseRepository(IDbContextFactory<TrainingLogDbContext> contextFactory) : IExerciseRepository
{
    /// <summary>Имя таблицы для сверки отказа по уникальности наименования.</summary>
    private const string ExercisesTableName = "Exercises";

    /// <inheritdoc />
    public event EventHandler? Changed;

    public async Task<IReadOnlyList<Exercise>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        return await context.Exercises
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<AddExerciseOutcome> AddAsync(Exercise exercise, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(exercise);

        var name = exercise.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return AddExerciseOutcome.NameIsEmpty;
        }

        if (await ExistsByNameAsync(name, excludeId: null, cancellationToken).ConfigureAwait(false))
        {
            return AddExerciseOutcome.DuplicateName;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var parentCheck = await CheckParentAsync(context, exercise.Id, exercise.ParentExerciseId, cancellationToken)
            .ConfigureAwait(false);

        if (parentCheck != ParentCheck.Ok)
        {
            return parentCheck == ParentCheck.ParentNotFound
                ? AddExerciseOutcome.ParentNotFound
                : AddExerciseOutcome.InvalidParent;
        }

        exercise.Name = name;
        context.Exercises.Add(exercise);
        context.Entry(exercise).Property(TrainingLogDbContext.NameKeyPropertyName).CurrentValue = TrainingLogDbContext.NormalizeNameKey(name);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (
            SqliteConstraintErrors.IsUniqueViolation(
                exception,
                ExercisesTableName,
                TrainingLogDbContext.NameKeyPropertyName))
        {
            // Предварительная проверка могла разойтись с базой: ту же проверку из другого окна
            // или процесса успели выполнить раньше. Уникальный индекс — последний рубеж.
            return AddExerciseOutcome.DuplicateName;
        }

        NotifyChanged();

        return AddExerciseOutcome.Added;
    }

    public async Task<UpdateExerciseOutcome> UpdateAsync(Exercise exercise, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(exercise);

        var name = exercise.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return UpdateExerciseOutcome.NameIsEmpty;
        }

        if (await ExistsByNameAsync(name, exercise.Id, cancellationToken).ConfigureAwait(false))
        {
            return UpdateExerciseOutcome.DuplicateName;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var stored = await context.Exercises
            .FirstOrDefaultAsync(e => e.Id == exercise.Id, cancellationToken)
            .ConfigureAwait(false);

        if (stored is null)
        {
            return UpdateExerciseOutcome.NotFound;
        }

        var parentCheck = await CheckParentAsync(context, stored.Id, exercise.ParentExerciseId, cancellationToken)
            .ConfigureAwait(false);

        if (parentCheck != ParentCheck.Ok)
        {
            return parentCheck == ParentCheck.ParentNotFound
                ? UpdateExerciseOutcome.ParentNotFound
                : UpdateExerciseOutcome.InvalidParent;
        }

        stored.Name = name;
        stored.ParentExerciseId = exercise.ParentExerciseId;
        context.Entry(stored).Property(TrainingLogDbContext.NameKeyPropertyName).CurrentValue = TrainingLogDbContext.NormalizeNameKey(name);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (
            SqliteConstraintErrors.IsUniqueViolation(
                exception,
                ExercisesTableName,
                TrainingLogDbContext.NameKeyPropertyName))
        {
            return UpdateExerciseOutcome.DuplicateName;
        }

        exercise.Name = name;
        exercise.ParentExerciseId = stored.ParentExerciseId;

        NotifyChanged();

        return UpdateExerciseOutcome.Updated;
    }
    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var stored = await context.Exercises
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (stored is null)
        {
            return false;
        }

        context.Exercises.Remove(stored);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        NotifyChanged();

        return true;
    }

    public async Task<ImportExercisesOutcome> ImportAsync(
        IReadOnlyList<string> names,
        bool replaceExisting,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(names);

        // То же правило, что в окне импорта: если что-то отброшено, запись не начинается. Иначе
        // файл с одной плохой строкой записался бы частично, и пользователь об этом не узнал бы.
        var accepted = ExerciseImportRules.Read(names);

        if (accepted.Count == 0)
        {
            return ImportExercisesOutcome.NothingToImport;
        }

        if (accepted.Count != names.Count)
        {
            return ImportExercisesOutcome.InvalidName;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var transaction = await context.Database
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);

            if (replaceExisting)
            {
                context.Exercises.RemoveRange(
                    await context.Exercises.ToListAsync(cancellationToken).ConfigureAwait(false));

                // Отдельным сохранением: порядок команд внутри одного SaveChanges такой, что вставка
                // идёт раньше удаления, а упражнение с тем же названием из файла упёрлось бы в
                // уникальный индекс прежнего. Транзакция держит обе части вместе — отказ на
                // вставке не оставил бы справочник пустым.
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            foreach (var name in accepted)
            {
                var exercise = new Exercise { Name = name };
                context.Exercises.Add(exercise);
                context.Entry(exercise).Property(TrainingLogDbContext.NameKeyPropertyName).CurrentValue =
                    TrainingLogDbContext.NormalizeNameKey(name);
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (
            SqliteConstraintErrors.IsUniqueViolation(
                exception,
                ExercisesTableName,
                TrainingLogDbContext.NameKeyPropertyName))
        {
            // Тот же уникальный индекс, что у добавления: предварительная проверка разошлась с
            // базой — файл открыт в двух окнах или упражнение добавили, пока окно импорта ждало.
            return ImportExercisesOutcome.DuplicateName;
        }

        NotifyChanged();

        return ImportExercisesOutcome.Imported;
    }

    public async Task<bool> ExistsByNameAsync(
        string name,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var key = TrainingLogDbContext.NormalizeNameKey(name.Trim());

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        return await context.Exercises
            .AsNoTracking()
            .AnyAsync(
                e => e.Id != excludeId
                     && EF.Property<string>(e, TrainingLogDbContext.NameKeyPropertyName) == key,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Исход проверки родительского упражнения.</summary>
    private enum ParentCheck
    {
        Ok,
        ParentNotFound,
        InvalidParent,
    }

    /// <summary>
    /// Родитель <c>null</c> — ок; иначе он должен существовать, быть положительным, не совпадать
    /// с самим упражнением и не замыкать цикл по цепочке родителей. Сопоставление при этом
    /// читает ровно один уровень; проверка лишь держит данные целостными.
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

        var parents = await context.Exercises
            .AsNoTracking()
            .Select(exercise => new { exercise.Id, exercise.ParentExerciseId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byId = parents.ToDictionary(item => item.Id, item => item.ParentExerciseId);

        if (!byId.ContainsKey(parentId.Value))
        {
            return ParentCheck.ParentNotFound;
        }

        return InheritanceRules.WouldCreateCycle(entityId, parentId.Value, id => byId.GetValueOrDefault(id))
            ? ParentCheck.InvalidParent
            : ParentCheck.Ok;
    }
}
