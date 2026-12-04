using System.Windows;
using TrainingLog.Controls;

namespace TrainingLog.Tests;

/// <summary>
/// Отступ прокручиваемого содержимого с адаптивным низом. Проверяется чистая функция, без окна
/// на экране: привязка к ScrollableWidth внутри шаблона глазами не ловится.
/// </summary>
public sealed class ScrollablePaddingConverterTests
{
    /// <summary>Горизонтальная полоса нарисована (есть что прокручивать) — низ меньше, она сама отделяет.</summary>
    [Fact]
    public void Resolve_ПолосаВидна_НизМеньше()
    {
        Assert.Equal(new Thickness(0, 12, 2, 8), ScrollablePaddingConverter.Resolve(0.5));
    }

    /// <summary>Полосы нет (нечего прокручивать) — низ больше.</summary>
    [Fact]
    public void Resolve_ПолосыНет_НизБольше()
    {
        Assert.Equal(new Thickness(0, 12, 2, 10), ScrollablePaddingConverter.Resolve(0));
    }

    /// <summary>Отрицательной прокручиваемой ширины не бывает, но негодное значение — как «полосы нет».</summary>
    [Fact]
    public void Resolve_Отрицательное_НизБольше()
    {
        Assert.Equal(new Thickness(0, 12, 2, 10), ScrollablePaddingConverter.Resolve(-1));
    }

    /// <summary><c>NaN</c>/бесконечность — как «полосы нет», не падать.</summary>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Resolve_Негодное_НизБольше(double scrollableWidth)
    {
        Assert.Equal(new Thickness(0, 12, 2, 10), ScrollablePaddingConverter.Resolve(scrollableWidth));
    }

    /// <summary>Сверху/слева/справа не меняются — те же, что были в разметке.</summary>
    [Fact]
    public void Resolve_ОстальныеСтороны_КакВРазметке()
    {
        var padding = ScrollablePaddingConverter.Resolve(5);

        Assert.Equal(0, padding.Left);
        Assert.Equal(12, padding.Top);
        Assert.Equal(2, padding.Right);
    }

    /// <summary>Не-<c>double</c> от привязки (например <c>UnsetValue</c>) — как «полосы нет», не <c>UnsetValue</c>.</summary>
    [Fact]
    public void Convert_НегодноеЗначение_НизБольше()
    {
        var converter = new ScrollablePaddingConverter();

        var result = converter.Convert(DependencyProperty.UnsetValue, typeof(Thickness), null, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(new Thickness(0, 12, 2, 10), result);
    }
}
