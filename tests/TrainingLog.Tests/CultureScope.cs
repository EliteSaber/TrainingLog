using System.Globalization;

namespace TrainingLog.Tests;

/// <summary>
/// <see cref="CultureInfo.CurrentCulture"/> на время проверки (разбор чисел; сокращение дня недели
/// через `Loc.Culture` при неприменённом языке приложения). Прежняя культура возвращается
/// в <see cref="Dispose"/>.
/// </summary>
internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

    private CultureScope(string name) => CultureInfo.CurrentCulture = new CultureInfo(name);

    public static CultureScope Use(string name) => new(name);

    public void Dispose() => CultureInfo.CurrentCulture = _previous;
}
