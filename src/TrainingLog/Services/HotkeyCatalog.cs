namespace TrainingLog.Services;

/// <summary>Тип цели строки каталога.</summary>
public enum HotkeyKind
{
    /// <summary>Кнопка самого окна.</summary>
    Window,

    /// <summary>Кнопка в строке списка: цель — выделенная строка.</summary>
    Row,

    /// <summary>Кнопка-номер упражнения в окне дня.</summary>
    Slot,
}

/// <summary>Одно назначаемое действие: id, ключ имени, умолчание.</summary>
/// <remarks>
/// Имя хранится **ключом** локализации (`Hotkey.&lt;Id&gt;`), не текстом: при смене языка подпись
/// перечитывается. id и `DefaultGesture` каноничны и не локализуются. Умолчание есть не у всех:
/// «Сохранить» окна дня с Ctrl+S, стрелки выделения журнала с Up/Down, стрелки и пробел окна плана.
/// </remarks>
public sealed record HotkeyAction(string Id, string? DefaultGesture, HotkeyKind Kind)
{
    /// <summary>Ключ локализации имени действия.</summary>
    public string NameKey => "Hotkey." + Id;

    /// <summary>Имя действия на текущем языке.</summary>
    public string Name => Loc.T(NameKey);

    /// <summary>Пометка строковых и слотовых назначений: видна рядом с именем действия.</summary>
    public string Marker => Kind switch
    {
        HotkeyKind.Row => Loc.T("Hotkey.Marker.Row"),
        HotkeyKind.Slot => Loc.T("Hotkey.Marker.Slot"),
        _ => string.Empty,
    };
}

/// <summary>Группа каталога: назначения одного окна в порядке вкладки.</summary>
/// <param name="WindowNameKey">Ключ полного имени окна — заголовок его раздела в перечне.</param>
/// <param name="ShortNameKey">Ключ короткого имени окна — подпись кнопки-перехода.</param>
/// <param name="Actions">Назначения окна в порядке вкладки.</param>
public sealed record HotkeyGroup(string WindowNameKey, string ShortNameKey, IReadOnlyList<HotkeyAction> Actions)
{
    /// <summary>Полное имя окна на текущем языке.</summary>
    public string WindowName => Loc.T(WindowNameKey);

    /// <summary>Короткое имя окна на текущем языке.</summary>
    public string ShortName => Loc.T(ShortNameKey);
}

/// <summary>Каталог назначений: все кнопки всех окон, порядок групп = порядок вкладки.</summary>
/// <remarks>
/// Контракты, проверяемые тестом: id уникальны глобально, в группе имена не повторяются,
/// умолчания — «Сохранить» окна дня, стрелки выделения журнала и клавиши окна плана.
/// Слоты окна дня перечислены явно, диапазон 1–12.
/// </remarks>
public static class HotkeyCatalog
{
    public const int SlotCount = 12;

    /// <summary>Префикс id слотов: «Day.Slot1» … «Day.Slot<see cref="SlotCount"/>».</summary>
    public const string SlotIdPrefix = "Day.Slot";

    public static IReadOnlyList<HotkeyGroup> Groups { get; } =
    [
        new HotkeyGroup("Hotkey.Window.Main", "Hotkey.Short.Main",
        [
            new HotkeyAction("Main.SettingsMenu", null, HotkeyKind.Window),
            new HotkeyAction("Main.OpenExercises", null, HotkeyKind.Window),
            new HotkeyAction("Main.OpenPlans", null, HotkeyKind.Window),
            new HotkeyAction("Main.OpenSettings", null, HotkeyKind.Window),
            new HotkeyAction("Main.Apply", null, HotkeyKind.Window),
            new HotkeyAction("Main.FiltersToggle", null, HotkeyKind.Window),
            new HotkeyAction("Main.AddDay", null, HotkeyKind.Window),
            new HotkeyAction("Main.SelectedUp", "Up", HotkeyKind.Window),
            new HotkeyAction("Main.SelectedDown", "Down", HotkeyKind.Window),
            new HotkeyAction("Main.EditDay", null, HotkeyKind.Row),
            new HotkeyAction("Main.ShowNote", null, HotkeyKind.Row),
        ]),

        new HotkeyGroup("Hotkey.Window.Day", "Hotkey.Short.Day",
        [
            new HotkeyAction("Day.Previous", null, HotkeyKind.Window),
            new HotkeyAction("Day.Next", null, HotkeyKind.Window),
            new HotkeyAction("Day.RemoveSet", null, HotkeyKind.Window),
            new HotkeyAction("Day.AddSet", null, HotkeyKind.Window),
            new HotkeyAction("Day.Save", "Ctrl+S", HotkeyKind.Window),
            new HotkeyAction("Day.SaveAndClose", null, HotkeyKind.Window),
            new HotkeyAction("Day.Cancel", null, HotkeyKind.Window),
            ..Enumerable.Range(1, SlotCount).Select(number => new HotkeyAction(
                $"{SlotIdPrefix}{number}",
                null,
                HotkeyKind.Slot)),
        ]),

        new HotkeyGroup("Hotkey.Window.Exercises", "Hotkey.Short.Exercises",
        [
            new HotkeyAction("Exercises.Import", null, HotkeyKind.Window),
            new HotkeyAction("Exercises.Export", null, HotkeyKind.Window),
            new HotkeyAction("Exercises.Add", null, HotkeyKind.Window),
            new HotkeyAction("Exercises.ToggleSort", null, HotkeyKind.Window),
            new HotkeyAction("Exercises.Edit", null, HotkeyKind.Row),
            new HotkeyAction("Exercises.Delete", null, HotkeyKind.Row),
        ]),

        new HotkeyGroup("Hotkey.Window.EditExercise", "Hotkey.Short.EditExercise",
        [
            new HotkeyAction("EditExercise.Accept", null, HotkeyKind.Window),
            new HotkeyAction("EditExercise.Cancel", null, HotkeyKind.Window),
        ]),

        new HotkeyGroup("Hotkey.Window.Import", "Hotkey.Short.Import",
        [
            new HotkeyAction("Import.PickFile", null, HotkeyKind.Window),
            new HotkeyAction("Import.Save", null, HotkeyKind.Window),
            new HotkeyAction("Import.Cancel", null, HotkeyKind.Window),
        ]),

        new HotkeyGroup("Hotkey.Window.Plans", "Hotkey.Short.Plans",
        [
            new HotkeyAction("Plans.Add", null, HotkeyKind.Window),
            new HotkeyAction("Plans.ToggleSort", null, HotkeyKind.Window),
            new HotkeyAction("Plans.Edit", null, HotkeyKind.Row),
            new HotkeyAction("Plans.Delete", null, HotkeyKind.Row),
        ]),

        new HotkeyGroup("Hotkey.Window.EditPlan", "Hotkey.Short.EditPlan",
        [
            new HotkeyAction("EditPlan.ResetBase", null, HotkeyKind.Window),
            new HotkeyAction("EditPlan.Accept", null, HotkeyKind.Window),
            new HotkeyAction("EditPlan.Cancel", null, HotkeyKind.Window),
            new HotkeyAction("EditPlan.MoveUp", null, HotkeyKind.Row),
            new HotkeyAction("EditPlan.MoveDown", null, HotkeyKind.Row),
            new HotkeyAction("EditPlan.Remove", null, HotkeyKind.Row),
            // Одна пара стрелок на оба блока: две пары в одном окне конфликтовали бы между собой
            // («Up» занят дважды), а вкладка считает конфликт по окну.
            new HotkeyAction("EditPlan.SelectedUp", "Up", HotkeyKind.Window),
            new HotkeyAction("EditPlan.SelectedDown", "Down", HotkeyKind.Window),
            new HotkeyAction("EditPlan.ToggleCheck", "Space", HotkeyKind.Row),
            new HotkeyAction("EditPlan.BlockLeft", "Left", HotkeyKind.Window),
            new HotkeyAction("EditPlan.BlockRight", "Right", HotkeyKind.Window),
        ]),

        new HotkeyGroup("Hotkey.Window.Settings", "Hotkey.Short.Settings",
        [
            new HotkeyAction("Settings.PickDirectory", null, HotkeyKind.Window),
            new HotkeyAction("Settings.PickFile", null, HotkeyKind.Window),
            new HotkeyAction("Settings.Save", null, HotkeyKind.Window),
            new HotkeyAction("Settings.Cancel", null, HotkeyKind.Window),
        ]),
    ];

    private static Dictionary<string, HotkeyAction> IndexOf { get; } =
        Groups.SelectMany(group => group.Actions).ToDictionary(action => action.Id, action => action);

    /// <summary>Назначение по id; неизвестный id — <c>null</c>.</summary>
    public static HotkeyAction? ActionOf(string id) =>
        IndexOf.TryGetValue(id, out var action) ? action : null;
}
