using TrainingLog.Core.Models;

namespace TrainingLog.Core.Repositories;

/// <summary>
/// Доступ к журналу тренировок.
/// </summary>
public interface ITrainingSessionRepository
{
    /// <summary>Записи за период включительно, по дате по убыванию.</summary>
    /// <remarks>
    /// Упражнения и подходы приходят вместе с записью и упорядочены по номеру выполнения: строка
    /// дня показывает их слева направо именно в этом порядке.
    ///
    /// <paramref name="count"/> ограничивает показ последними записями уже внутри периода, а не
    /// до его отбора: иначе окно с открытой нижней границей показало бы самые старые дни.
    /// Отбор и лимит идут в базе, чтобы не тянуть историю с упражнениями ради нескольких строк.
    /// </remarks>
    Task<IReadOnlyList<TrainingSession>> GetAsync(
        DateOnly? fromInclusive = null,
        DateOnly? toInclusive = null,
        int? count = null,
        CancellationToken cancellationToken = default);

    /// <summary>Последние <paramref name="count"/> записей по дате, свежие сверху.</summary>
    /// <remarks>
    /// Обёртка над <see cref="GetAsync"/> без границ: путь выборки один, и правило «свежие
    /// сверху, лимит после сортировки» не расходится между двумя методами.
    /// </remarks>
    Task<IReadOnlyList<TrainingSession>> GetLatestAsync(
        int count,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Запись за дату вместе с упражнениями и подходами либо <c>null</c>. Нужна окну добавления
    /// дня: на ту же дату запись уже есть — значит открывается правка, а не добавление.
    /// </summary>
    Task<TrainingSession?> GetByDateAsync(
        DateOnly targetDate,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ближайшая запись строго раньше <paramref name="before"/> по указанному плану вместе с
    /// упражнениями и подходами либо <c>null</c>. План сопоставляется по идентификатору, а не по
    /// названию — планы переименовывают. Совпадение плана прямое и симметричное, один уровень,
    /// без транзитивности: запись плана‑наследника и запись базового плана
    /// (<see cref="TrainingPlan.ParentPlanId"/>) считаются одним планом; ближайшая по дате из
    /// объединённого множества. Записи без плана пропускаются.
    /// </summary>
    Task<TrainingSession?> GetPreviousByPlanAsync(
        int planId,
        DateOnly before,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Последнее выполнение каждого упражнения из <paramref name="exerciseIds"/> строго раньше
    /// <paramref name="before"/>, <b>независимо от плана</b> записи: учитываются записи с любым
    /// планом и без плана. Совпадение упражнения прямое и симметричное, один уровень, без
    /// транзитивности (<see cref="ExerciseMatching"/>); последняя по дате берётся из объединения
    /// совпадающей истории. Записи до последнего выполнения упражнения не участвуют.
    /// Возвращается <c>null</c>, если ни для одного упражнения прошлого выполнения нет.
    /// </summary>
    /// <remarks>
    /// Ответ — <b>собранная заново</b> запись, не то, что лежит в базе: ровно одно упражнение на
    /// каждое текущее упражнение (<c>ExerciseId</c> — его идентификатор), скопированные подходы
    /// и примечание; план не заполняется. Источник у
    /// разных упражнений может быть разным днём; <see cref="TrainingSession.Date"/> ответа —
    /// самая свежая дата среди источников. Внутри одной записи при повторе упражнения берётся
    /// последнее по <see cref="ExerciseEntry.Order"/>. Упражнения без ссылки в справочник
    /// (<c>ExerciseId == null</c>) совпадений не дают. Форма ответа повторяет
    /// <see cref="GetPreviousByPlanAsync"/> ради одного потребителя.
    /// </remarks>
    Task<TrainingSession?> GetPreviousAnyPlanAsync(
        IReadOnlyCollection<int> exerciseIds,
        DateOnly before,
        CancellationToken cancellationToken = default);

    /// <summary>В переданный объект записывается присвоенный идентификатор.</summary>
    /// <remarks>
    /// Дата уникальна и проверяется базой: предварительная проверка может разойтись с
    /// уникальным индексом, если запись на ту же дату добавили из другого окна.
    /// </remarks>
    Task<AddTrainingSessionOutcome> AddAsync(
        TrainingSession session,
        CancellationToken cancellationToken = default);

    /// <summary>Переписывает дату, план, упражнения и подходы, не меняя идентификатор записи.</summary>
    /// <remarks>
    /// Упражнение или план, удалённые из справочников, пока окно было открыто, молча выпадают
    /// из записи, а названия остаются — историю не переписываем. Новая дата уникальна: если её
    /// заняли, пока окно было открыто, возвращается <see cref="UpdateTrainingSessionOutcome.DateTaken"/>.
    /// </remarks>
    Task<UpdateTrainingSessionOutcome> UpdateAsync(
        TrainingSession session,
        CancellationToken cancellationToken = default);

    /// <summary>Возвращает <c>false</c>, если записи нет.</summary>
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}