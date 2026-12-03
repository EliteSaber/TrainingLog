using System.Windows.Data;
using System.Windows.Markup;
using TrainingLog.Services;

namespace TrainingLog.Markup;

/// <summary>Привязка к локализованной строке: <c>{loc:Loc Key}</c>.</summary>
/// <remarks>
/// Возвращает `Binding` к <see cref="AppLocale.Instance"/> по индексатору `[Key]`; при смене языка
/// `AppLocale` поднимает `PropertyChanged("Item[]")`, и привязки перечитываются. `FallbackValue` =
/// сам ключ, чтобы отсутствие строки не оставляло пусто. Работает в окнах без `Application`
/// (ловушка 6) и в отдельных деревьях (Popup/ContextMenu).
/// </remarks>
public sealed class LocExtension : MarkupExtension
{
    public LocExtension()
    {
    }

    public LocExtension(string key) => Key = key;

    /// <summary>Ключ строки в словаре.</summary>
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding($"[{Key}]")
        {
            Source = AppLocale.Instance,
            Mode = BindingMode.OneWay,
            FallbackValue = Key,
            TargetNullValue = string.Empty,
        };

        return binding.ProvideValue(serviceProvider);
    }
}
