using Microsoft.EntityFrameworkCore;
using TrainingLog.Core.Data;
using TrainingLog.Core.Models;

namespace TrainingLog.Core.Repositories;

public sealed class TrainingSessionRepository(IDbContextFactory<TrainingLogDbContext> contextFactory)
    : ITrainingSessionRepository
{
    /// <summary>Нужна, чтобы отличить отказ по дате от отказа по другой причине.</summary>
    private const string SessionsTableName = "TrainingSessions";

    public async Task<IReadOnlyList<TrainingSession>> GetAsync(
        DateOnly? fromInclusive = null,
        DateOnly? toInclusive = null,
        int? count = null,
        CancellationToken cancellationToken = default)
    {
        // Отрицательный лимит в SQLite значил бы «без лимита», а ноль — пустую выборку.
        // Решение принимается здесь, до базы: значение приходит из поля окна.
        if (count is <= 0)
        {
            return [];
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Порядок выполнения и порядок подходов задаются при записи, а при выборке только
        // читаются: иначе показ зависел бы от того, как база вернула строки.
        var query = Readable(context.TrainingSessions.AsNoTracking());

        if (fromInclusive is { } from)
        {
            query = query.Where(session => session.Date >= from);
        }

        if (toInclusive is { } to)
        {
            query = query.Where(session => session.Date <= to);
        }

        // Take строго после сортировки: лимит означает «последние N внутри периода», а не
        // «первые N, попавшие в фильтр». Раздельный запрос убирает дублирование колонок
        // упражнений по подходам; дата уникальна, поэтому порядок однозначен и для Take.
        IQueryable<TrainingSession> ordered = query.OrderByDescending(session => session.Date);

        if (count is { } limit)
        {
            ordered = ordered.Take(limit);
        }

        return await ordered
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<IReadOnlyList<TrainingSession>> GetLatestAsync(
        int count,
        CancellationToken cancellationToken = default) =>
        GetAsync(count: count, cancellationToken: cancellationToken);

    public async Task<TrainingSession?> GetByDateAsync(
        DateOnly targetDate,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        return await Readable(context.TrainingSessions.AsNoTracking())
            .FirstOrDefaultAsync(session => session.Date == targetDate, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TrainingSession?> GetPreviousByPlanAsync(
        int planId,
        DateOnly before,
        CancellationToken cancellationToken = default)
    {
        // План без идентификатора ещё не сохранён, а значит и в журнале он быть не может:
        // запрос по нулевому идентификатору вернул бы первую запись без плана.
        if (planId <= 0)
        {
            return null;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Плановое совпадение прямое и симметричное, один уровень, без транзитивности:
        // запись плана‑наследника и запись базового плана считаются одним планом. «Базовый»
        // план читается из TrainingPlans; запись без плана совпадений не даёт.
        var parentPlanId = await context.TrainingPlans
            .AsNoTracking()
            .Where(plan => plan.Id == planId)
            .Select(plan => plan.ParentPlanId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // Запись на дату уникальна, поэтому ближайшая прошедшая находится ровно одна, и взять
        // её — дело FirstOrDefault после сортировки по убыванию по объединённому множеству.
        return await Readable(context.TrainingSessions.AsNoTracking())
            .Where(session => session.Date < before
                && (session.PlanId == planId
                    || (parentPlanId.HasValue && session.PlanId == parentPlanId.Value)
                    || (session.Plan != null && session.Plan.ParentPlanId == planId)))
            .OrderByDescending(session => session.Date)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TrainingSession?> GetPreviousAnyPlanAsync(
        IReadOnlyCollection<int> exerciseIds,
        DateOnly before,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(exerciseIds);

        // Упражнения без ссылки в справочник и неположительные идентификаторы совпадений не дают:
        // сравнивать не с чем, а null в SQL-предикате всегда ложен.
        var ids = exerciseIds.Where(id => id > 0).Distinct().ToArray();

        if (ids.Length == 0)
        {
            return null;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Текущие упражнения читаются ради прямого наследования: совпадение записанного
        // упражнения с текущим — точное, с наследником записанного или с родителем текущего
        // (один уровень, без транзитивности; см. ExerciseMatching). Упражнение, которого нет
        // в справочнике, оставляет точное совпадение по переданному идентификатору.
        var found = await context.Exercises
            .AsNoTracking()
            .Where(exercise => ids.Contains(exercise.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byId = found.ToDictionary(exercise => exercise.Id);
        var currents = ids
            .Select(id => byId.GetValueOrDefault(id) ?? new Exercise { Id = id })
            .ToList();

        // План не фильтруем: упражнение может повторяться в нескольких планах, а запись без плана
        // (удалённый из справочника) тоже хранит выполненные упражнения. Отбор по дате;
        // совпадение проверяется в памяти — родственное не сводится к простому ids.Contains.
        // Упорядочение по убыванию даты — чтобы обход сверху вниз сразу давал последнее
        // выполнение; дата уникальна, поэтому порядок однозначен.
        var sessions = await Readable(context.TrainingSessions.AsNoTracking())
            .Where(session => session.Date < before)
            .OrderByDescending(session => session.Date)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Последнее выполнение на каждое текущее упражнение среди всего совпавшего (точное и
        // родственное): сессии идут от свежих к старым, первое совпадение побеждает. Внутри
        // сессии точное совпадение имеет приоритет над родственным, затем последнее по номеру
        // выполнения.
        var latest = new Dictionary<int, (DateOnly SessionDate, ExerciseEntry Entry)>();

        foreach (var session in sessions)
        {
            var ordered = session.Exercises.OrderByDescending(item => item.Order).ToList();

            foreach (var current in currents)
            {
                if (latest.ContainsKey(current.Id))
                {
                    continue;
                }

                var match = ordered.FirstOrDefault(entry => entry.ExerciseId == current.Id)
                    ?? ordered.FirstOrDefault(entry => ExerciseMatching.Matches(current, entry));

                if (match is not null)
                {
                    latest[current.Id] = (session.Date, match);
                }
            }
        }

        if (latest.Count == 0)
        {
            return null;
        }

        // Ответ собирается заново, а не отдаётся сохранённая запись: одно упражнение на совпадение,
        // скопированные подходы, план не заполняется. Совпадение — по текущему идентификатору.
        var merged = new TrainingSession
        {
            Date = latest.Values.Max(source => source.SessionDate),
            PlanName = string.Empty,
        };

        // Порядок — по идентификатору текущего упражнения: детерминированный ответ, не порядок базы.
        foreach (var current in currents.OrderBy(exercise => exercise.Id))
        {
            if (!latest.TryGetValue(current.Id, out var source))
            {
                continue;
            }

            var copy = new ExerciseEntry
            {
                ExerciseId = current.Id,
                ExerciseName = source.Entry.ExerciseName,
                Notes = source.Entry.Notes,
                Exercise = source.Entry.Exercise,
                // Пер-упражненческий источник: своя дата у каждого, а не самая свежая в merged.Date.
                SourceDate = source.SessionDate,
            };

            foreach (var set in source.Entry.Sets.OrderBy(item => item.Order))
            {
                copy.AddSet(set.Repetitions, set.Weight);
            }

            copy.NormalizeOrder();
            merged.AddExercise(copy);
        }

        merged.NormalizeOrder();

        return merged;
    }

    public async Task<AddTrainingSessionOutcome> AddAsync(
        TrainingSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var planName = session.PlanName?.Trim() ?? string.Empty;
        if (planName.Length == 0)
        {
            return AddTrainingSessionOutcome.PlanIsEmpty;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        if (await ExistsByDateAsync(context, session.Date, cancellationToken).ConfigureAwait(false))
        {
            return AddTrainingSessionOutcome.DateTaken;
        }

        // Запись собирается заново, а не присоединяется переданному объекту: у упражнений
        // в переданном объекте проставлены ссылками на строки, прочитанные другим контекстом,
        // и EF счёл бы их новыми и вставил повторно.
        var stored = new TrainingSession
        {
            Date = session.Date,
            PlanName = planName,
            Notes = session.Notes,
        };

        var exercises = await ResolveExercisesAsync(context, session, cancellationToken).ConfigureAwait(false);
        stored.Plan = await ResolvePlanAsync(context, session, cancellationToken).ConfigureAwait(false);

        // Идентификатор ставится явно, а не по навигации при фиксации изменений: план, удалённый
        // из справочника, должен оставить запись без ссылки, а не с чужим идентификатором.
        stored.PlanId = stored.Plan?.Id;

        foreach (var entry in BuildEntries(session, exercises))
        {
            stored.AddExercise(entry);
        }

        stored.NormalizeOrder();

        context.TrainingSessions.Add(stored);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (IsDateTaken(exception))
        {
            // Предварительная проверка могла разойтись с базой: запись на эту дату добавили
            // из другого окна, пока было открыто. Уникальный индекс — последний рубеж.
            return AddTrainingSessionOutcome.DateTaken;
        }

        session.Id = stored.Id;

        return AddTrainingSessionOutcome.Added;
    }

    public async Task<UpdateTrainingSessionOutcome> UpdateAsync(
        TrainingSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var planName = session.PlanName?.Trim() ?? string.Empty;
        if (planName.Length == 0)
        {
            return UpdateTrainingSessionOutcome.NotFound;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var stored = await context.TrainingSessions
            .Include(item => item.Exercises)
            .FirstOrDefaultAsync(item => item.Id == session.Id, cancellationToken)
            .ConfigureAwait(false);

        if (stored is null)
        {
            return UpdateTrainingSessionOutcome.NotFound;
        }

        var exercises = await ResolveExercisesAsync(context, session, cancellationToken).ConfigureAwait(false);

        stored.Date = session.Date;
        stored.PlanName = planName;
        stored.Notes = session.Notes;
        stored.Plan = await ResolvePlanAsync(context, session, cancellationToken).ConfigureAwait(false);
        stored.PlanId = stored.Plan?.Id;

        // Запись переписывается целиком, как состав плана: удалённые подходы и упражнения
        // уходят каскадом от самой базы, а новые приходят с нумерацией с единицы.
        stored.Exercises.Clear();

        foreach (var entry in BuildEntries(session, exercises))
        {
            stored.AddExercise(entry);
        }

        stored.NormalizeOrder();

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (IsDateTaken(exception))
        {
            // Дату могли занять, пока окно правки было открыто: уникальный индекс — последний
            // рубеж, ровно как в AddAsync. Без этой проверки исключение ушло бы наверх и окно
            // упало бы вместо сообщения.
            return UpdateTrainingSessionOutcome.DateTaken;
        }

        return UpdateTrainingSessionOutcome.Updated;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var stored = await context.TrainingSessions
            .FirstOrDefaultAsync(session => session.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (stored is null)
        {
            return false;
        }

        // Упражнения и подходы удалятся каскадом от базы: в модели за это отвечает
        // DeleteBehavior.Cascade на обоих внешних ключах, заданный в TrainingLogDbContext.
        context.TrainingSessions.Remove(stored);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return true;
    }

    /// <summary>
    /// Читает запись вместе с упражнениями и подходами по порядку выполнения: иначе показ
    /// зависел бы от того, как база вернула строки, а столбцы в строке дня идут именно в этом
    /// порядке.
    /// </summary>
    private static IQueryable<TrainingSession> Readable(IQueryable<TrainingSession> query) =>
        query
            .Include(session => session.Exercises.OrderBy(entry => entry.Order))
                .ThenInclude(entry => entry.Sets.OrderBy(set => set.Order))
            .Include(session => session.Exercises)
                .ThenInclude(entry => entry.Exercise)
            .Include(session => session.Plan);

    private static async Task<bool> ExistsByDateAsync(
        TrainingLogDbContext context,
        DateOnly date,
        CancellationToken cancellationToken) =>
        await context.TrainingSessions
            .AsNoTracking()
            .AnyAsync(session => session.Date == date, cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Возвращает план из базы, если он ещё там, иначе <c>null</c>: ссылка обнуляется, а название
    /// плана из записи при этом сохраняется. Без <c>AsNoTracking</c> — иначе план вернулся бы
    /// отсоединённым, и добавление записи пометило бы весь достижимый граф как новый: <c>Add</c>
    /// вставил бы план повторно, упал бы на уникальном индексе наименования, и отказ выглядел бы
    /// как «дата занята».
    /// </summary>
    private static async Task<TrainingPlan?> ResolvePlanAsync(
        TrainingLogDbContext context,
        TrainingSession session,
        CancellationToken cancellationToken)
    {
        // Берётся идентификатор, а не сам объект: объект у вызывающего отсоединённый, и в Add он
        // попал бы в граф как новый. Ссылка на объект — запасной путь для вызывающего, который
        // задал только навигацию.
        var planId = session.PlanId ?? session.Plan?.Id;

        if (planId is not > 0)
        {
            return null;
        }

        return await context.TrainingPlans
            .FirstOrDefaultAsync(stored => stored.Id == planId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Находит в справочнике те упражнения, на которые ссылается запись, и возвращает их по
    /// идентификатору. Повтор одного упражнения не схлопывается: два подхода одного упражнения —
    /// это два столбца упражнения в строке дня, а не две одинаковые строки. Проверка повторов
    /// живёт в окне добавления дня, где она и видна пользователю.
    /// </summary>
    private static async Task<Dictionary<int, Exercise>> ResolveExercisesAsync(
        TrainingLogDbContext context,
        TrainingSession session,
        CancellationToken cancellationToken)
    {
        // Идентификатор берётся из свойства, а не из ссылки на упражнение: ссылка у вызывающего
        // ведёт на отсоединённый объект, и добавлять его в граф нельзя.
        var ids = session.Exercises
            .Select(entry => entry.ExerciseId ?? entry.Exercise?.Id ?? 0)
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        var found = await context.Exercises
            .Where(exercise => ids.Contains(exercise.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return found.ToDictionary(exercise => exercise.Id);
    }

    /// <summary>
    /// Проверяет, что отказ вставки — именно занятая дата, а не что-то другое. Раньше любой
    /// <see cref="DbUpdateException"/> считался занятым числом, и это обернулось ложным диагнозом:
    /// план, вернувшийся отсоединённым, добавлялся повторно, падал на уникальном индексе
    /// наименования — и сообщение говорило про дату.
    /// </summary>
    private static bool IsDateTaken(DbUpdateException exception) =>
        SqliteConstraintErrors.IsUniqueViolation(
            exception,
            SessionsTableName,
            nameof(TrainingSession.Date));

    /// <summary>
    /// Собирает упражнения записи заново, подставляя упражнения справочника там, где ссылка ещё
    /// действительна.
    /// </summary>
    private static IEnumerable<ExerciseEntry> BuildEntries(
        TrainingSession session,
        Dictionary<int, Exercise> exercises)
    {
        foreach (var source in session.Exercises)
        {
            var entry = new ExerciseEntry { ExerciseName = source.ExerciseName?.Trim() ?? string.Empty };

            // Ссылка проставляется только тем упражнениям, которые ещё есть в справочнике.
            // Иначе в запись ушёл бы внешний ключ на несуществующую строку и вставка упала бы
            // на ограничении.
            var exerciseId = source.ExerciseId ?? source.Exercise?.Id;

            if (exerciseId is > 0 && exercises.TryGetValue(exerciseId.Value, out var stored))
            {
                entry.Exercise = stored;
                entry.ExerciseId = stored.Id;

                if (entry.ExerciseName.Length == 0)
                {
                    entry.ExerciseName = stored.Name;
                }
            }

            entry.Notes = source.Notes;

            foreach (var sourceSet in source.Sets)
            {
                entry.AddSet(sourceSet.Repetitions, sourceSet.Weight);
            }

            entry.NormalizeOrder();

            yield return entry;
        }
    }
}