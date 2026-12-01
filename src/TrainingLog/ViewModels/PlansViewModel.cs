using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;
using TrainingLog.Services;

namespace TrainingLog.ViewModels;

/// <summary>
/// Список планов тренировок: добавление, правка, удаление, сортировка и поиск.
/// </summary>
/// <remarks>
/// Состав упражнений каждого плана приезжает вместе с планом и раскрывается прямо в строке,
/// поэтому отдельного окна со списком упражнений нет.
/// </remarks>
public sealed partial class PlansViewModel : ObservableObject
{
    private readonly ITrainingPlanRepository _repository;
    private readonly IWindowService _windowService;

    /// <summary>Все планы. Источник истины для показа в списке.</summary>
    private readonly ObservableCollection<TrainingPlan> _all = [];

    public PlansViewModel(ITrainingPlanRepository repository, IWindowService windowService)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(windowService);

        _repository = repository;
        _windowService = windowService;
    }

    /// <summary>Планы, видимые в списке: отфильтрованные и отсортированные.</summary>
    public ObservableCollection<TrainingPlan> Visible { get; } = [];

    /// <summary>Строка поиска. Пустая строка означает, что показаны все планы.</summary>
    [ObservableProperty]
    private string _filterText = string.Empty;

    /// <summary>Направление сортировки: <c>false</c> — по возрастанию.</summary>
    [ObservableProperty]
    private bool _isDescending;

    /// <summary>
    /// План, который сейчас правится: его кнопка «Удалить» в списке неактивна.
    /// </summary>
    /// <remarks>
    /// Значение приходит от сервиса окон: окно плана единственное и общее на добавление и
    /// правку, поэтому объект правки знает только он.
    /// </remarks>
    [ObservableProperty]
    private TrainingPlan? _editedPlan;

    /// <summary>Признак, что планы загружены и их нет ни одного.</summary>
    public bool IsEmpty => _all.Count == 0;

    partial void OnFilterTextChanged(string value) => RebuildVisible();

    partial void OnIsDescendingChanged(bool value) => RebuildVisible();

    [RelayCommand]
    private Task LoadAsync() => RefreshAsync();

    /// <summary>
    /// Перечитывает планы из базы, обновляя уже показанные объекты на месте.
    /// </summary>
    /// <remarks>
    /// Объекты не заменяются: новый объект в списке — это новая строка <c>ItemsControl</c>,
    /// а значит новый контейнер и закрытый <c>Expander</c>. Поэтому существующим планам
    /// переносится наименование и состав, добавляются только новые планы, а исчезнувшие
    /// (удалённые из другого окна) убираются.
    /// </remarks>
    private async Task RefreshAsync()
    {
        var plans = await _repository.GetAllAsync().ConfigureAwait(true);

        var existing = _all.ToDictionary(plan => plan.Id);

        foreach (var plan in plans)
        {
            if (existing.TryGetValue(plan.Id, out var shown))
            {
                CopyInto(shown, plan);
            }
            else
            {
                _all.Add(plan);
            }
        }

        var actualIds = plans.Select(plan => plan.Id).ToHashSet();

        foreach (var plan in _all.Where(plan => !actualIds.Contains(plan.Id)).ToList())
        {
            _all.Remove(plan);
        }

        OnPropertyChanged(nameof(IsEmpty));
        RebuildVisible();
    }

    /// <summary>
    /// Переносит наименование, базовый план и состав из перечитанного плана в тот, что уже показан.
    /// </summary>
    private static void CopyInto(TrainingPlan target, TrainingPlan source)
    {
        target.Name = source.Name;
        target.ParentPlanId = source.ParentPlanId;

        // Порядок берётся из вычисляемого списка: он уже отсортирован по номеру,
        // а AddExercise перенумерует строки связи с единицы и без пропусков.
        target.PlanExercises.Clear();

        foreach (var exercise in source.Exercises)
        {
            target.AddExercise(exercise);
        }
    }

    /// <summary>
    /// Приводит видимую коллекцию к целевому порядку, не пересоздавая её элементы.
    /// </summary>
    /// <remarks>
    /// Смысл именно в <see cref="ObservableCollection{T}.Move"/>: контейнер строки переезжает
    /// вместе с элементом, и состояние контейнера — у <c>Expander</c> это <c>IsExpanded</c> —
    /// сохраняется. Вариант «очистить и добавить заново» выглядит проще, но убивает все
    /// раскрытые планы, а <see cref="PlansViewModel"/> пересобирает список на каждый ввод в
    /// поиск и на каждое переключение сортировки.
    /// </remarks>
    /// <param name="current">Видимая коллекция, которую приводят к целевому порядку.</param>
    /// <param name="target">Порядок, который должен получиться.</param>
    public static void SyncVisible<T>(ObservableCollection<T> current, IReadOnlyList<T> target)
        where T : notnull
    {
        VisibleSync.Sync(current, target);
    }

    [RelayCommand]
    private void ToggleSort() => IsDescending = !IsDescending;

    /// <summary>
    /// Добавление открывает то же окно, что и правка: состав упражнений выбирается в нём,
    /// и отдельного поля для наименования в списке нет. Окно отдельное и немодальное.
    /// </summary>
    [RelayCommand]
    private void Add()
    {
        _windowService.OpenAddPlan(RefreshAsync, OnPlanClosed);

        // Повторное открытие могло вывести уже открытое окно правки существующего плана.
        EditedPlan = _windowService.EditedPlan;
    }

    /// <summary>
    /// Открывает окно правки. Оно отдельное и немодальное: список планов остаётся рабочим.
    /// </summary>
    /// <remarks>
    /// После сохранения список перечитывается: изменились наименование и состав упражнений,
    /// а у плана это отдельные данные. Перечитывает его окно — по нажатию «Принять» список
    /// может и не обновиться, правка-то могла не состояться.
    /// </remarks>
    [RelayCommand]
    private void Edit(TrainingPlan? plan)
    {
        if (plan is null)
        {
            return;
        }

        _windowService.OpenEditPlan(plan, RefreshAsync, OnPlanClosed);

        EditedPlan = _windowService.EditedPlan;
    }

    /// <summary>Окно плана закрылось: блокировку удаления снимаем и без записи.</summary>
    private void OnPlanClosed() => EditedPlan = null;

    [RelayCommand]
    private async Task DeleteAsync(TrainingPlan? plan)
    {
        if (plan is null)
        {
            return;
        }

        // SQLite под EF Core отвечает синхронно: без фона окно замирало бы вместе с кольцом
        // загрузки. Фабрика контекста потокобезопасна, репозиторий без состояния.
        if (!await Task.Run(() => _repository.DeleteAsync(plan.Id)).ConfigureAwait(true))
        {
            return;
        }

        _all.Remove(plan);

        OnPropertyChanged(nameof(IsEmpty));
        RebuildVisible();
    }

    private void RebuildVisible()
    {
        var filter = FilterText?.Trim();

        var query = _all.AsEnumerable();

        if (!string.IsNullOrEmpty(filter))
        {
            query = query.Where(plan => plan.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
        }

        // Ordinal, а не InvariantCulture: сравнение кодов Unicode совпадает с тем, что делает
        // база при ORDER BY, и даёт русский алфавит, поскольку блок кириллицы отсортирован.
        query = IsDescending
            ? query.OrderByDescending(plan => plan.Name, StringComparer.Ordinal)
            : query.OrderBy(plan => plan.Name, StringComparer.Ordinal);

        SyncVisible(Visible, query.ToList());
    }
}
