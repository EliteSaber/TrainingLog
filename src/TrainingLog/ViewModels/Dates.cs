using System.Globalization;
using TrainingLog.Core.Settings;
using TrainingLog.Services;

namespace TrainingLog.ViewModels;

/// <summary>Дата в виде, в котором она показывается в приложении: «08 октября 2026» / «08 October 2026».</summary>
/// <remarks>
/// Собирается вручную, а не через <c>ToString</c> с шаблоном: по culture получается «8 октября
/// 2026 г.» — день без ведущего нуля, год сокращённым и с точкой, — и это ровно тот вид, который
/// здесь не нужен. Свой формат означает независимость от локали <b>машины</b>: <c>GetMonthName</c>
/// на немецкой машине вернул бы «Oktober». Язык берётся у приложения (<see cref="Loc.Language"/>),
/// а не у культуры ОС; две таблицы месяцев. Одно место на все применения. Класс назван <c>Dates</c>,
/// а не <c>DateText</c>. Числовой <c>dd.MM.yyyy</c> (<c>ShortDate</c>) отдельно и не локализуется.
/// </remarks>
public static class Dates
{
    /// <summary>Месяцы в родительном падеже и с маленькой буквы: «8 октября». Индекс <c>Month-1</c>.</summary>
    private static readonly string[] RussianMonthNames =
    [
        "января", "февраля", "марта", "апреля", "мая", "июня",
        "июля", "августа", "сентября", "октября", "ноября", "декабря",
    ];

    /// <summary>Месяцы по-английски. Индекс <c>Month-1</c>.</summary>
    private static readonly string[] EnglishMonthNames =
    [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December",
    ];

    /// <summary>Дата в виде приложения: «08 октября 2026» / «08 October 2026».</summary>
    /// <param name="date">Дата.</param>
    public static string Format(DateOnly date) => Format(date, Loc.Language);

    /// <summary>Дата в виде приложения для явного языка.</summary>
    public static string Format(DateOnly date, string language)
    {
        var months = LanguageRules.Normalize(language) == LanguageRules.English
            ? EnglishMonthNames
            : RussianMonthNames;

        return $"{date.Day:00} {months[date.Month - 1]} {date.Year}";
    }

    /// <summary>Сокращённое название дня недели: «чт» / «Thu».</summary>
    /// <remarks>
    /// Через <see cref="DateTimeFormatInfo.GetAbbreviatedDayName(DayOfWeek)"/>, а не
    /// <c>DayOfWeek.ToString("ddd", …)</c>. Культура — <see cref="Loc.Culture"/>: язык приложения
    /// (`AppLocale.Apply`), иначе машинная <see cref="CultureInfo.CurrentCulture"/>. `(пн)`/`[пн]`,
    /// `(Mon)`/`[Mon]`; числовой `dd.MM.yyyy`, числа и поле даты `DatePicker` — машинная культура.
    /// </remarks>
    /// <param name="date">Дата.</param>
    public static string Weekday(DateOnly date) =>
        Loc.Culture.DateTimeFormat.GetAbbreviatedDayName(date.DayOfWeek);
}
