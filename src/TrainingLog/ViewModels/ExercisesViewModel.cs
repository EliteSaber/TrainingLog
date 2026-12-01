using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrainingLog.Core;
using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;
using TrainingLog.Services;

namespace TrainingLog.ViewModels;

/// <summary>
/// Справочник упражнений: добавление, правка, удаление, сортировка и фильтрация.
/// </summary>
public sealed partial class ExercisesViewModel : ObservableObject
{
    private readonly IExerciseRepository _repository;
    private readonly IWindowService _windowService;

    /// <summary>Весь справочник. Источник истины для проверки дубликатов.</summary>
    private readonly ObservableCollection<Exercise> _all = [];

    public ExercisesViewModel(IExerciseRepository repository, IWindowService windowService)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(windowService);

        _repository = repository;
        _windowService = windowService;
    }

    /// <summary>Упражнения, видимые в списке: отфильтрованные и отсортированные.</summary>
    public ObservableCollection<Exercise> Visible { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _newName = string.Empty;

    /// <summary>Пустая строка означает, что показан весь справочник.</summary>
    [ObservableProperty]
    private string _filterText = string.Empty;

    /// <summary><c>false</c> — по возрастанию.</summary>
    [ObservableProperty]
    private bool _isDescending;

    /// <summary>Признак, что справочник загружен.</summary>
    public bool IsEmpty => _all.Count == 0;

    /// <summary>Сколько упражнений в справочнике: нужно для текста сообщения о выгрузке.</summary>
    public int Count => _all.Count;

    /// <summary>
    /// Упражнение, которое сейчас правится: его кнопка «Удалить» в списке неактивна.
    /// </summary>
    /// <remarks>
    /// Значение приходит от сервиса окон: окно правки единственное, и при повторном открытии
    /// правится тот объект, который уже открыт, а не последний нажатый в списке.
    /// </remarks>
    [ObservableProperty]
    private Exercise? _editedExercise;

    /// <summary>Идёт запись файла: кнопка выгрузки показывает кольцо и недоступна.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExport))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private bool _isExporting;

    /// <summary>Выгружать нечего, пока справочник пуст; во время записи кнопка тоже погашена.</summary>
    public bool CanExport => _all.Count > 0 && !IsExporting;

    /// <summary>Записался ли файл последней выгрузки.</summary>
    /// <remarks>
    /// Уведомления не поднимается: окно читает значение сразу после выполнения команды и
    /// показывает результат сообщением, подписки тут не нужно.
    /// </remarks>
    public bool ExportSucceeded { get; private set; }

    partial void OnFilterTextChanged(string value) => RebuildVisible();

    partial void OnIsDescendingChanged(bool value)
    {
        RefreshEmptyState();
        RebuildVisible();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var exercises = await _repository.GetAllAsync().ConfigureAwait(true);

        _all.Clear();
        foreach (var exercise in exercises)
        {
            _all.Add(exercise);
        }

        RefreshEmptyState();
        RebuildVisible();
    }

    /// <summary>
    /// Кнопка «Добавить» активна, только если поле не пустое и такого упражнения ещё нет.
    /// </summary>
    /// <remarks>
    /// Дубликат ищется по всему справочнику, а не по видимым строкам: при активном фильтре
    /// иначе можно было бы добавить «жим лёжа», когда он в базе уже есть, просто отфильтрован.
    /// </remarks>
    private bool CanAdd() => NameRules.IsValid(NewName, _all.Select(exercise => exercise.Name));

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        var exercise = new Exercise { Name = NewName };

        // SQLite под EF Core отвечает синхронно: без фона окно замирало бы вместе с кольцом
        // загрузки. Фабрика контекста потокобезопасна, репозиторий без состояния.
        var outcome = await Task.Run(() => _repository.AddAsync(exercise)).ConfigureAwait(true);

        if (outcome != AddExerciseOutcome.Added)
        {
            return;
        }

        _all.Add(exercise);
        NewName = string.Empty;
        RefreshEmptyState();
        RebuildVisible();
    }

    [RelayCommand]
    private void ToggleSort() => IsDescending = !IsDescending;

    /// <summary>
    /// Открывает окно импорта. Оно отдельное и немодальное: справочник остаётся рабочим.
    /// </summary>
    /// <remarks>
    /// Перечитывание обязательно: окно импорта пишет в базу мимо этой модели, и её собственные
    /// объекты после замены справочника устарели — без перечитывания список остался бы прежним,
    /// и импорт выглядел бы несработавшим.
    /// </remarks>
    [RelayCommand]
    private void Import() => _windowService.OpenImportExercises(LoadAsync);

    /// <summary>
    /// Открывает окно правки. Оно отдельное и немодальное: справочник остаётся рабочим.
    /// </summary>
    /// <remarks>
    /// Объект <paramref name="exercise"/> общий с моделью представления окна справочника:
    /// репозиторий записывает новое название прямо в него, поэтому после успешной правки
    /// достаточно перестроить видимый список. Перестроение вызывает окно: правка может и не
    /// состояться, и перечитывать список без нужды незачем.
    /// </remarks>
    [RelayCommand]
    private void Edit(Exercise? exercise)
    {
        if (exercise is null)
        {
            return;
        }

        _windowService.OpenEditExercise(exercise, Reload, OnEditClosed);

        // Сервис знает, какое упражнение правится на самом деле: повторное открытие могло
        // вывести уже открытое окно с другим упражнением.
        EditedExercise = _windowService.EditedExercise;
    }

    /// <summary>Окно правки закрылось: блокировку удаления снимаем и без записи.</summary>
    private void OnEditClosed() => EditedExercise = null;

    /// <summary>
    /// Открывает окно добавления нового упражнения‑наследника: родитель — строка, по которой
    /// нажата кнопка. Имя новое, сохранение запишет упражнение с <c>ParentExerciseId</c>;
    /// список перечитывается после записи.
    /// </summary>
    /// <remarks>
    /// Обратный вызов — <see cref="LoadAsync"/>, а не <see cref="Reload"/>: новое упражнение
    /// не лежит в <c>_all</c> (в окно ушёл временный объект, записан в базу другой объект),
    /// и пересборка видимого списка из <c>_all</c> его не покажет. Нужно перечитать справочник.
    /// </remarks>
    [RelayCommand]
    private void AddInherited(Exercise? parent)
    {
        if (parent is null)
        {
            return;
        }

        // Полное перечитывание, а не пересборка видимого из _all: добавленный наследник новый.
        _windowService.OpenEditExercise(new Exercise { ParentExerciseId = parent.Id }, LoadAsync, OnEditClosed);

        // Как в Edit: источник истины — сервис окон; повторное открытие могло вывести открытое окно.
        EditedExercise = _windowService.EditedExercise;
    }

    /// <summary>Список перестраивается после правки упражнения.</summary>
    /// <remarks>
    /// Имя упражнения изменилось — и сортировка могла поменяться, поэтому видимый список
    /// пересобирается заново. Задача обратного вызова уже исполнена, и возвращать нечего.
    /// </remarks>
    private Task Reload()
    {
        RebuildVisible();

        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task DeleteAsync(Exercise? exercise)
    {
        if (exercise is null)
        {
            return;
        }

        if (!await Task.Run(() => _repository.DeleteAsync(exercise.Id)).ConfigureAwait(true))
        {
            return;
        }

        _all.Remove(exercise);
        RefreshEmptyState();
        RebuildVisible();
    }

    /// <summary>
    /// Выгружает весь справочник в файл, по одному упражнению на строку.
    /// </summary>
    /// <remarks>
    /// Список полный и по алфавиту, независимо от строки поиска и направления сортировки: файл
    /// должен отражать справочник, а не то, что сейчас показано на экране, иначе одна и та же
    /// выгрузка давала бы разные файлы. Порядок тот же, что у сортировки в списке, поэтому два
    /// выгруженных файла совпадают между собой.
    ///
    /// Путь приходит от окна — диалог сохранения открывается там, и привязать команду к кнопке
    /// нельзя: у кнопки с обработчиком `Click` команда выполнилась бы с пустым параметром.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync(string? path)
    {
        // Проверка повторяется в теле команды, а не только в предикате: предикат отвечает за
        // кнопку, а Execute его не спрашивает (ловушка 46).
        if (string.IsNullOrWhiteSpace(path) || _all.Count == 0)
        {
            ExportSucceeded = false;

            return;
        }

        // Список собирается на UI-потоке: перебирать ObservableCollection в фоне нельзя, его
        // в это время может менять другое действие окна.
        var names = NamesForExport().ToList();

        IsExporting = true;

        try
        {
            // Запись файла уходит в фон: на сетевой папке она может ждать диск, и окно с кольцом
            // не должно замирать вместе с ней.
            ExportSucceeded = await Task.Run(() => ExerciseFileWriter.Write(path, names)).ConfigureAwait(true);
        }
        finally
        {
            IsExporting = false;
        }
    }

    private IEnumerable<string> NamesForExport() =>
        _all.Select(exercise => exercise.Name).Order(StringComparer.Ordinal);

    /// <summary>
    /// Признаки пустоты справочника вычисляются, поэтому уведомляются оба: и надпись «Справочник
    /// пуст», и доступность кнопки выгрузки. Команде нужен отдельный вызов — она переспрашивает
    /// предикат сама и по уведомлению свойства не смотрит.
    /// </summary>
    private void RefreshEmptyState()
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CanExport));
        ExportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Пересобирает видимый список, не поднимая <c>Reset</c>: общие строки остаются на месте.
    /// </summary>
    /// <remarks>
    /// <c>Clear</c> + <c>Add</c> заставлял WPF пересоздать контейнеры всех строк на каждый символ
    /// фильтра. Здесь удаляются только ушедшие строки, новые вставляются на свои места, а
    /// перестановки идут через <c>Move</c> — контейнеры сохранившихся упражнений переиспользуются.
    /// Порядок действий и поиск места элемента — общие с планами, см. <see cref="VisibleSync"/>.
    /// </remarks>
    private void RebuildVisible()
    {
        var filter = FilterText?.Trim();

        var query = _all.AsEnumerable();

        if (!string.IsNullOrEmpty(filter))
        {
            query = query.Where(exercise => exercise.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
        }

        // Ordinal, а не InvariantCulture: сравнение кодов Unicode совпадает с тем, что делает
        // база при ORDER BY, и даёт русский алфавит, поскольку блок кириллицы отсортирован.
        query = IsDescending
            ? query.OrderByDescending(exercise => exercise.Name, StringComparer.Ordinal)
            : query.OrderBy(exercise => exercise.Name, StringComparer.Ordinal);

        var target = query.ToList();

        VisibleSync.Sync(Visible, target);
    }
}
