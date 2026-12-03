using CommunityToolkit.Mvvm.ComponentModel;
using TrainingLog.Services;

namespace TrainingLog.ViewModels;

/// <summary>Модель представления с локализуемыми строками.</summary>
/// <remarks>
/// При смене языка поднимает `PropertyChanged` с пустым именем («перечитать всё»), чтобы
/// вычисляемые строки (<c>Loc.T</c>) перечитались. Слабая подписка (<see cref="System.Windows.WeakEventManager"/>):
/// синглтон `AppLocale` не удерживает временные модели. Пересборка коллекций — <see cref="OnLocalized"/>.
/// </remarks>
public abstract class LocalizedViewModel : ObservableObject
{
    protected LocalizedViewModel()
    {
        System.Windows.WeakEventManager<AppLocale, EventArgs>.AddHandler(
            AppLocale.Instance, nameof(AppLocale.Changed), OnLocaleChanged);
    }

    private void OnLocaleChanged(object? sender, EventArgs e)
    {
        void Raise()
        {
            OnPropertyChanged(string.Empty);
            OnLocalized();
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Raise();
        }
        else
        {
            dispatcher.Invoke(Raise);
        }
    }

    /// <summary>Пересобрать локализованные коллекции/заголовки при смене языка.</summary>
    protected virtual void OnLocalized()
    {
    }
}
