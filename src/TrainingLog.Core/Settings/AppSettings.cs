using TrainingLog.Core.Data;

namespace TrainingLog.Core.Settings;

/// <summary>Настройки приложения: то, что записано в файле рядом с программой.</summary>
/// <remarks>
/// Пригодность значения проверяет <see cref="DaysCountRules"/>, а не сам класс: правило одно на
/// оба окна, и своя проверка здесь завела бы его в двух местах.
///
/// Умолчания полей базы повторяют те же значения, что у <see cref="SqliteDatabasePath"/>:
/// «не записано в файле» обязано означать «база там же, где всегда», а не вторую базу.
/// </remarks>
public sealed class AppSettings
{
    /// <summary>Сколько дней показывать, пока пользователь ничего не выбрал.</summary>
    /// <remarks>
    /// Это же значение попадает в только что созданный файл — держать второе умолчание для
    /// случая «файла нет» незачем.
    /// </remarks>
    public const int DefaultDaysCount = 3;

    /// <summary>Сколько дней показывать в журнале. Из файла может быть любым целым.</summary>
    public int DaysCount { get; set; } = DefaultDaysCount;

    /// <summary>Блок фильтров при запуске свёрнут: видны только шеврон и строка-сводка.</summary>
    /// <remarks>
    /// Умолчание — свёрнутый вид: фильтры занимают две строки шапки, а нужны не в каждом
    /// запуске. Настройка действует только при старте: главное окно читает файл один раз, при
    /// создании, и сохранение параметров на месте ничего не переключает.
    /// </remarks>
    public const bool DefaultCollapseFiltersOnStartup = true;

    /// <summary>Сворачивать блок фильтров при запуске.</summary>
    public bool CollapseFiltersOnStartup { get; set; } = DefaultCollapseFiltersOnStartup;

    /// <summary>Где лежит база. Пустым не остаётся: умолчание подставляет хранилище файла.</summary>
    public string DatabaseDirectory { get; set; } = SqliteDatabasePath.DefaultDirectory;

    /// <summary>Как называется файл базы. Пустым не остаётся — тот же договор.</summary>
    public string DatabaseName { get; set; } = SqliteDatabasePath.FileName;

    /// <summary>Гарнитура приложения или пустая строка: «по цепочке» умолчаний.</summary>
    /// <remarks>
    /// Имя каноническое (не локализованное): записанное локальное не нашлось бы на машине с
    /// другой локалью. Наличие в системе проверяет WPF-слой, правило — только нормализацию.
    /// </remarks>
    public const string DefaultFontFamily = "";

    /// <summary>Гарнитура приложения. Пустое значение означает «по цепочке» умолчаний.</summary>
    public string FontFamily { get; set; } = DefaultFontFamily;

    /// <summary>Масштаб кегля при отсутствии настройки: правило одно с проверкой ввода.</summary>
    /// <remarks>
    /// Своё имя держится ради симметрии с другими умолчаниями класса: и хранилище, и окно
    /// ним пользуются, а не константой правила.
    /// </remarks>
    public const int DefaultFontSizePercent = FontRules.DefaultScalePercent;

    /// <summary>Масштаб кегля в процентах. Пригодность проверяет <see cref="FontRules"/>.</summary>
    public int FontSizePercent { get; set; } = DefaultFontSizePercent;

    /// <summary>Тема оформления, пока пользователь ничего не выбрал.</summary>
    /// <remarks>
    /// Своё имя держится ради симметрии с другими умолчаниями класса: и хранилище, и окно
    /// параметров пользуются им, а не константой правила.
    /// </remarks>
    public const string DefaultTheme = ThemeRules.Default;

    /// <summary>
    /// Тема оформления: светлая, тёмная или системная.
    /// </summary>
    /// <remarks>
    /// Строкой, а не перечислением: файл настроек правят руками, и значение должно читаться
    /// глазами. Канон задаёт <see cref="ThemeRules"/>, пригодность проверяет он же.
    /// </remarks>
    public string Theme { get; set; } = DefaultTheme;

    /// <summary>Поведение примечания, пока пользователь ничего не выбрал: поле свёрнуто.</summary>
    public const string DefaultNotesExpansion = NotesExpansionRules.Default;

    /// <summary>
    /// Как показывать поле примечания в окне дня при смене упражнения: свёрнуто, по заполненности,
    /// по подсказке прошлого дня, по обоим признакам или всегда раскрыто.
    /// </summary>
    /// <remarks>
    /// Строкой, а не перечислением: файл настроек правят руками, и значение должно читаться
    /// глазами. Канон задаёт <see cref="NotesExpansionRules"/>, пригодность проверяет он же.
    /// </remarks>
    public string NotesExpansion { get; set; } = DefaultNotesExpansion;

    /// <summary>Откуда брать значения прошлого раза, пока пользователь ничего не выбрал.</summary>
    public const string DefaultPreviousValuesSource = PreviousValuesSourceRules.Default;

    /// <summary>
    /// Как подтягивать значения в окне дня: только из последней записи с тем же планом или из
    /// последнего выполнения каждого упражнения независимо от плана.
    /// </summary>
    /// <remarks>
    /// Строкой, а не перечислением: файл настроек правят руками, и значение должно читаться
    /// глазами. Канон задаёт <see cref="PreviousValuesSourceRules"/>, пригодность проверяет он же.
    /// </remarks>
    public string PreviousValuesSource { get; set; } = DefaultPreviousValuesSource;

    /// <summary>Язык интерфейса, пока пользователь ничего не выбрал.</summary>
    /// <remarks>Своё имя держится ради симметрии с другими умолчаниями класса.</remarks>
    public const string DefaultLanguage = LanguageRules.Default;

    /// <summary>
    /// Язык интерфейса: русский или английский.
    /// </summary>
    /// <remarks>
    /// Строкой, а не перечислением: файл настроек правят руками, и значение должно читаться глазами.
    /// Канон задаёт <see cref="LanguageRules"/>, пригодность проверяет он же. Не влияет на
    /// содержимое базы, ввод пользователя, разбор чисел и машинную культуру — только на текст
    /// интерфейса и форматирование дат/строк приложения.
    /// </remarks>
    public string Language { get; set; } = DefaultLanguage;

    /// <summary>Полный адрес файла базы: сохранённые директория и наименование вместе.</summary>
    public string DatabasePath => Path.Combine(DatabaseDirectory, DatabaseName);

    /// <summary>Горячие клавиши: id действия к canonical-строке комбинации.</summary>
    /// <remarks>
    /// Пригодность строки проверяет <see cref="HotkeyRules"/>, выбор между назначенным и
    /// умолчанием — WPF-слой. Словарь годится, а не массив записей: секцию «Hotkeys»
    /// System.Text.Json читает без конвертеров, и порядок строк в файле значения не имеет.
    /// </remarks>
    public Dictionary<string, string> Hotkeys { get; set; } = new();

    /// <summary>Размеры окон по умолчанию: id окна к его размеру.</summary>
    /// <remarks>
    /// Секция пустая, пока размеры не заданы: отсутствие записи означает «размер окна такой,
    /// какой он сейчас», а не «размер неизвестен». Каталог окон и правила пригодности живут
    /// в слое WPF (у окон разные минимумы) и в <see cref="WindowSizeRules"/>; сам формат
    /// файла — здесь.
    /// </remarks>
    public Dictionary<string, WindowSize> WindowSizes { get; set; } = new();
}
