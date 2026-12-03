using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrainingLog.Core;
using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;
using TrainingLog.Services;

namespace TrainingLog.ViewModels;

/// <summary>
/// Правка одного плана в модальном окне. Окно общее для добавления и правки: различаются только
/// набор планов для проверки дубля и команда, которая сохраняет.
/// </summary>
public sealed partial class EditPlanViewModel : LocalizedViewModel
{
    private readonly TrainingPlan _plan;
    private readonly bool _isNew;
    private readonly ITrainingPlanRepository _planRepository;
    private readonly IExerciseRepository _exerciseRepository;

    /// <summary>
    /// Остальные планы: нужны для проверки дубликата без обращения к базе на каждое нажатие
    /// клавиши. Все, кроме редактируемого.
    /// </summary>
    private readonly ObservableCollection<TrainingPlan> _otherPlans = [];

    /// <summary>Планы для выбора «На основе»: все, кроме редактируемого и создающих цикл.</summary>
    private readonly ObservableCollection<TrainingPlan> _basePlans = [];

    /// <summary>Родитель плана по идентификатору: для отсева циклов в «На основе».</summary>
    private readonly Dictionary<int, int?> _parentPlanById = [];

    /// <summary>Исходный базовый план: изменение только его тоже требует «Принять».</summary>
    private int? _initialParentPlanId;

    /// <summary>
    /// Нужны не только при инициализации: выбор «На основе» приходит позже и тоже идёт по
    /// идентификаторам, взятым из чужого плана.
    /// </summary>
    private readonly Dictionary<int, PlanExerciseSelection> _rowsByExerciseId = [];

    /// <summary>
    /// Справочник упражнений по алфавиту с отметками вхождения в план.
    /// </summary>
    /// <remarks>
    /// Порядок показа — алфавитный, а не порядок выполнения: по алфавиту упражнение находится
    /// глазами, и это единственный способ что-то найти в справочнике. Порядок выполнения живёт в
    /// <see cref="SelectedExercises"/>.
    /// </remarks>
    private readonly ObservableCollection<PlanExerciseSelection> _allExercises = [];

    /// <summary>Упражнения, входящие в план, в порядке выполнения.</summary>
    private readonly ObservableCollection<PlanExerciseSelection> _selectedExercises = [];

    /// <summary>
    /// Исходный состав плана в порядке выполнения. По нему видно, что изменилось: без него
    /// наименование пришлось бы менять, чтобы сохранить новый состав или новый порядок.
    /// </summary>
    private readonly List<int> _initialExerciseIds = [];

    /// <summary>
    /// Подавляет пересчёт главного чекбокса и активности «Принять», пока состояние задаётся сверху:
    /// иначе команда «Выбрать все» порождала бы встречный пересчёт на каждой строке.
    /// </summary>
    private bool _isApplyingChecks;

    /// <param name="plan">План, который правят. Для добавления — новая запись без идентификатора.</param>
    /// <param name="isNew"><c>true</c>, если окно открыто на добавление.</param>
    /// <param name="planRepository">Хранилище планов.</param>
    /// <param name="exerciseRepository">Справочник упражнений.</param>
    public EditPlanViewModel(
        TrainingPlan plan,
        bool isNew,
        ITrainingPlanRepository planRepository,
        IExerciseRepository exerciseRepository)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(planRepository);
        ArgumentNullException.ThrowIfNull(exerciseRepository);

        _plan = plan;
        _isNew = isNew;
        _planRepository = planRepository;
        _exerciseRepository = exerciseRepository;

        Name = plan.Name;

        // Подписка на состав, а не на отметки строк справочника: перестановка меняет только
        // порядок в этой коллекции, и «Принять» должна это видеть.
        _selectedExercises.CollectionChanged += OnSelectedCollectionChanged;
    }

    /// <summary>Наименование плана в поле ввода.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand))]
    private string _name = string.Empty;

    /// <summary>
    /// Состояние чекбокса «Выбрать все»: <c>true</c> — отмечены все, <c>false</c> — ни одна,
    /// <c>null</c> — часть строк.
    /// </summary>
    [ObservableProperty]
    private bool? _isAllChecked;

    /// <summary>
    /// Базовый план «На основе». Состав копируется в редактируемый (см. <see cref="ApplyComposition"/>),
    /// а связь сохраняется в базу как <see cref="TrainingPlan.ParentPlanId"/> при записи: план‑
    /// наследник и базовый план считаются одним планом для подтягивания значений в окне дня,
    /// ровно один уровень, без транзитивности. <c>null</c> — связи нет. Ручные правки состава
    /// сохранённой связью не отменяются.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetBaseCommand))]
    private TrainingPlan? _basePlan;

    /// <summary>Все упражнения справочника с отметками вхождения в план.</summary>
    public ObservableCollection<PlanExerciseSelection> AllExercises => _allExercises;

    /// <summary>Планы, из которых берётся состав: все, кроме редактируемого и создающих цикл.</summary>
    public ObservableCollection<TrainingPlan> BasePlans => _basePlans;

    /// <summary>Упражнения плана в порядке выполнения, с номерами.</summary>
    public ObservableCollection<PlanExerciseSelection> SelectedExercises => _selectedExercises;

    /// <summary>Активный блок окна: «Все упражнения» или «Порядок в плане».</summary>
    /// <remarks>
    /// Живёт в модели, а не в окне: подсветку заголовка и границы блока читает привязка, а
    /// переключает блок окно — по клику мышью и по клавишам влево и вправо. Стрелки выделения
    /// и «Пробел» работают в активном блоке, поэтому его состояние — общее для мыши и клавиш.
    /// </remarks>
    [ObservableProperty]
    private PlanBlock _activeBlock = PlanBlock.Exercises;

    /// <summary>Изменения приняты и сохранены. Окно сообщает о записи и закрывается по нему.</summary>
    public bool Accepted { get; private set; }

    /// <summary>Подпись кнопки подтверждения: у добавления и правки она разная, а окно одно.</summary>
    public string AcceptText => _isNew ? Loc.T("Common.Add") : Loc.T("Common.Accept");

    /// <summary>Пересчитывает состояние чекбокса «Выбрать все» по отметкам строк.</summary>
    /// <param name="checkedCount">Сколько строк отмечено.</param>
    /// <param name="total">Сколько строк всего.</param>
    /// <returns>
    /// <c>true</c>, если отмечены все строки, <c>false</c>, если не отмечена ни одна, иначе
    /// <c>null</c> — отмечена часть. Пустой чекбокс считается снятым: отмечать нечего.
    /// </returns>
    public static bool? RecomputeMaster(int checkedCount, int total) =>
        checkedCount == 0
            ? false
            : checkedCount == total
                ? true
                : null;

    /// <summary>Сдвигает элемент списка на <paramref name="delta"/> позиций.</summary>
    /// <param name="items">Список, который меняется на месте.</param>
    /// <param name="index">Индекс сдвигаемого элемента.</param>
    /// <param name="delta">Сдвиг: меньше нуля — вверх, больше — вниз.</param>
    /// <returns>Новый индекс элемента либо <c>-1</c>, если сдвиг невозможен.</returns>
    /// <remarks>
    /// Отдельная функция без коллекции и команд: правило сдвига проверяется тестом, а с
    /// коллекцией и командой это уже не проверить.
    /// </remarks>
    public static int Move<T>(IList<T> items, int index, int delta)
    {
        ArgumentNullException.ThrowIfNull(items);

        var target = index + delta;

        if (index < 0 || index >= items.Count || target < 0 || target >= items.Count || delta == 0)
        {
            return -1;
        }

        // Перестановка через Move, а не через удаление и вставку: контейнер строки едет вместе
        // со строкой, и признак выделения на нём сохраняется. На удалении контейнер пересоздаётся,
        // и подсветка гаснет (см. Controls.RowSelection). Тот же приём, что в VisibleSync.
        if (items is ObservableCollection<T> collection)
        {
            collection.Move(index, target);

            return target;
        }

        // Элемент берётся до удаления: после RemoveAt по индексу лежит уже следующий.
        var item = items[index];

        items.RemoveAt(index);
        items.Insert(target, item);

        return target;
    }

    /// <summary>Смена источника состава идёт через <see cref="ApplyComposition"/>.</summary>
    /// <remarks>
    /// Молчаливое восстановление сохранённой связи на инициализации (<see cref="_restoringBase"/>)
    /// не перекопирует состав: он уже выставлен из самого плана.
    /// </remarks>
    partial void OnBasePlanChanged(TrainingPlan? value)
    {
        if (_restoringBase)
        {
            return;
        }

        ApplyComposition(value);
    }

    /// <summary>Подавляет <see cref="ApplyComposition"/> при молчаливом восстановлении <see cref="BasePlan"/>.</summary>
    private bool _restoringBase;

    partial void OnIsAllCheckedChanged(bool? value)
    {
        if (_isApplyingChecks)
        {
            return;
        }

        var isChecked = value == true;

        _isApplyingChecks = true;

        try
        {
            foreach (var row in _allExercises)
            {
                SetChecked(row, isChecked);
            }
        }
        finally
        {
            _isApplyingChecks = false;
        }

        // Отметки строк не пересчитывают активность «Принять» сами, пока состояние задаётся
        // сверху, поэтому пересчитываем её здесь — иначе «Выбрать все» не разбудит кнопку.
        AcceptCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// «Принять» активна, только если наименование пригодно и есть что сохранять.
    /// </summary>
    /// <remarks>
    /// Наименование проверяется одинаково для добавления и правки: непустое, в лимите и не занятое
    /// другим планом. Требование «наименование изменилось» здесь не годится: правка состава
    /// упражнений с сохранением прежнего названия — обычное дело, и «Принять» была бы серой.
    /// Состав и порядок на активность не влияют: пустой план допустим.
    /// </remarks>
    private bool CanAccept() =>
        NameRules.IsValid(Name, _otherPlans.Select(plan => plan.Name))
        && (_isNew || IsNameChanged() || IsCompositionChanged() || IsParentChanged());

    /// <summary>Изменился ли только базовый план (состав и наименование могли остаться прежними).</summary>
    private bool IsParentChanged() => BasePlan?.Id != _initialParentPlanId;

    /// <summary>Изменилось ли наименование. Сравнение по регистру, как и в правиле.</summary>
    private bool IsNameChanged() =>
        !string.Equals(Name?.Trim(), _plan.Name?.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// Изменился ли состав или порядок упражнений. Сравниваются последовательности, а не множества:
    /// перестановка тоже изменение плана, и множества её пропустили бы.
    /// </summary>
    private bool IsCompositionChanged() =>
        !_selectedExercises.Select(row => row.Exercise.Id).SequenceEqual(_initialExerciseIds);

    private bool CanMoveUp(PlanExerciseSelection? row) =>
        row is not null && _selectedExercises.IndexOf(row) > 0;

    private bool CanMoveDown(PlanExerciseSelection? row)
    {
        if (row is null)
        {
            return false;
        }

        var index = _selectedExercises.IndexOf(row);

        return index >= 0 && index < _selectedExercises.Count - 1;
    }

    /// <summary>Убрать можно любую строку состава, даже единственную и последнюю.</summary>
    private bool CanRemove(PlanExerciseSelection? row) => row is not null && _selectedExercises.Contains(row);

    /// <summary>Загружает остальные планы для проверки дубля, справочник и текущий состав плана.</summary>
    [RelayCommand]
    private async Task InitializeAsync()
    {
        var plans = await _planRepository.GetAllAsync().ConfigureAwait(true);

        // Порядок выбора алфавитный — как в списке планов и в справочнике упражнений: список
        // выбирают глазами, и порядок из базы на это не рассчитан. На проверку дубля порядок не
        // влияет. «На основе» — отдельная коллекция: из неё ещё исключаются создающие цикл.
        _otherPlans.Clear();
        _basePlans.Clear();
        _parentPlanById.Clear();

        foreach (var plan in plans)
        {
            _parentPlanById[plan.Id] = plan.ParentPlanId;
        }

        foreach (var plan in plans
                     .Where(plan => plan.Id != _plan.Id)
                     .OrderBy(plan => plan.Name, StringComparer.Ordinal))
        {
            _otherPlans.Add(plan);

            // Создающий цикл кандидат не предлагается: репозиторий откажет, и выбор был бы ловушкой.
            if (!InheritanceRules.WouldCreateCycle(_plan.Id, plan.Id, id => _parentPlanById.GetValueOrDefault(id)))
            {
                _basePlans.Add(plan);
            }
        }

        var exercises = await _exerciseRepository.GetAllAsync().ConfigureAwait(true);

        // Порядок выполнения сохраняем: состав правки должен открыться в том виде, в каком будет
        // сохранён.
        _initialExerciseIds.Clear();
        foreach (var exercise in _plan.Exercises)
        {
            _initialExerciseIds.Add(exercise.Id);
        }

        _rowsByExerciseId.Clear();
        _allExercises.Clear();

        // То же сравнение кодов Unicode, что и в ExercisesViewModel, иначе одна и та же строка в двух
        // окнах встала бы по-разному.
        foreach (var exercise in exercises.OrderBy(exercise => exercise.Name, StringComparer.Ordinal))
        {
            var row = new PlanExerciseSelection(exercise);

            // Отметка ставится до подписки: иначе сработал бы обработчик, который добавил бы строку
            // в конец состава, и порядок плана рассыпался бы ещё до показа окна.
            if (_initialExerciseIds.Contains(exercise.Id))
            {
                row.IsChecked = true;
            }

            // Подписка на весь срок жизни модели: строки принадлежат ей же и уходят вместе с ней,
            // поэтому отписка не нужна и не пропустит событие мимо.
            row.PropertyChanged += OnRowPropertyChanged;

            _allExercises.Add(row);
            _rowsByExerciseId[exercise.Id] = row;
        }

        // Состав плана уже вычитан в _plan.Exercises по порядку выполнения, поэтому отдельного
        // списка идентификаторов для сборки не нужно.
        ApplyComposition(_plan);

        // Базовый план восстанавливается молча: постановка BasePlan сама по себе звала бы
        // ApplyComposition и перекопировала бы состав поверх правки. Состав уже выставлен выше.
        _initialParentPlanId = _plan.ParentPlanId;
        _restoringBase = true;

        try
        {
            BasePlan = _basePlans.FirstOrDefault(plan => plan.Id == _plan.ParentPlanId);
        }
        finally
        {
            _restoringBase = false;
        }

        OnPropertyChanged(nameof(BasePlans));

        // Инициализация — не правка: сравнение с исходным составом делает сам ApplyComposition.
        AcceptCommand.NotifyCanExecuteChanged();
        ResetBaseCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Переносит состав указанного плана в редактируемый: <c>null</c> очищает состав.
    /// </summary>
    /// <remarks>
    /// Замена состава целиком, а не дописывание недостающего: «на основе» читается как «взять этот
    /// план», и дописывание к уже набранному давало бы состав, которого нет ни в одном из планов.
    /// Очистка тем же вызовом обслуживает «Сбросить» — там <c>null</c> значит ровно это.
    ///
    /// Порядок берётся из <see cref="TrainingPlan.Exercises"/>, то есть из порядка выполнения
    /// источника, а не из алфавита справочника: наследуют именно последовательность упражнений.
    ///
    /// Отметки задаются под <c>_isApplyingChecks</c>, иначе обработчик строки на каждой отметке
    /// пересчитывал бы состав вхолостую и будил «Принять» на каждом шаге сборки.
    /// </remarks>
    private void ApplyComposition(TrainingPlan? source)
    {
        _isApplyingChecks = true;

        try
        {
            foreach (var row in _allExercises)
            {
                row.IsChecked = false;
            }

            _selectedExercises.Clear();

            if (source is not null)
            {
                foreach (var exercise in source.Exercises)
                {
                    if (!_rowsByExerciseId.TryGetValue(exercise.Id, out var row))
                    {
                        continue;
                    }

                    row.IsChecked = true;
                    _selectedExercises.Add(row);
                }
            }
        }
        finally
        {
            _isApplyingChecks = false;
        }

        RecalculatePositions();
        RefreshMoveCommands();
        NotifyMasterChanged();

        AcceptCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Сбросить можно только выбранный источник.</summary>
    private bool CanResetBase() => BasePlan is not null;

    /// <summary>
    /// Снимает выбор источника и очищает подтянутый им состав.
    /// </summary>
    /// <remarks>
    /// Граница проверяется здесь повторно: у [RelayCommand] проверка и выполнение разделены, и
    /// <c>Execute</c> её не зовёт (ловушка 46). Без проверки программный вызов на пустом поле
    /// молча стёр бы состав, набранный вручную.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanResetBase))]
    private void ResetBase()
    {
        if (BasePlan is null)
        {
            return;
        }

        BasePlan = null;
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp(PlanExerciseSelection? row) => Move(row, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown(PlanExerciseSelection? row) => Move(row, 1);

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove(PlanExerciseSelection? row)
    {
        if (row is null || !_selectedExercises.Contains(row))
        {
            return;
        }

        _selectedExercises.Remove(row);
        SetChecked(row, false);
    }

    /// <summary>
    /// Переключает отметку упражнения: та же галочка, что и клик по строке справочника.
    /// </summary>
    /// <remarks>
    /// Отдельная команда, а не присваивание свойства из окна: и клик по строке, и «Пробел»
    /// приводят состав в одно состояние, а состояние считает модель.
    /// </remarks>
    [RelayCommand]
    private void ToggleCheck(PlanExerciseSelection? row)
    {
        if (row is null)
        {
            return;
        }

        SetChecked(row, !row.IsChecked);
    }

    [RelayCommand(CanExecute = nameof(CanAccept))]
    private async Task AcceptAsync()
    {
        var candidate = new TrainingPlan { Id = _plan.Id, Name = Name, ParentPlanId = BasePlan?.Id };

        foreach (var row in _selectedExercises)
        {
            candidate.AddExercise(row.Exercise);
        }

        // SQLite под EF Core отвечает синхронно: без фона окно замирало бы вместе с кольцом
        // загрузки. Кандидат собран здесь и к интерфейсу не привязан: репозиторий меняет его
        // название и состав, а строки справочника остаются нетронутыми.
        var saved = _isNew
            ? await Task.Run(() => _planRepository.AddAsync(candidate)).ConfigureAwait(true) == AddTrainingPlanOutcome.Added
            : await Task.Run(() => _planRepository.UpdateAsync(candidate)).ConfigureAwait(true) == UpdateTrainingPlanOutcome.Updated;

        if (!saved)
        {
            return;
        }

        // Состав упражнений в общий объект плана не пишется: вызывающий перечитывает планы заново,
        // иначе у окна справочника на руках осталась бы одна композиция, а в базе другая.
        _plan.Name = candidate.Name;

        Accepted = true;

        // Приватный сеттер не даёт сгенерировать уведомление автоматически, а окно ждёт его, чтобы
        // сообщить о записи и закрыться.
        OnPropertyChanged(nameof(Accepted));
    }

    /// <summary>Сдвигает упражнение в порядке выполнения.</summary>
    /// <remarks>
    /// Граница проверяется здесь повторно: у [RelayCommand] проверка и выполнение разделены, и
    /// <c>Execute</c> её не зовёт (ловушка 46).
    /// </remarks>
    private void Move(PlanExerciseSelection? row, int delta)
    {
        if (row is null)
        {
            return;
        }

        var index = _selectedExercises.IndexOf(row);

        if (Move(_selectedExercises, index, delta) < 0)
        {
            return;
        }

        RecalculatePositions();
        RefreshMoveCommands();
    }

    /// <summary>Проставляет номера строкам состава по их месту в списке.</summary>
    private void RecalculatePositions()
    {
        for (var position = 0; position < _selectedExercises.Count; position++)
        {
            _selectedExercises[position].Position = position + 1;
        }
    }

    private void RefreshMoveCommands()
    {
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Ставит отметку строке и держит состав в согласованном состоянии.</summary>
    /// <remarks>
    /// Перестановка состава при снятии и возврате отметки не удаляет строку из
    /// <see cref="_allExercises"/>: иначе строка переезжала бы в конец и справочник, а он по
    /// алфавиту — это место для поиска, а не для порядка.
    /// </remarks>
    private void SetChecked(PlanExerciseSelection row, bool isChecked)
    {
        if (row.IsChecked == isChecked)
        {
            return;
        }

        row.IsChecked = isChecked;
        UpdateSelected(row);
    }

    /// <summary>
    /// Приводит состав в согласованное состояние с отметкой строки: отмеченная уходит в конец
    /// порядка выполнения, снятая выходит из состава.
    /// </summary>
    /// <remarks>
    /// Идемпотентна: её зовут и из <see cref="SetChecked"/>, и из обработчика отметки, а тот
    /// срабатывает синхронно во время присваивания свойства — повторное добавление той же строки
    /// продублировало бы упражнение в плане.
    /// </remarks>
    private void UpdateSelected(PlanExerciseSelection row)
    {
        if (row.IsChecked)
        {
            if (!_selectedExercises.Contains(row))
            {
                _selectedExercises.Add(row);
            }
        }
        else
        {
            _selectedExercises.Remove(row);
        }

        RecalculatePositions();
        RefreshMoveCommands();
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isApplyingChecks || e.PropertyName != nameof(PlanExerciseSelection.IsChecked))
        {
            return;
        }

        var row = (PlanExerciseSelection)sender!;

        // Отметка извне — пользователь поставил или снял галочку: упражнение уходит в конец порядка
        // выполнения либо выходит из состава, а главный чекбокс пересчитывается.
        UpdateSelected(row);
        NotifyMasterChanged();

        // Состав входит в условие активности «Принять», поэтому галка обязана пересчитать и её:
        // иначе смена состава при неизменном наименовании осталась бы серой кнопкой.
        AcceptCommand.NotifyCanExecuteChanged();
    }

    private void OnSelectedCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Состав изменился — перестановкой, удалением или добавлением. Номера и активность команд
        // считает вызывающий, здесь только активность «Принять».
        AcceptCommand.NotifyCanExecuteChanged();
    }

    private void NotifyMasterChanged()
    {
        var checkedCount = 0;

        foreach (var row in _allExercises)
        {
            if (row.IsChecked)
            {
                checkedCount++;
            }
        }

        _isApplyingChecks = true;

        try
        {
            IsAllChecked = RecomputeMaster(checkedCount, _allExercises.Count);
        }
        finally
        {
            _isApplyingChecks = false;
        }
    }
}

/// <summary>Блок окна правки плана: слева — справочник, справа — состав.</summary>
public enum PlanBlock
{
    /// <summary>«Все упражнения»: справочник с отметками вхождения в план.</summary>
    Exercises,

    /// <summary>«Порядок в плане»: состав по порядку выполнения.</summary>
    Order,
}
