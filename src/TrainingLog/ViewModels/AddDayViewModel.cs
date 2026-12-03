using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrainingLog.Core;
using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;
using TrainingLog.Core.Settings;
using TrainingLog.Services;

namespace TrainingLog.ViewModels;

/// <summary>Окно добавления дня тренировки: дата, план и подходы по упражнениям плана.</summary>
/// <remarks>
/// Окно одно и на добавление, и на правку: различаются только запись, которая за этой датой уже
/// есть, и команда сохранения. Отдельного окна правки не заводим — дата и так единственный способ
/// найти запись, и он в этом окне.
///
/// Состав дня задаётся планом: кнопки упражнений перечисляют упражнения плана по порядку
/// выполнения, и в записи не может оказаться упражнения, которого в плане нет.
///
/// Сохранения два, и это не дублирование: «Сохранить» пишет день и оставляет окно открытым,
/// «Сохранить и закрыть» — то же плюс закрытие. Одна кнопка на оба случая означала бы, что
/// сохранить без закрытия нельзя, а при наборе дня это обычное дело.
/// </remarks>
public sealed partial class AddDayViewModel : LocalizedViewModel
{
    private readonly ITrainingSessionRepository _sessionRepository;
    private readonly ITrainingPlanRepository _planRepository;

    /// <summary>Запись за текущую дату, если она уже есть. Её наличие переводит окно в правку.</summary>
    private TrainingSession? _existing;

    /// <summary>
    /// День, для которого запись уже подтянута.
    /// </summary>
    /// <remarks>
    /// <c>DatePicker</c> присоединяется со своим значением по умолчанию и двусторонней привязкой
    /// пишет его в источник, поэтому при открытии окна дата меняется один раз сама по себе. Без
    /// этой отметки запись читалась бы дважды, и первый проход успевал бы обнулить упражнения и
    /// написать в Status «план удалён», пока планы ещё не загружены (ловушка 37).
    /// </remarks>
    private DateOnly? _loadedDay;

    /// <summary>
    /// Снимок того, что лежит в базе за текущий день.
    /// </summary>
    /// <remarks>
    /// Именно снимок того, что сохраняется, а не то, что показывает форма: форма показывает все
    /// упражнения плана, а запись — только те, где есть подходы, и сравнение «строка формы против
    /// упражнений плана» сочло бы изменением каждый непустой план, даже не тронутый. <c>null</c>
    /// означает, что записи за день нет: тогда любое набранное — изменение.
    /// </remarks>
    private TrainingSession? _savedSnapshot;

    /// <summary>
    /// Подавляет пересчёт «есть несохранённое», пока окно наполняется сверху.
    /// </summary>
    /// <remarks>
    /// Наполнение идёт построчно: упражнение очищается, потом заново заполняется, и между этими
    /// шагами в форме на миг не остаётся ничего. Сравнение с записью на этот миг честно отвечает
    /// «отличается», и надпись вспыхивает по ходу загрузки — на пустом дне так и остаётся
    /// загоревшейся. Тот же приём, что <c>_isApplyingChecks</c> в <c>EditPlanViewModel</c>.
    /// </remarks>
    private bool _isApplyingSets;

    /// <summary>
    /// Сколько подтягиваний прошлого дня идёт прямо сейчас.
    /// </summary>
    /// <remarks>
    /// Счётчик, а не флаг: планы меняют быстро, второе подтягивание успевает начаться, пока первое
    /// ещё в пути, и с флагом более ранний <c>finally</c> погасил бы индикатор при живом втором —
    /// ввод разрешился бы с недозаполненной формой. Обратный порядок оставил бы счётчик
    /// отрицательным только при ошибке в самом счётчике, а не при гонке, то есть окно не может
    /// остаться заблокированным навсегда.
    /// </remarks>
    private int _loadingCount;

    /// <summary>
    /// Единственный общий источник подтянутых значений, если у всех подтянутых упражнений одна и
    /// та же дата; <c>null</c>, если источников нет или они с разных дней. Обнуляется при каждой
    /// перестройке окна и пересчитывается по строкам: пока форма пересобирается, дата неверна в
    /// любом случае. Одна оконная «на основе…» не может честно назвать дату при разных источниках —
    /// тогда показывается дата у каждого упражнения (<see cref="PlanExerciseViewModel.PulledFromDate"/>).
    /// </summary>
    private DateOnly? _pulledFromDate;

    /// <summary>Есть ли хотя бы одно подтянутое упражнение (источник даты). Пересчитывается в <see cref="UpdateSaveState"/>.</summary>
    private bool _hasPulledSource;

    /// <summary>
    /// Пригодность дня к сохранению, посчитанная последним <see cref="Refresh"/>.
    /// </summary>
    /// <remarks>
    /// Кэш, а не вычисление в предикате: обе команды сохранения спрашивают <c>CanExecute</c> на
    /// каждый символ, и полный перебор подходов с разбором строк повторялся бы дважды за удар.
    /// </remarks>
    private bool _canAccept;

    /// <summary>
    /// Отличается ли набранное от базы, посчитано последним <see cref="Refresh"/>.
    /// </summary>
    /// <remarks>
    /// Кэш по той же причине, что <see cref="_canAccept"/>: привязка читает геттер на каждый
    /// символ, а сравнение с базой требует сборки всей записи.
    /// </remarks>
    private bool _hasUnsavedChanges;

    /// <summary>
    /// Есть ли в собранной записи нулевой вес или нулевые повторения, посчитано последним
    /// <see cref="Refresh"/>.
    /// </summary>
    /// <remarks>
    /// Кэш по той же причине, что <see cref="_hasUnsavedChanges"/>: геттеры читаются привязкой
    /// на каждый символ. Ноль означает незаполненное поле, и дата источника остаётся после
    /// сохранения, пока такие поля есть.
    /// </remarks>
    private bool _hasZeroValues;

    /// <summary>
    /// Подавляет побочные эффекты сеттера плана, пока <see cref="LoadDateAsync"/> наполняет окно.
    /// </summary>
    /// <remarks>
    /// Сеттер зовёт перестройку и подтягивание, а <see cref="LoadDateAsync"/> после присваивания
    /// перестраивает окно ещё раз — при одном плане на две даты сеттер не сработал бы вовсе.
    /// SQLite отвечает синхронно, и подтягивание, запущенное сеттером, успевает примениться
    /// <b>до</b> этой второй перестройки: она стирает подсказки и значения прошлого дня. Пока
    /// флаг стоит, сеттер молчит, а перестройка и подтягивание зовутся явно и по порядку.
    /// </remarks>
    private bool _isLoadingDate;

    /// <summary>
    /// Активное упражнение последнего <see cref="Refresh"/>.
    /// </summary>
    /// <remarks>
    /// Эталон для <see cref="CurrentExerciseChanged"/>: <see cref="Refresh"/> уведомляет о
    /// <see cref="Current"/> при каждом проходе — набор символа примечания и «+»/«−» подхода
    /// проходят через него же, — и по самому уведомлению настоящую смену упражнения не отличить.
    /// </remarks>
    private PlanExerciseViewModel? _currentExercise;

    /// <summary>
    /// Как раскрывать примечание при смене упражнения. Значение из файла на момент открытия окна.
    /// </summary>
    /// <remarks>
    /// Читается один раз, при создании модели: сохранение параметров при уже открытом окне дня
    /// подействует при следующем открытии. Внутри окна ручное раскрытие ничем не ограничено —
    /// правило задаёт только автоматическое состояние на смене упражнения.
    /// </remarks>
    private readonly string _notesExpansion;

    /// <summary>
    /// Откуда подтягивать значения прошлого раза. Значение из файла на момент открытия окна.
    /// </summary>
    /// <remarks>
    /// Читается один раз, при создании модели: сохранение параметров при уже открытом окне дня
    /// подействует при следующем открытии. Канон задаёт <see cref="PreviousValuesSourceRules"/>,
    /// негодное значение сводится к умолчанию.
    /// </remarks>
    private readonly string _previousValuesSource;

    /// <param name="sessionRepository">Журнал тренировок.</param>
    /// <param name="planRepository">Планы тренировок: состав дня берётся из плана.</param>
    /// <param name="day">Дата, на которую открывается окно. <c>null</c> — добавляется сегодня.</param>
    /// <param name="notesExpansion">
    /// Поведение примечания при смене упражнения; негодное значение сводится к умолчанию.
    /// </param>
    /// <param name="previousValuesSource">
    /// Откуда подтягивать значения прошлого раза; негодное значение сводится к умолчанию.
    /// </param>
    public AddDayViewModel(
        ITrainingSessionRepository sessionRepository,
        ITrainingPlanRepository planRepository,
        DateOnly? day = null,
        string notesExpansion = NotesExpansionRules.Default,
        string previousValuesSource = PreviousValuesSourceRules.Default)
    {
        ArgumentNullException.ThrowIfNull(sessionRepository);
        ArgumentNullException.ThrowIfNull(planRepository);

        _sessionRepository = sessionRepository;
        _planRepository = planRepository;

        // Нормализация в конструкторе: значение приходит из файла, который правят руками, и
        // негодная опечатка не должна ронять окно.
        _notesExpansion = NotesExpansionRules.Normalize(notesExpansion);
        _previousValuesSource = PreviousValuesSourceRules.Normalize(previousValuesSource);

        // Дата кладётся в поле напрямую, а не через свойство Date: сеттер зовёт LoadDateCommand, а
        // планы в конструкторе ещё не загружены, и собственное значение DatePicker при показе окна
        // запустило бы лишнее чтение вхолостую. Первое наполнение делает InitializeCommand — сначала
        // планы, потом запись, — поэтому чтений остаётся одно.
        _date = day?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
    }

    /// <summary>Планы для выбора, по алфавиту.</summary>
    public ObservableCollection<TrainingPlan> Plans { get; } = [];

    /// <summary>Упражнения выбранного плана в порядке выполнения: кнопки окна.</summary>
    public ObservableCollection<PlanExerciseViewModel> Exercises { get; } = [];

    /// <summary>
    /// Дата в окне. Тип <see cref="DateTime"/> — из-за <c>DatePicker</c>, который по
    /// <see cref="DateOnly"/> не привязывается; доменная дата получается через <see cref="Day"/>.
    /// </summary>
    /// <remarks>
    /// Начальное значение задаёт конструктор, минуя сеттер (см. замечание там), поэтому и значение
    /// по умолчанию живёт в конструкторе, а не в инициализаторе поля.
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DateWeekdayText))]
    private DateTime? _date;

    /// <summary>
    /// Сокращение дня недели даты в квадратных скобках: «[пн]». Только для показа в поле даты.
    /// </summary>
    /// <remarks>
    /// Источник — <see cref="Dates.Weekday"/>, тот же, что у строки журнала и даты источника:
    /// подпись не редактируется и меняется только вместе с датой. При пустой дате подписи нет —
    /// пустые скобки в поле выглядели бы как пропущенный день.
    /// </remarks>
    public string DateWeekdayText =>
        Date is { } date ? $"[{Dates.Weekday(DateOnly.FromDateTime(date))}]" : string.Empty;

    /// <summary>Выбранный план.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveAndCloseCommand))]
    private TrainingPlan? _selectedPlan;

    /// <summary>
    /// Номер активного упражнения, с нуля. Навигация уведомляется ещё и в <see cref="Refresh"/>:
    /// одного атрибута мало, потому что при пересборке состава индекс не меняется, а состав
    /// меняется, и границы «‹» и «›» уезжают.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private int _currentIndex;

    /// <summary>
    /// Сообщение об отказе сохранения. Именно отказы сохранения, а не ввода: они живут до успешного
    /// сохранения, потому что день не записан и объяснение обязано дождаться, пока им займутся.
    /// Отказ по вводу показывается подсказкой <see cref="Hint"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _status = string.Empty;

    /// <summary>
    /// Подсказка об отказе по вводу в полях подходов. Общее с главным окном состояние и общий
    /// контрол показа. Разделено с <see cref="Status"/> не по удобству, а по сроку жизни: отказ о
    /// записи не должен исчезать через несколько секунд.
    /// </summary>
    public HintState Hint { get; } = new();

    /// <summary>Изменения приняты и окно должно закрыться. Окно выставляет <c>DialogResult</c> по нему.</summary>
    public bool Accepted { get; private set; }

    /// <summary>
    /// Было ли что-то сохранено за время работы окна.
    /// </summary>
    /// <remarks>
    /// Отдельное от <see cref="Accepted"/> состояние: «Сохранить» не закрывает окно, поэтому закрыть
    /// его потом можно крестиком или Esc, и <c>DialogResult</c> останется <c>null</c>. По одному
    /// <see cref="Accepted"/> главное окно тогда не узнает, что день сохранён, и не перечитает журнал.
    /// </remarks>
    public bool Saved { get; private set; }

    /// <summary>Есть ли непустое сообщение об отказе.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Идёт ли чтение из базы, и ввод в окно поэтому заблокирован.</summary>
    /// <remarks>
    /// Пока подтягивается прошлый день, набирать нельзя: ответ придёт в уже заполненные поля и
    /// затрёт набранное. Блокируется только область ввода, а кнопки сохранения — теми же
    /// <see cref="CanAccept"/>, что и всегда: на пустом дне сохранять нечего, и отдельное
    /// состояние разошлось бы с правилом пригодности.
    /// </remarks>
    public bool IsLoading => _loadingCount > 0;

    /// <summary>Идёт запись дня: обе кнопки сохранения показывают кольцо и не нажимаются.</summary>
    /// <remarks>
    /// Флаг общий на «Сохранить» и «Сохранить и закрыть»: запись одна и та же, и второе нажатие
    /// во время первой ушло бы в базу параллельно. Кольцо поэтому горит на обеих кнопках, а не
    /// только на нажатой, — иначе вторая осталась бы живой на вид.
    /// </remarks>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveAndCloseCommand))]
    private bool _isSaving;

    /// <summary>Разрешён ли ввод: обратное <see cref="IsLoading"/>.</summary>
    /// <remarks>
    /// Отдельное свойство, а не инверсия в разметке: конвертер «не наоборот» означал бы ещё одно
    /// вычисляемое выражение, которое придётся дублировать при каждой правке.
    /// </remarks>
    public bool CanFill => !IsLoading;

    /// <summary>
    /// Дата, из которой подтянуты значения, в скобках: «(на основе 08 октября 2026 [чт])».
    /// </summary>
    /// <remarks>
    /// Формат задаёт <see cref="Dates"/>, а не эта строка: он общий со строкой журнала, включая
    /// сокращение дня недели. В квадратных скобках оно отличается от круглых в журнале — там
    /// дата со днём недели стоит сама по себе, а здесь внутри уже есть скобки «на основе».
    /// Рядом с надписью «Не сохранено» строка отвечает на вопрос, откуда взялись значения, —
    /// иначе подставленные веса выглядели бы как введённые вручную.
    ///
    /// Одна оконная дата показывается, только если у всех подтянутых упражнений она одна
    /// (<see cref="_pulledFromDate"/>); при разных источниках строка пуста, а дата показывается у
    /// каждого упражнения (<see cref="PlanExerciseViewModel.PulledFromDateText"/>). Источник берётся
    /// по фактически подтянутым значениям, а не самая свежая дата среди источников записи.
    /// </remarks>
    public string PulledFromDateText =>
        _pulledFromDate is { } date
            ? Loc.T("Day.PulledFrom", Dates.Format(date), Dates.Weekday(date))
            : string.Empty;

    /// <summary>
    /// Есть ли в окне то, чего нет в базе.
    /// </summary>
    /// <remarks>
    /// Прямое сравнение с <see cref="_savedSnapshot"/>, а не признак «пользователь что-то трогал»:
    /// надпись должна гаснуть, когда внесли значение и стёрли его обратно. В отличие от
    /// <c>CanAccept</c>, изменение здесь и есть условие — та про пригодность данных.
    ///
    /// Негодный текст тоже считается изменением, иначе надпись молчала бы ровно тогда, когда
    /// кнопки погасли: <see cref="BuildSession"/> на мусоре возвращает <c>null</c>.
    ///
    /// Само сравнение живёт в <see cref="Refresh"/>: оно собирает всю запись, а геттер читается
    /// привязкой на каждый символ.
    /// </remarks>
    public bool HasUnsavedChanges => _hasUnsavedChanges;

    /// <summary>
    /// Показывать ли дату источника после сохранения: она остаётся, пока в записи есть нулевой
    /// вес или нулевые повторения.
    /// </summary>
    /// <remarks>
    /// Ноль — признак незаполненного поля: день записан, но часть значений не набрана, и дата
    /// источника отвечает на вопрос, откуда взялись подставленные веса. Без подтягивания
    /// показывать нечего: даты источника нет.
    /// </remarks>
    public bool HasPulledFromHint => _hasPulledSource && (_hasUnsavedChanges || _hasZeroValues);

    /// <summary>Есть ли надпись у кнопки «Сохранить»: «Не сохранено» или дата источника.</summary>
    public bool HasUnsavedHint => HasUnsavedChanges || HasPulledFromHint;

    /// <summary>
    /// Текст надписи у кнопки «Сохранить»: «Не сохранено» и дата источника.
    /// </summary>
    /// <remarks>
    /// «Не сохранено» гаснет после записи, а дата источника при нулевых полях остаётся
    /// (<see cref="HasPulledFromHint"/>). Текст собирается здесь, а не двумя Run в разметке:
    /// видимость частей независима, а у Run её нет. Перенос целого текста сохраняет поведение
    /// на узком окне.
    /// </remarks>
    public string UnsavedHintText
    {
        get
        {
            // Оконная дата источника есть, только если у всех подтянутых одна дата; при разных
            // источниках показывается дата у каждого упражнения, а подпись не раздувается пустым.
            var source = PulledFromDateText;

            if (!HasUnsavedChanges)
            {
                return HasPulledFromHint ? source : string.Empty;
            }

            return HasPulledFromHint && source.Length > 0
                ? Loc.T("Day.UnsavedWithSource", source)
                : Loc.T("Day.Unsaved");
        }
    }

    /// <summary>Дата в доменном виде. Пустое поле даёт сегодняшний день: записать день некуда.</summary>
    public DateOnly Day => DateOnly.FromDateTime(Date ?? DateTime.Today);

    /// <summary>
    /// Активное упражнение сменилось: окно переносит фокус в повторения первого подхода.
    /// </summary>
    /// <remarks>
    /// Событие, а не PropertyChanged по <see cref="Current"/>: то уведомление поднимается при
    /// каждом <see cref="Refresh"/> ради привязок — им нужна свежая строка даже там, где
    /// упражнение не менялось, — и смену по нему не отличить от повторного прохода. Поднимается
    /// только при изменении ссылки на строку, см. <see cref="_currentExercise"/>.
    /// </remarks>
    public event Action? CurrentExerciseChanged;

    /// <summary>Активное упражнение: его подходы показаны в центре окна.</summary>
    public PlanExerciseViewModel? Current =>
        CurrentIndex >= 0 && CurrentIndex < Exercises.Count ? Exercises[CurrentIndex] : null;

    /// <summary>Есть ли активное упражнение.</summary>
    /// <remarks>
    /// Отдельное свойство, а не вычисление в разметке: привязка индикации идёт через
    /// <see cref="Current"/>, который до выбора плана равен <c>null</c>, и тогда путь не разрешается,
    /// а привязка отдаёт значение по умолчанию целевого свойства — у <c>Visibility</c> это
    /// <c>Visible</c> (ловушка 54). Здесь источник непустой, и конвертер снова законен.
    ///
    /// Уведомляется в <see cref="Refresh"/> рядом с <see cref="Current"/>: это единственная общая
    /// точка смены текущего упражнения, а уведомления на сеттере индекса не было бы — при смене
    /// плана индекс и так ноль.
    /// </remarks>
    public bool HasCurrent => Current is not null;

    /// <summary>Заголовок окна: на добавление или на правку — по тому, есть ли запись за дату.</summary>
    public string Title => _existing is null ? Loc.T("Day.TitleAdd") : Loc.T("Day.TitleEdit");

    /// <summary>
    /// Дата изменилась — читаем запись за неё. Тот же день перечитывать незачем: иначе собственное
    /// значение <c>DatePicker</c> при открытии окна запускало бы второе чтение вхолостую.
    /// </summary>
    partial void OnDateChanged(DateTime? value)
    {
        var day = DateOnly.FromDateTime(value ?? DateTime.Today);

        if (_loadedDay != day)
        {
            LoadDateCommand.Execute(null);
        }
    }

    /// <summary>
    /// Смена плана пересобирает упражнения, наполняет их подходами и подтягивает прошлый день.
    /// </summary>
    /// <remarks>
    /// Подтягивание идёт отдельной командой, а не внутри перестройки: перестройка обязана быть
    /// синхронной (её же зовёт <see cref="LoadDateAsync"/> посреди чтения), а чтение из базы
    /// асинхронно.
    ///
    /// На время загрузки даты побочные эффекты подавлены: <see cref="LoadDateAsync"/> зовёт
    /// перестройку и подтягивание сам, после присваивания, иначе его перестройка стёрла бы
    /// синхронно применённый ответ подтягивания (см. <see cref="_isLoadingDate"/>).
    /// </remarks>
    partial void OnSelectedPlanChanged(TrainingPlan? value)
    {
        if (_isLoadingDate)
        {
            return;
        }

        RebuildWindow();

        LoadPreviousCommand.Execute(null);
    }

    /// <summary>
    /// Подставляет ли подходы записи в строки упражнений.
    /// </summary>
    /// <remarks>
    /// Запись за дату принадлежит одному плану. Пока выбран другой, показывать их нельзя: одно
    /// упражнение может входить в оба плана, и тогда в полях чужого плана появились бы подходы из
    /// записи. Идентификатор плана сравнивается, а не название: планы переименовывают.
    /// </remarks>
    private bool ShowsStoredSets => _existing is { PlanId: > 0 } stored && stored.PlanId == SelectedPlan?.Id;

    partial void OnCurrentIndexChanged(int value) => Refresh();

    /// <summary>Загружает планы. Вызывается окном при загрузке.</summary>
    [RelayCommand]
    private async Task InitializeAsync()
    {
        var plans = await _planRepository.GetAllAsync().ConfigureAwait(true);

        Plans.Clear();

        // Порядок тот же, что в окне планов: сравнение кодов Unicode совпадает с тем, что делает
        // база, и даёт русский алфавит.
        foreach (var plan in plans.OrderBy(plan => plan.Name, StringComparer.Ordinal))
        {
            Plans.Add(plan);
        }

        await LoadDateAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// Перечитывает запись за текущую дату и наполняет окно: план, упражнения, подходы.
    /// </summary>
    /// <remarks>
    /// Запись за дату одна, поэтому окно само знает, добавление это или правка, и вызывающему не
    /// нужно передавать режим: иначе дата, изменённая после открытия, осталась бы в режиме
    /// добавления и упёрлась бы в занятую дату. Сначала план, потом сброс активного упражнения,
    /// потом подходы: смена плана перестраивает кнопки, и подходы наполняются на готовых строках.
    /// </remarks>
    [RelayCommand]
    private async Task LoadDateAsync()
    {
        var requestedDay = Day;

        var existing = await _sessionRepository.GetByDateAsync(requestedDay).ConfigureAwait(true);

        // Пока читалось, дату могли поменять: ответы возвращаются не по порядку, и без этой
        // проверки в окне остались бы подходы чужого дня.
        if (requestedDay != Day)
        {
            return;
        }

        _loadedDay = requestedDay;
        _existing = existing;

        // Снимок берётся с прочитанной записи, а не собирается заново из полей: так эталоном
        // становится то, что действительно лежит в базе, и смена даты гасит надпись сразу.
        //
        // Присваивается до перестройки окна. Само по себе это страховка, а не лечение: пока
        // состояние задаётся сверху, пересчёт подавлен. Но эталон обязан стоять раньше любого
        // уведомления, которое его читает, иначе новая правка снова получит старое значение.
        _savedSnapshot = existing;

        var plan = SelectPlan(existing);

        Status = existing is null || plan is not null
            ? string.Empty
            : Loc.T("Day.PlanRemoved");

        // Сеттер на время присваивания подавлен: его перестройка и подтягивание обогнали бы
        // перестройку ниже и были бы ею стёрты (см. _isLoadingDate).
        _isLoadingDate = true;

        try
        {
            SelectedPlan = plan;
        }
        finally
        {
            _isLoadingDate = false;
        }

        // Перестройка и подтягивание зовутся явно и по порядку: сеттер SelectedPlan сработал бы
        // не всегда — у двух дат план один, значение не меняется, — а ответ подтягивания обязан
        // примениться к готовым строкам, а не быть стёртым следующей перестройкой.
        RebuildWindow();

        LoadPreviousCommand.Execute(null);

        OnPropertyChanged(nameof(Title));
    }

    /// <summary>Находит план записи среди доступных — по идентификатору, а не по названию.</summary>
    private TrainingPlan? SelectPlan(TrainingSession? session) =>
        session is null ? null : Plans.SingleOrDefault(plan => plan.Id == session.PlanId);

    /// <summary>Подтягивает прошлый день: значения при добавлении, подсказки при правке.</summary>
    /// <remarks>
    /// При добавлении веса становятся значениями, а повторения — подсказками. За день, который
    /// уже записан, показываются подходы самой записи: прошлый день ставится только подсказками
    /// в нулевые поля и значения записи не затирает.
    ///
    /// Дата и план запоминаются **до** чтения, а проверяются после: планы переключают быстро, и без
    /// проверки в окно попали бы веса того плана, который выбрали минуту назад. Тот же приём, что в
    /// <see cref="LoadDateAsync"/> (ловушка 37).
    ///
    /// У команды нет <c>CanExecute</c>, и это осознанно: <c>ICommand.Execute</c> его проверяет, и
    /// второй план во время загрузки просто не запустил бы чтение — форма осталась бы пустой.
    /// Блокируется ввод, а не логика.
    /// </remarks>
    [RelayCommand]
    private async Task LoadPreviousAsync()
    {
        if (SelectedPlan is not { } plan)
        {
            return;
        }

        var requestedDay = Day;
        var requestedPlanId = plan.Id;

        _loadingCount++;
        UpdateLoading();

        try
        {
            // Единственное ветвление по источнику: дальше подтягивание одинаково, ответ всегда
            // одна запись. В AnyPlan исходная сессия собирается по последнему выполнению каждого
            // упражнения независимо от плана; совпадение внутри неё — по идентификатору, как и
            // в SamePlan.
            TrainingSession? previous;

            if (_previousValuesSource == PreviousValuesSourceRules.AnyPlan)
            {
                previous = await _sessionRepository
                    .GetPreviousAnyPlanAsync(
                        plan.Exercises.Select(exercise => exercise.Id).ToArray(),
                        requestedDay)
                    .ConfigureAwait(true);
            }
            else
            {
                previous = await _sessionRepository
                    .GetPreviousByPlanAsync(requestedPlanId, requestedDay)
                    .ConfigureAwait(true);
            }

            // Ответ на сменённый план или сменённую дату выбрасывается целиком: подставить веса
            // не того, что сейчас выбрано, хуже, чем не подставить ничего. (Про план-ИСТОЧНИК
            // значений решает настройка _previousValuesSource; эта проверка — про план окна.)
            if (previous is null || Day != requestedDay || SelectedPlan?.Id != requestedPlanId)
            {
                return;
            }

            // Режим определяется на момент применения, а не на момент запуска: пока шло чтение,
            // день могли сохранить, и значения поверх формы затёрли бы набранное.
            if (_existing is null)
            {
                ApplyPreviousSets(previous);
            }
            else
            {
                ApplyPreviousHints(previous);
            }

            // Подсказка прошлого дня появилась после наполнения строк, и смены текущего
            // упражнения уже не будет: правило применяется явно.
            ApplyNotesExpansion();
        }
        finally
        {
            _loadingCount--;
            UpdateLoading();

            // Пересчёт и на отказе: пустой ответ и выброшенный ответ — тоже состояние формы.
            Refresh();
        }
    }

    /// <summary>Подставляет подходы прошлого дня в поля упражнений плана.</summary>
    /// <remarks>
    /// Веса становятся значениями, повторения и примечание — подсказками: подходы отличаются
    /// повторениями гораздо чаще, чем весом, а молчаливая подстановка прошлого числа записала бы в
    /// журнал то, чего в этот раз не делали.
    ///
    /// Наполнение идёт под <c>_isApplyingSets</c>: иначе надпись «Не сохранено» мигала бы на
    /// каждом подходе. Дата источника ставится после наполнения, чтобы уведомление ушло с готовым
    /// значением. Сопоставление упражнений — <see cref="ExerciseMatching"/> (по идентификатору,
    /// не по названию — упражнение могли переименовать; плюс прямое наследование), как и в
    /// <see cref="ApplyExistingSets"/>.
    /// </remarks>
    private void ApplyPreviousSets(TrainingSession previous)
    {
        _isApplyingSets = true;

        try
        {
            foreach (var row in Exercises)
            {
                var entry = ExerciseMatching.FindMatching(row.Exercise, previous.Exercises);

                row.Sets.Clear();

                // Примечание подтягивается подсказкой и всегда с нуля: в форме его ещё нет, и
                // прежнее значение у упражнения, которое в прошлый раз не делали, показало бы
                // подсказку от чужого упражнения.
                row.NoteText = string.Empty;
                row.NotePlaceholder = entry?.Notes ?? string.Empty;

                // Дата источника — своя у каждого упражнения: в «из любого плана» оно приходит из
                // своего последнего выполнения. SourceDate заполняет собранный ответ; иначе — дата
                // записи-источника. Не подтянутое упражнение источника не имеет.
                row.PulledFromDate = entry is null ? null : entry.SourceDate ?? previous.Date;

                if (entry is not null)
                {
                    foreach (var set in entry.Sets)
                    {
                        row.Sets.Add(ToSetInput(set, repetitionsAsPlaceholder: true));
                    }
                }

                // Упражнение, которого в прошлый раз не делали, получает одно пустое поле — кнопки
                // «+» и «−» с ним работают так же.
                if (row.Sets.Count == 0)
                {
                    row.Sets.Add(new SetInputViewModel());
                }
            }
        }
        finally
        {
            _isApplyingSets = false;
        }
    }

    /// <summary>
    /// Ставит прошлый день подсказками в нулевые поля записи: ноль означает, что значение не
    /// указывали, и прошлое число полезно как ориентир, но значением записи оно не становится.
    /// Пустое примечание записи получает подсказкой примечание прошлого дня — по тому же
    /// правилу: незаполненное поле сверяется с прошлым разом, а не подменяется им.
    /// </summary>
    /// <remarks>
    /// Подсказка ставится только ненулевому прошлому значению: «0» подсказкой не показывается —
    /// то же правило, что в <see cref="ToSetInput"/>. Сопоставление подходов — по порядку, как в
    /// <see cref="ApplyPreviousSets"/>: подходы в записях стоят в порядке выполнения. Наполнение
    /// под <c>_isApplyingSets</c>: очистка нулевого веса на миг меняет форму, и надпись
    /// «Не сохранено» не должна мигать. Дата источника ставится, только если подсказка появилась:
    /// без подсказок показывать в скобках нечего.
    /// </remarks>
    private void ApplyPreviousHints(TrainingSession previous)
    {
        _isApplyingSets = true;

        try
        {
            foreach (var row in Exercises)
            {
                // Сброс перед применением: повторный вызов без перестройки не должен оставлять
                // прежнюю дату источника у строки, у которой в этот раз подсказки не появилось.
                row.PulledFromDate = null;

                var entry = ExerciseMatching.FindMatching(row.Exercise, previous.Exercises);

                if (entry is null)
                {
                    continue;
                }

                var rowHint = false;

                // Примечание записи пусто — прошлое показывается подсказкой; заполненное
                // примечание правится как значение, и подсказка под ним не нужна.
                if (row.NoteText.Length == 0 && !string.IsNullOrEmpty(entry.Notes))
                {
                    row.NotePlaceholder = entry.Notes;
                    rowHint = true;
                }

                // Список, а не ICollection: сопоставление идёт по порядку, а индекса у
                // ICollection нет. Порядок подходов из базы — по Order (см. репозиторий).
                var previousSets = entry.Sets.ToList();

                for (var index = 0; index < row.Sets.Count && index < previousSets.Count; index++)
                {
                    var set = row.Sets[index];
                    var previousSet = previousSets[index];

                    if (set.TryParseWeight(out var weight) && weight == 0m && previousSet.Weight > 0m)
                    {
                        set.WeightPlaceholder = previousSet.Weight.ToString("0.##", CultureInfo.CurrentCulture);
                        set.WeightText = string.Empty;
                        rowHint = true;
                    }

                    if (set.TryParseRepetitions(out var repetitions) && repetitions == 0 && previousSet.Repetitions > 0)
                    {
                        set.RepetitionPlaceholder = previousSet.Repetitions.ToString(CultureInfo.CurrentCulture);
                        rowHint = true;
                    }
                }

                // Дата источника у подсказки — своя у каждого упражнения (см. ApplyPreviousSets).
                if (rowHint)
                {
                    row.PulledFromDate = entry.SourceDate ?? previous.Date;
                }
            }
        }
        finally
        {
            _isApplyingSets = false;
        }
    }

    /// <summary>Сообщает о смене состояния чтения.</summary>
    /// <remarks>
    /// Оба свойства уведомляются отсюда и только отсюда: они вычисляются от одного и того же
    /// счётчика, и уведомление по одному разошлось бы с другим. Дата источника уведомляется в
    /// <see cref="Refresh"/> после пересчёта по строкам, а не здесь.
    /// </remarks>
    private void UpdateLoading()
    {
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(CanFill));
    }

    /// <summary>Заполняет подходы упражнений содержимым записи за дату либо очищает их.</summary>
    /// <remarks>
    /// Очистка обязательна и при переходе на дату без записи: смена даты не должна оставлять то, что
    /// набрано для другой.
    ///
    /// Идемпотентна: зовётся и из <see cref="OnSelectedPlanChanged"/>, и из
    /// <see cref="LoadDateAsync"/>, а пересекаются при загрузке дня. Дубликат безвреден: поля
    /// очищаются и заполняются заново из той же записи.
    ///
    /// Упражнение, удалённое из плана или из справочника, в окне не показать: кнопки перечисляют
    /// упражнения плана. На сохранении оно выпадет из записи.
    /// </remarks>
    private void ApplyExistingSets()
    {
        var stored = ShowsStoredSets ? _existing : null;

        foreach (var row in Exercises)
        {
            var entry = stored is null ? null : ExerciseMatching.FindMatching(row.Exercise, stored.Exercises);

            row.Sets.Clear();

            // Примечание здесь — значение, а не подсказка: показывается то, что записано за этот
            // день, и пользователь правит его, а не сверяется с прошлым разом.
            row.NoteText = entry?.Notes ?? string.Empty;
            row.NotePlaceholder = string.Empty;

            if (entry is not null)
            {
                foreach (var set in entry.Sets)
                {
                    row.Sets.Add(ToSetInput(set, repetitionsAsPlaceholder: false, isFromRecord: true));
                }
            }

            // Пустое упражнение всё равно получает одно пустое поле, иначе подход негде набрать.
            if (row.Sets.Count == 0)
            {
                row.Sets.Add(new SetInputViewModel());
            }
        }

        Refresh();
    }

    /// <summary>Подход записи журнала в виде полей окна.</summary>
    /// <remarks>
    /// Общее место и для правки дня, и для подтягивания прошлого: формат веса один, и разъехался
    /// бы он только в одном из двух путей — а видно это как «60» в одном поле и «60,0» в другом.
    /// При <paramref name="repetitionsAsPlaceholder"/> повторения попадают в подсказку, а не в
    /// поле: значение прошлого раза показывается, но не сохраняется.
    /// </remarks>
    /// <param name="set">Подход записи журнала.</param>
    /// <param name="repetitionsAsPlaceholder">Показать ли повторения плейсхолдером.</param>
    /// <param name="isFromRecord">
    /// Подход собран из записи дня: он обязан пережить пересохранение, даже когда оба поля
    /// нулевые и показаны пустыми с подсказками (<see cref="SetInputViewModel.IsFromRecord"/>).
    /// </param>
    private static SetInputViewModel ToSetInput(TrainingSet set, bool repetitionsAsPlaceholder, bool isFromRecord = false)
    {
        // Ноль повторений означает, что поле тогда просто не заполняли: подсказка «0» читалась бы
        // как «делай ноль повторений». Вес нулевым быть может и по делу, поэтому подсказка про него
        // есть.
        var repetitions = set.Repetitions > 0
            ? set.Repetitions.ToString(CultureInfo.CurrentCulture)
            : string.Empty;

        return new SetInputViewModel
        {
            IsFromRecord = isFromRecord,
            WeightText = set.Weight.ToString("0.##", CultureInfo.CurrentCulture),

            // Форматируется по текущей культуре: в русской раскладке десятичный разделитель — запятая,
            // и это ровно тот вид, в котором поле разбирается обратно.
            RepetitionText = repetitionsAsPlaceholder ? string.Empty : repetitions,
            RepetitionPlaceholder = repetitionsAsPlaceholder ? repetitions : string.Empty,
        };
    }

    /// <summary>
    /// Собирает упражнения выбранного плана заново: смена плана переписывает состав дня, иначе
    /// подходы старого плана остались бы в новом.
    /// </summary>
    private void BuildExercises()
    {
        UnsubscribeFromRows();

        Exercises.Clear();

        if (SelectedPlan is null)
        {
            SelectFirstExercise();
            return;
        }

        var number = 1;

        foreach (var exercise in SelectedPlan.Exercises)
        {
            var row = PlanExerciseViewModel.Create(exercise, number++);

            Exercises.Add(row);
        }

        SubscribeToRows();

        // Активным по умолчанию становится первое упражнение: с пустым выбором открывать окно
        // незачем, а выбирать первое вручную — лишний шаг.
        SelectFirstExercise();
    }

    /// <summary>Перестраивает окно под текущий план и подходы, не показывая промежуточных состояний.</summary>
    /// <remarks>
    /// Подавление охватывает обе операции целиком, а не каждую по отдельности: между
    /// <see cref="BuildExercises"/> и <see cref="ApplyExistingSets"/> форма ещё пуста, и признак
    /// «есть несохранённое» на этот миг честно отвечает «отличается» — надпись вспыхивает.
    ///
    /// Дата источника обнуляется здесь же: перестройка сама стирает значения, и оставить дату, из
    /// которой они пришли, значило бы показать в скобках прошлый день у пустых полей.
    /// </remarks>
    private void RebuildWindow()
    {
        _pulledFromDate = null;
        _hasPulledSource = false;

        // Уведомление здесь не нужно: смена плана зовёт LoadPreviousCommand, а тот даже на правке
        // доводит дело до UpdateLoading.
        _isApplyingSets = true;

        try
        {
            BuildExercises();
            ApplyExistingSets();
        }
        finally
        {
            _isApplyingSets = false;
        }

        // Отдельный вызов, а не полагание на смену текущего упражнения: строки уже новые, и
        // признак сменился ещё в BuildExercises, когда примечания были пусты. После ApplyExistingSets
        // примечание может быть заполнено, и правило нужно применить к готовому содержимому.
        ApplyNotesExpansion();

        // Единственное уведомление за перестройку — уже с готовым значением.
        Refresh();
    }

    /// <summary>Раскрывает или сворачивает примечание текущего упражнения по настройке.</summary>
    /// <remarks>
    /// Только на смене упражнения и после наполнения примечаний: внутри одного упражнения ручное
    /// состояние не трогается, иначе набор текста перебивал бы свёрнутое или раскрытое поле.
    /// </remarks>
    private void ApplyNotesExpansion()
    {
        if (Current is not { } row)
        {
            return;
        }

        row.IsNotesExpanded = NotesExpansionRules.IsExpanded(
            _notesExpansion,
            row.HasNote,
            row.HasNotePlaceholder);
    }

    /// <summary>Подписывает состав на изменения: появление и исчезновение подходов, ввод в них и правку примечания.</summary>
    /// <remarks>
    /// Подписка на все упражнения, а не на видимое, и это не разница в оптимизации. Снимок и признак
    /// «есть несохранённое» считаются по всему дню, и подписка только на видимое означала бы, что
    /// ввод в другое упражнение не обновляет ничего.
    ///
    /// Отписка снимает и подписки на подходы: у строк свой состав, и на новый набор они навешиваются
    /// заново. Подписка на саму строку нужна ради примечания: оно лежит не в подходе, и без неё
    /// правка молча не обновила бы ни надпись, ни активность кнопок сохранения.
    /// </remarks>
    private void SubscribeToRows()
    {
        foreach (var row in Exercises)
        {
            row.PropertyChanged += OnRowPropertyChanged;
            row.Sets.CollectionChanged += OnSetsCollectionChanged;

            foreach (var set in row.Sets)
            {
                set.PropertyChanged += OnSetPropertyChanged;
            }
        }
    }

    /// <summary>Снимает подписки со всех упражнений и их подходов.</summary>
    private void UnsubscribeFromRows()
    {
        foreach (var row in Exercises)
        {
            row.PropertyChanged -= OnRowPropertyChanged;
            row.Sets.CollectionChanged -= OnSetsCollectionChanged;

            foreach (var set in row.Sets)
            {
                set.PropertyChanged -= OnSetPropertyChanged;
            }
        }
    }

    private void OnSetsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (sender is not ObservableCollection<SetInputViewModel> sets)
        {
            return;
        }

        // Новый подход подписан сразу: пока он не подписан, ввод в него не обновляет ни кнопки
        // сохранения, ни надпись. Отписка перед навешиванием — чтобы повторный вызов не накопился.
        foreach (var set in sets)
        {
            set.PropertyChanged -= OnSetPropertyChanged;
            set.PropertyChanged += OnSetPropertyChanged;
        }

        Refresh();
    }

    /// <summary>Изменение подхода пересчитывает окно.</summary>
    /// <remarks>
    /// Производные признаки пропускаются: <c>IsValid</c>, <c>HasData</c>,
    /// <c>HasRepetitionPlaceholder</c> и <c>HasWeightPlaceholder</c> поднимаются вслед за самими
    /// полями и пересчёт не требуют, а реакция на них считала бы состояние трижды за один удар.
    /// Незнакомое свойство, наоборот, пересчитывает: новое поле не останется без обновления, даже
    /// если его забудут перечислить.
    /// </remarks>
    private void OnSetPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SetInputViewModel.IsValid)
            or nameof(SetInputViewModel.HasData)
            or nameof(SetInputViewModel.HasRepetitionPlaceholder)
            or nameof(SetInputViewModel.HasWeightPlaceholder))
        {
            return;
        }

        Refresh();
    }

    /// <summary>Правка примечания пересчитывает окно целиком.</summary>
    /// <remarks>
    /// По списку свойств, а не безусловно — единственное место в окне, где так: у строки упражнения
    /// есть <c>IsSelected</c>, и его пишет сам <see cref="Refresh"/>, поэтому безусловная реакция
    /// гоняла бы пересчёт по кругу Refresh → IsSelected → Refresh. У подходов такой проблемы нет:
    /// их свойства никто извне не пишет. Список полей примечания исчерпывающий — третьего
    /// текстового поля у упражнения нет.
    /// </remarks>
    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlanExerciseViewModel.NoteText)
            or nameof(PlanExerciseViewModel.NotePlaceholder))
        {
            Refresh();
        }
    }

    /// <summary>Приводит окно в согласованное состояние: активное упражнение, отметки, активность команд.</summary>
    /// <remarks>
    /// Здесь же уведомляется <see cref="Current"/>, и это обязательно: привязки <c>Current.Sets</c>
    /// и <c>Current.Name</c> подписываются на это свойство, а глубже подписаться они не могут,
    /// пока оно <c>null</c>. Уведомления на <c>CurrentIndex</c> не годилось: при смене плана и при
    /// открытии окна индекс и так ноль, уведомление не поднимается — и область подходов остаётся
    /// пустой, пока пользователь не переключит упражнение.
    ///
    /// Через <see cref="Refresh"/> проходят все изменения состава, поэтому уведомление о текущем
    /// упражнении нельзя забыть в будущей правке. Рядом уведомляется и <see cref="HasCurrent"/>:
    /// поднять его больше негде. Подписки на состав идут в <see cref="SubscribeToRows"/>, а не
    /// здесь: Refresh зовётся часто, и навешивание подписок в нём создавало бы их заново.
    /// </remarks>
    private void Refresh()
    {
        for (var index = 0; index < Exercises.Count; index++)
        {
            Exercises[index].IsSelected = index == CurrentIndex;
        }

        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(HasCurrent));

        // Смена упражнения определяется здесь, а не в сеттере CurrentIndex: при перестройке состава
        // (смена плана, даты, открытие окна) индекс и так ноль, и уведомления сеттера не было бы.
        var previousExercise = _currentExercise;
        _currentExercise = Current;

        if (!ReferenceEquals(previousExercise, _currentExercise))
        {
            // Правило применяется до уведомления: подписчики увидят уже готовое состояние.
            ApplyNotesExpansion();

            CurrentExerciseChanged?.Invoke();
        }

        AddSetCommand.NotifyCanExecuteChanged();
        RemoveSetCommand.NotifyCanExecuteChanged();

        // Пригодность и признак несохранённого считаются здесь один раз: оба зависят от одного и
        // того же собранного дня, а предикаты и привязки читаются на каждый символ.
        UpdateSaveState();

        // Обе кнопки сохранения проверяют одно и то же условие, поэтому обновляются вместе:
        // «Сохранить» на Ctrl+S не обновлять нельзя — иначе после негодного ввода горячая клавиша
        // звала бы сохранение при серой кнопке.
        SaveCommand.NotifyCanExecuteChanged();
        SaveAndCloseCommand.NotifyCanExecuteChanged();

        // Навигация обновляется здесь, а не только на CurrentIndex: через сеттер индекса она
        // срабатывает лишь при реальной смене значения, а при открытии окна индекс и так ноль —
        // WPF остаётся с тем CanExecute, что спросил до загрузки упражнений.
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();

        // Признак несохранённого считается здесь же: он зависит от состава и от ввода, а через
        // [ObservableProperty] не поднялся бы. На время наполнения уведомление подавлено.
        // Надпись у «Сохранить» зависит и от даты источника, поэтому уведомляется вместе с ним.
        if (!_isApplyingSets)
        {
            OnPropertyChanged(nameof(PulledFromDateText));
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(HasPulledFromHint));
            OnPropertyChanged(nameof(HasUnsavedHint));
            OnPropertyChanged(nameof(UnsavedHintText));
        }
    }

    /// <summary>Пересчитывает пригодность сохранения и признак несохранённого за один проход.</summary>
    /// <remarks>
    /// Обе величины зависят от одного и того же собранного дня, поэтому запись собирается здесь
    /// один раз, а геттеры только читают результат. Иначе на каждый символ приходилось бы три
    /// полные сборки: две из предикатов команд и одна из привязки.
    /// </remarks>
    private void UpdateSaveState()
    {
        RecomputePulledSource();

        if (SelectedPlan is not { } plan)
        {
            _canAccept = false;
            _hasUnsavedChanges = false;
            _hasZeroValues = false;
            return;
        }

        var current = BuildSession(plan);

        _canAccept = Exercises.Any(row => row.HasData)
            && Exercises.All(row => row.Sets.All(set => set.IsValid));

        _hasUnsavedChanges = current is null
            ? Exercises.Any(row => row.HasData)
            : Differs(_savedSnapshot, current);

        // Ноль в записи — признак незаполненного поля: дата источника обязана пережить
        // сохранение, пока такие поля есть. Негодный текст запись не собирает, но при нём
        // горит «Не сохранено», и дата источника показывается вместе с ним.
        _hasZeroValues = current is not null
            && current.Exercises.Any(entry => entry.Sets.Any(set => set.Weight == 0m || set.Repetitions == 0));
    }

    /// <summary>
    /// Пересчитывает оконный источник подтянутых значений по строкам.
    /// </summary>
    /// <remarks>
    /// <see cref="_hasPulledSource"/> — есть ли хоть одно подтянутое упражнение. <see cref="_pulledFromDate"/>
    /// оконной «на основе…» показывается, только если у всех подтянутых одна дата; при разных
    /// источниках он <c>null</c>, а дата показывается у каждого упражнения. Не подтянутые упражнения
    /// в дату не входят. Источник берётся из строк, а не из даты записи: в «из любого плана» у
    /// каждого упражнения свой источник, и одна дата записи (максимум) показала бы не ту, откуда
    /// взяты значения.
    /// </remarks>
    private void RecomputePulledSource()
    {
        var pulled = Exercises
            .Select(row => row.PulledFromDate)
            .Where(date => date is not null)
            .Select(date => date!.Value)
            .ToList();

        _hasPulledSource = pulled.Count > 0;

        var distinct = pulled.Distinct().ToList();
        _pulledFromDate = distinct.Count == 1 ? distinct[0] : null;
    }

    /// <summary>
    /// Смещается ли активное упражнение на <paramref name="delta"/> позиций.
    /// </summary>
    /// <remarks>
    /// Проверка и выполнение разделены, как у любой команды [RelayCommand], поэтому граница
    /// повторяется в самом переходе — иначе команда, вызванная программно, уводила бы индекс за
    /// пределы списка (ловушка 46). Обе половины живут рядом, чтобы не разъехались.
    /// </remarks>
    private bool CanMoveTo(int delta) =>
        CurrentIndex + delta >= 0 && CurrentIndex + delta < Exercises.Count;

    private void MoveTo(int delta)
    {
        if (CanMoveTo(delta))
        {
            CurrentIndex += delta;
        }
    }

    /// <summary>Сбрасывает активное упражнение на первое.</summary>
    /// <remarks>
    /// Отдельный метод, а не присваивание в <see cref="LoadDateAsync"/>, потому что свойство
    /// <c>CurrentIndex</c> само уведомление не поднимет: там, где упражнений больше одного, индекс
    /// уже 0. <see cref="Refresh"/> звать нужно явно — иначе отметки активности остались бы от
    /// прежнего упражнения.
    /// </remarks>
    private void SelectFirstExercise()
    {
        CurrentIndex = 0;

        Refresh();
    }

    [RelayCommand]
    private void SelectExercise(PlanExerciseViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        CurrentIndex = Exercises.IndexOf(row);
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void Previous() => MoveTo(-1);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next() => MoveTo(1);

    private bool CanGoPrevious() => CanMoveTo(-1);

    private bool CanGoNext() => CanMoveTo(1);

    private bool CanAddSet() => Current is not null;

    private bool CanRemoveSet() => Current is { Sets.Count: > 0 };

    /// <summary>
    /// Добавляет подход активному упражнению. Вес нового подхода — вес предыдущего: подходы одного
    /// упражнения отличаются повторениями гораздо чаще, чем весом.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddSet))]
    private void AddSet()
    {
        if (Current is not { } row)
        {
            return;
        }

        row.Sets.Add(new SetInputViewModel
        {
            WeightText = row.Sets.Count > 0 ? row.Sets[^1].WeightText : string.Empty,
        });

        Refresh();
    }

    /// <summary>Убирает самый правый подход активного упражнения.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveSet))]
    private void RemoveSet()
    {
        if (Current is not { Sets.Count: > 0 } row)
        {
            return;
        }

        row.Sets.RemoveAt(row.Sets.Count - 1);

        Refresh();
    }

    /// <summary>Обе кнопки сохранения активны, когда день есть чем наполнить и в полях нет мусора.</summary>
    /// <remarks>
    /// Требование «изменилось что-то» здесь не годится: день, набранный заново на ту же дату,
    /// должен сохраняться. Вместо этого проверяется пригодность: пустой день сохранять нечего, а
    /// негодный текст разбирать нечем.
    ///
    /// Упражнение с одним примечанием и без подходов день наполняет — по тому же решению, что и
    /// <see cref="BuildSession"/>.
    ///
    /// Предикат только читает посчитанное в <see cref="UpdateSaveState"/>: обе команды
    /// спрашивают его на каждый символ, и перебор подходов с разбором строк был бы двойной работой.
    /// </remarks>
    private bool CanAccept() => _canAccept && !IsSaving;

    /// <summary>Сохраняет день и закрывает окно.</summary>
    [RelayCommand(CanExecute = nameof(CanAccept))]
    private Task SaveAndCloseAsync() => SaveInternalAsync(close: true);

    /// <summary>Сохраняет день и оставляет окно открытым.</summary>
    /// <remarks>
    /// У этой кнопки <see cref="Accepted"/> не выставляется: окно после неё остаётся открытым, и
    /// закрыть его можно крестиком или Esc. Повторное сохранение идёт уже как правка.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanAccept))]
    private Task SaveAsync() => SaveInternalAsync(close: false);

    /// <summary>Сохраняет день, при <paramref name="close"/> — закрывает окно.</summary>
    /// <remarks>
    /// После сохранения без закрытия присваивается <c>_existing</c>, и это не косметика: запись уже в
    /// базе, поэтому второе нажатие «Сохранить» без этого пошло бы в <c>AddAsync</c> и упёрлось бы в
    /// занятую дату — на собственной же правке. Состояние «день уже записан» должно следовать за
    /// первым же сохранением, а не за закрытием окна.
    /// </remarks>
    /// <param name="close">Закрывать ли окно после сохранения.</param>
    private async Task SaveInternalAsync(bool close)
    {
        if (SelectedPlan is not { } plan)
        {
            return;
        }

        var session = BuildSession(plan);

        if (session is null)
        {
            return;
        }

        // SQLite под EF Core отвечает синхронно: без фона окно замирало бы вместе с кольцом
        // загрузки. Запись собрана выше, привязанных к интерфейсу объектов репозиторий не трогает.
        IsSaving = true;

        bool saved;

        try
        {
            saved = _existing is null
                ? await AddAsync(session).ConfigureAwait(true)
                : await UpdateAsync(session).ConfigureAwait(true);
        }
        finally
        {
            IsSaving = false;
        }

        if (!saved)
        {
            return;
        }

        // Сброс сообщения об отказе: после успешного сохранения над полями не должно висеть «за эту
        // дату уже есть запись» от прошлой попытки.
        Status = string.Empty;

        // Присваивается вся собранная запись, а не её копия: у неё уже есть идентификатор, который
        // репозиторий записал при AddAsync, и следующее сохранение должно уйти в UpdateAsync по нему.
        _existing = session;

        // Снимок обновляется здесь же: надпись должна погаснуть сразу после сохранения, а снимок —
        // ровно то, что теперь лежит в базе.
        _savedSnapshot = session;

        Saved = true;

        if (close)
        {
            Accepted = true;
        }

        // Приватные сеттеры не дают сгенерировать уведомления автоматически, а окно ждёт их. Title —
        // по той же причине: после сохранения без закрытия заголовок меняется на «Правка дня», и в
        // базе это теперь правка.
        //
        // Accepted поднимается ПОСЛЕДНИМ: окно на нём зовёт Close(), а Close() синхронно снимает
        // подписки на это событие и SavedChanged. Поднятый раньше, Saved окно уже не услышит, и
        // журнал не перечитается по «Сохранить и закрыть». Saved раньше → SavedChanged → перечитка
        // стартует до закрытия и не зависит от подписок окна.
        OnPropertyChanged(nameof(Saved));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Accepted));

        Refresh();
    }

    /// <summary>Отличается ли набранное от того, что лежит в базе.</summary>
    /// <remarks>
    /// Отдельная чистая функция, а не только вычисляемое свойство: правило многослойное (план,
    /// состав, подходы по порядку) и его надо проверить тестом, не поднимая окно.
    ///
    /// Сравнивается по порядку, а не как множество: перестановка подходов меняет день, и сравнение
    /// множеств её пропустило бы. Обе стороны приходят из <c>BuildSession</c>, то есть уже
    /// разобранные, и потому одинаково видят и «60» → «60,0», и перестановку.
    /// </remarks>
    /// <param name="saved">Снимок того, что лежит в базе, или <c>null</c>, если записи нет.</param>
    /// <param name="current">То, что сохранилось бы при нажатии кнопки.</param>
    public static bool Differs(TrainingSession? saved, TrainingSession? current)
    {
        // Записи нет — сохранять есть что тогда и только тогда, когда набрано хоть что-то.
        if (saved is null)
        {
            return current is { Exercises.Count: > 0 };
        }

        if (current is null)
        {
            return true;
        }

        if (saved.PlanId != current.PlanId || saved.PlanName != current.PlanName)
        {
            return true;
        }

        return !SetsMatch(saved, current);
    }

    /// <summary>Совпадают ли упражнения и подходы записей.</summary>
    private static bool SetsMatch(TrainingSession saved, TrainingSession current)
    {
        var savedEntries = saved.Exercises.ToList();
        var currentEntries = current.Exercises.ToList();

        if (savedEntries.Count != currentEntries.Count)
        {
            return false;
        }

        for (var index = 0; index < savedEntries.Count; index++)
        {
            if (!EntriesMatch(savedEntries[index], currentEntries[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EntriesMatch(ExerciseEntry saved, ExerciseEntry current)
    {
        if (saved.ExerciseId != current.ExerciseId || saved.ExerciseName != current.ExerciseName)
        {
            return false;
        }

        // Примечание сравнивается нормализованным — тем же, что уходит в базу. Без этого пробелы по
        // краям, оставшиеся от прежней редакции, горели бы надписью на ненабранном поле.
        if (NormalizeNote(saved.Notes) != NormalizeNote(current.Notes))
        {
            return false;
        }

        return saved.Sets.Count == current.Sets.Count
            && saved.Sets.Zip(current.Sets, SetsEqual).All(equal => equal);
    }

    /// <summary>Приводит примечание к сравнимому виду: края срезаны, пустое — <c>null</c>.</summary>
    /// <remarks>
    /// Одна функция на запись и на сравнение: обе стороны должны решать «пусто или нет» одинаково,
    /// иначе надпись горела бы на поле, которое сохранилось бы ровно тем же, что лежит в базе.
    /// </remarks>
    private static string? NormalizeNote(string? note)
    {
        var trimmed = note?.Trim();

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static bool SetsEqual(TrainingSet saved, TrainingSet current) =>
        saved.Order == current.Order
        && saved.Repetitions == current.Repetitions
        && saved.Weight == current.Weight;

    /// <summary>Собирает запись дня из введённых подходов.</summary>
    /// <remarks>
    /// Упражнение без введённых подходов и без примечания в запись не попадает: план выполнен не
    /// целиком, а невыполненные упражнения в журнале только шумят. Примечание — исключение, и оно
    /// осознанное: упражнение, к которому записали только примечание, выбросить из записи хуже,
    /// чем показать лишнее.
    ///
    /// Примечание нормализуется: пустое или из одних пробелов становится <c>null</c>, иначе надпись
    /// о несохранённом горела бы на пустом поле.
    /// </remarks>
    /// <returns><c>null</c>, если сохранять нечего.</returns>
    private TrainingSession? BuildSession(TrainingPlan plan)
    {
        var session = new TrainingSession
        {
            Id = _existing?.Id ?? 0,
            Date = Day,
            PlanId = plan.Id,
            PlanName = plan.Name,
        };

        foreach (var row in Exercises)
        {
            var sets = row.Sets.Where(set => set.HasData).ToList();

            if (sets.Count == 0 && !row.HasNote)
            {
                continue;
            }

            var entry = new ExerciseEntry
            {
                ExerciseId = row.Exercise.Id,
                ExerciseName = row.Name,
                Notes = NormalizeNote(row.NoteText),
            };

            foreach (var set in sets)
            {
                if (!set.TryParseWeight(out var weight) || !set.TryParseRepetitions(out var repetitions))
                {
                    // Разбор проверяется CanAccept, сюда с негодным текстом не дойти.
                    return null;
                }

                entry.AddSet(repetitions, weight);
            }

            entry.NormalizeOrder();
            session.AddExercise(entry);
        }

        session.NormalizeOrder();

        return session;
    }

    private async Task<bool> AddAsync(TrainingSession session)
    {
        var outcome = await Task.Run(() => _sessionRepository.AddAsync(session)).ConfigureAwait(true);

        switch (outcome)
        {
            case AddTrainingSessionOutcome.Added:
                return true;

            case AddTrainingSessionOutcome.DateTaken:
                Status = Loc.T("Day.DateTaken");
                return false;

            default:
                Status = Loc.T("Day.NoPlan");
                return false;
        }
    }

    private async Task<bool> UpdateAsync(TrainingSession session)
    {
        var outcome = await Task.Run(() => _sessionRepository.UpdateAsync(session)).ConfigureAwait(true);

        switch (outcome)
        {
            case UpdateTrainingSessionOutcome.Updated:
                return true;

            case UpdateTrainingSessionOutcome.DateTaken:
                Status = Loc.T("Day.DateTaken");
                return false;

            default:
                Status = Loc.T("Day.RecordDeleted");
                return false;
        }
    }
}
