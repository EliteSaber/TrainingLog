using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrainingLog.Core;
using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;
using TrainingLog.Services;

namespace TrainingLog.ViewModels;

/// <summary>
/// Правка одного упражнения: наименование и родитель прямого наследования.
/// </summary>
/// <remarks>
/// Одно окно на правку существующего упражнения и на добавление нового (<see cref="IsNew"/> —
/// упражнение ещё без идентификатора, например новое упражнение‑наследник с предустановленным
/// родителем). Родитель — один, из справочника; само упражнение и создающие цикл варианты
/// исключены; репозиторий перепроверяет. Сохранение допустимо и при изменении только родителя.
/// </remarks>
public sealed partial class EditExerciseViewModel : LocalizedViewModel
{
    private readonly Exercise _exercise;
    private readonly IExerciseRepository _repository;

    /// <summary>
    /// Все упражнения справочника, кроме редактируемого. Нужны для проверки дубликата
    /// без обращения к базе на каждое нажатие клавиши.
    /// </summary>
    private readonly ObservableCollection<Exercise> _others = [];

    /// <summary>Исходный родитель: изменение только его тоже требует «Принять».</summary>
    private int? _initialParentExerciseId;

    public EditExerciseViewModel(Exercise exercise, IExerciseRepository repository)
    {
        ArgumentNullException.ThrowIfNull(exercise);
        ArgumentNullException.ThrowIfNull(repository);

        _exercise = exercise;
        _repository = repository;
        Name = exercise.Name;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand))]
    private string _name = string.Empty;

    /// <summary>
    /// Выбранный родительский упражнение; <c>null</c> — наследования нет. Варианты — <see cref="ParentOptions"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand))]
    private Exercise? _selectedParent;

    /// <summary>
    /// Кандидаты в родители: все прочие упражнения справочника, кроме создающих цикл.
    /// Первый пункт — <c>null</c> («нет», наследования нет).
    /// </summary>
    public ObservableCollection<Exercise?> ParentOptions { get; } = [];

    /// <summary><c>true</c>, если окно открыто на добавление нового упражнения, а не на правку.</summary>
    public bool IsNew => _exercise.Id == 0;

    /// <summary>Подпись кнопки подтверждения: на добавлении и правке она разная, а окно одно.</summary>
    public string AcceptText => IsNew ? Loc.T("Common.Add") : Loc.T("Common.Accept");

    /// <summary>
    /// Признак, что изменения приняты и сохранены. Окно сообщает о записи и закрывается по нему.
    /// </summary>
    public bool Accepted { get; private set; }

    /// <summary>
    /// «Принять» активна, если название пригодно и не занятое другим упражнением, и при правке
    /// что-то изменилось — наименование или родитель. На добавлении достаточно пригодного имени.
    /// </summary>
    private bool CanAccept() =>
        NameRules.IsValid(Name, _others.Select(exercise => exercise.Name))
        && (IsNew || IsNameChanged() || IsParentChanged());

    /// <summary>Изменилось ли наименование. Добавленные пробелы изменением не считаются.</summary>
    private bool IsNameChanged() =>
        !string.Equals(Name?.Trim(), _exercise.Name?.Trim(), StringComparison.Ordinal);

    /// <summary>Изменился ли только родитель (наименование могло остаться прежним).</summary>
    private bool IsParentChanged() => SelectedParent?.Id != _initialParentExerciseId;

    [RelayCommand]
    private async Task InitializeAsync()
    {
        var all = await _repository.GetAllAsync().ConfigureAwait(true);

        _others.Clear();
        ParentOptions.Clear();
        ParentOptions.Add(null);

        var parentsById = new Dictionary<int, int?>();

        foreach (var exercise in all)
        {
            parentsById[exercise.Id] = exercise.ParentExerciseId;

            if (exercise.Id != _exercise.Id)
            {
                _others.Add(exercise);
            }
        }

        // Создающий цикл кандидат не предлагается: репозиторий откажет, и выбор был бы ловушкой.
        foreach (var exercise in _others.OrderBy(exercise => exercise.Name, StringComparer.Ordinal))
        {
            if (!InheritanceRules.WouldCreateCycle(_exercise.Id, exercise.Id, id => parentsById.GetValueOrDefault(id)))
            {
                ParentOptions.Add(exercise);
            }
        }

        _initialParentExerciseId = _exercise.ParentExerciseId;
        SelectedParent = ParentOptions.FirstOrDefault(exercise => exercise != null && exercise.Id == _exercise.ParentExerciseId);

        AcceptCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanAccept))]
    private async Task AcceptAsync()
    {
        var candidate = new Exercise
        {
            Id = _exercise.Id,
            Name = Name,
            ParentExerciseId = SelectedParent?.Id,
        };

        // SQLite под EF Core отвечает синхронно: без фона окно замирало бы вместе с кольцом
        // загрузки. Кандидат собран здесь, привязанных к интерфейсу объектов запись не трогает.
        if (IsNew)
        {
            var added = await Task.Run(() => _repository.AddAsync(candidate)).ConfigureAwait(true);

            if (added != AddExerciseOutcome.Added)
            {
                return;
            }

            _exercise.Id = candidate.Id;
        }
        else
        {
            var updated = await Task.Run(() => _repository.UpdateAsync(candidate)).ConfigureAwait(true);

            if (updated != UpdateExerciseOutcome.Updated)
            {
                return;
            }
        }

        _exercise.Name = candidate.Name;
        _exercise.ParentExerciseId = candidate.ParentExerciseId;
        Accepted = true;

        // Приватный сеттер не даёт сгенерировать уведомление автоматически, а окно ждёт его,
        // чтобы сообщить о записи и закрыться: по одному только значению Accepted оно не узнает,
        // что правка сохранена.
        OnPropertyChanged(nameof(Accepted));
    }
}
