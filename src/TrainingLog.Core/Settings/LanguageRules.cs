namespace TrainingLog.Core.Settings;

/// <summary>Пригодность настройки языка интерфейса.</summary>
/// <remarks>
/// Канон — два слова: <c>Russian</c>, <c>English</c>. Слова английские, а не подписи окна: файл
/// настроек правят руками, и значение должно совпадать с тем, что пишет программа. Подписи живут
/// в WPF-слое. Тот же договор, что у <see cref="ThemeRules"/>.
/// </remarks>
public static class LanguageRules
{
    /// <summary>Русский язык интерфейса.</summary>
    public const string Russian = "Russian";

    /// <summary>Английский язык интерфейса.</summary>
    public const string English = "English";

    /// <summary>Умолчание: русский.</summary>
    public const string Default = Russian;

    /// <summary>Все допустимые значения: их же показывает окно параметров.</summary>
    public static IReadOnlyList<string> Options { get; } = [Russian, English];

    /// <summary>Проверка одна и та же для выбора в окне параметров и для значения из файла.</summary>
    /// <remarks>Регистр не важен: файл правят руками. Сравнение со списком, а не разбор.</remarks>
    public static bool IsValid(string? language) => Find(language) is not null;

    /// <summary>Канонический вид: «english» → <c>English</c>, негодное/пустое → умолчание.</summary>
    /// <remarks>
    /// Негодное значение заменяется умолчанием, а не отвергается: значение из файла не должно ронять
    /// запуск приложения (тот же договор, что у темы и количества дней).
    /// </remarks>
    public static string Normalize(string? language) => Find(language) ?? Default;

    /// <summary>Имя культуры для форматирования строк, дат и чисел в приложении.</summary>
    public static string CultureName(string language) =>
        Normalize(language) == English ? "en-US" : "ru-RU";

    private static string? Find(string? language)
    {
        var trimmed = language?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        foreach (var option in Options)
        {
            if (string.Equals(option, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return option;
            }
        }

        return null;
    }
}
