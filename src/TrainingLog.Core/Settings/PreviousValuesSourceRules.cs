namespace TrainingLog.Core.Settings;

/// <summary>
/// Откуда окно дня подтягивает значения прошлого раза: канонические значения, разбор.
/// </summary>
/// <remarks>
/// Отдельным классом, а не свойствами у <see cref="AppSettings"/>, — по той же причине, что и
/// <see cref="NotesExpansionRules"/>: правило одно для файла и для окна параметров.
///
/// Канон — английские слова: файл настроек правят руками, и значение в нём должно совпадать с
/// тем, что пишет программа. Русские подписи живут в WPF-слое.
/// </remarks>
public static class PreviousValuesSourceRules
{
    /// <summary>Только из последней записи с тем же планом.</summary>
    public const string SamePlan = "SamePlan";

    /// <summary>
    /// Из последнего выполнения каждого упражнения независимо от плана: упражнение, повторяющееся
    /// в нескольких планах, подтягивается из последнего такого упражнения, а не из последней
    /// записи с тем же планом.
    /// </summary>
    public const string AnyPlan = "AnyPlan";

    /// <summary>Умолчание: только из такого же плана — прежнее поведение.</summary>
    public const string Default = SamePlan;

    /// <summary>Все допустимые значения: их же показывает окно параметров.</summary>
    public static IReadOnlyList<string> Options { get; } = [SamePlan, AnyPlan];

    /// <summary>Проверка одна и та же для выбора в окне параметров и для значения из файла.</summary>
    public static bool IsValid(string? value) => Find(value) is not null;

    /// <summary>
    /// Канонический вид значения: «anyplan» → <c>AnyPlan</c>, негодное значение → умолчание.
    /// </summary>
    /// <remarks>
    /// Негодное значение заменяется умолчанием, а не отвергается: значение из файла не должно
    /// ронять запуск приложения (тот же договор, что у темы и количества дней).
    /// </remarks>
    public static string Normalize(string? value) => Find(value) ?? Default;

    /// <summary>Каноническое значение по имени без учёта регистра либо null, если имени нет.</summary>
    private static string? Find(string? value)
    {
        var trimmed = value?.Trim();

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
