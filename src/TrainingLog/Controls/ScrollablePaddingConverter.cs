using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TrainingLog.Controls;

/// <summary>
/// Полный отступ прокручиваемого содержимого с адаптивным низом: сверху 12, слева 0, справа 2,
/// снизу меньше, когда горизонтальная полоса прокрутки нарисована.
/// </summary>
/// <remarks>
/// Повторяемое поведение: значение приходит свойством <see cref="ScrollViewer.ScrollableWidth"/>
/// скролла, а не флагом видимости полосы.
///
/// Полосой считается реально нарисованная горизонтальная полоса: <c>ScrollableWidth &gt; 0</c>
/// (при <see cref="ScrollBarVisibility.Auto"/> это то же, что <c>ScrollBar.IsEnabled</c> у
/// полосы). Нельзя смотреть на <see cref="ScrollViewer.ComputedHorizontalScrollBarVisibility"/>:
/// оно может быть <c>Visible</c>, когда прокручивать нечего и полоса пуста. Вертикальная полоса
/// к низу не относится.
///
/// Когда полоса нарисована (12 px снизу), она сама отделяет последний элемент от края, поэтому
/// добавленный низ меньше. <see cref="Padding"/> — это <see cref="Thickness"/>, и отдельный
/// <c>Padding.Bottom</c> привязать нельзя, поэтому отдаётся весь отступ целиком.
/// </remarks>
public sealed class ScrollablePaddingConverter : IValueConverter
{
    /// <summary>Отступ сверху.</summary>
    public const double Top = 12;

    /// <summary>Отступ слева.</summary>
    public const double Left = 0;

    /// <summary>Отступ справа.</summary>
    public const double Right = 2;

    /// <summary>Отступ снизу, когда горизонтальная полоса нарисована.</summary>
    public const double BottomWithScroll = 8;

    /// <summary>Отступ снизу, когда полосы нет.</summary>
    public const double BottomWithoutScroll = 10;

    /// <summary>Полный отступ при заданной прокручиваемой ширине.</summary>
    /// <remarks>Негодное или неположительное значение — как «полосы нет».</remarks>
    public static Thickness Resolve(double scrollableWidth) =>
        new(Left, Top, Right, scrollableWidth > 0 && double.IsFinite(scrollableWidth)
            ? BottomWithScroll
            : BottomWithoutScroll);

    /// <summary>Превращает прокручиваемую ширину в отступ содержимого.</summary>
    /// <remarks>Негодное значение трактуется как «полосы нет», а не отвергается в UnsetValue.</remarks>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Resolve(value is double scrollableWidth ? scrollableWidth : 0);

    /// <summary>Обратного превращения нет: отступ производен от раскладки скролла.</summary>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException($"{nameof(ScrollablePaddingConverter)}: отступ производен от раскладки скролла.");
}
