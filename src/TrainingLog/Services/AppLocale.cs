using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using TrainingLog.Core.Settings;

namespace TrainingLog.Services;

/// <summary>Локализация интерфейса: язык, строки, культура дат.</summary>
/// <remarks>
/// Аналог <c>AppTheme</c>/<c>AppFonts</c>, но **без зависимости от <see cref="System.Windows.Application"/>**:
/// строки лежат в памяти (встроенные <c>Resources/Strings.ru.json</c> / <c>Strings.en.json</c>), поэтому
/// <see cref="T"/> работает в моделях представления и в тестах без приложения (ловушка 6). XAML читает
/// через <c>LocExtension</c>, а не <c>DynamicResource</c>. Пользовательский ввод и содержимое базы **не**
/// проходят через локализацию. Машинная культура (<see cref="CultureInfo.CurrentCulture"/>) не меняется:
/// разбор чисел и поле даты остаются как были; меняется только <see cref="CultureInfo.CurrentUICulture"/>.
/// </remarks>
public sealed class AppLocale : INotifyPropertyChanged
{
    private const string IndexerName = "Item[]";

    private readonly IReadOnlyDictionary<string, string> _russian;
    private readonly IReadOnlyDictionary<string, string> _english;

    private IReadOnlyDictionary<string, string> _current;
    private CultureInfo _culture = CultureInfo.GetCultureInfo("ru-RU");
    private bool _applied;

    private AppLocale()
    {
        _russian = Load("TrainingLog.Resources.Strings-ru.json");
        _english = Load("TrainingLog.Resources.Strings-en.json");
        _current = _russian;
    }

    /// <summary>Единственный экземпляр: источник для привязок и статических запросов.</summary>
    public static AppLocale Instance { get; } = new();

    /// <summary>Канонический язык: <c>Russian</c>/<c>English</c>. По умолчанию русский.</summary>
    public string Language { get; private set; } = LanguageRules.Default;

    /// <summary>
    /// Культура для **дат приложения** (<c>Dates</c>): язык приложения, если задан, иначе машинная
    /// <see cref="CultureInfo.CurrentCulture"/>. Числа и разбор ввода читают <see cref="CultureInfo.CurrentCulture"/>,
    /// а не это свойство.
    /// </summary>
    public CultureInfo Culture => _applied ? _culture : CultureInfo.CurrentCulture;

    /// <summary>Язык применён явно (не просто умолчание).</summary>
    public bool IsApplied => _applied;

    /// <summary>Сбросить к умолчанию (русский, машинная культура) — для тестов.</summary>
    public void Reset()
    {
        Language = LanguageRules.Default;
        _current = _russian;
        _applied = false;
        _culture = CultureInfo.GetCultureInfo("ru-RU");
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
        RaiseChanged();
    }

    /// <summary>Изменение языка: подписчики перечитывают строки.</summary>
    public event EventHandler? Changed;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Строка по ключу для привязки XAML. Отсутствующий ключ — сам ключ.</summary>
    public string this[string key] => Get(key);

    /// <summary>Все ключи текущего языка (для паритет-теста).</summary>
    public IReadOnlyCollection<string> Keys => _current.Keys.ToList();

    /// <summary>Ключи русского словаря.</summary>
    public IReadOnlyCollection<string> RussianKeys => _russian.Keys.ToList();

    /// <summary>Ключи английского словаря.</summary>
    public IReadOnlyCollection<string> EnglishKeys => _english.Keys.ToList();

    /// <summary>Применить язык. Негодное значение — русский (<see cref="LanguageRules.Normalize"/>).</summary>
    public void Apply(string? language)
    {
        Language = LanguageRules.Normalize(language);

        _current = Language == LanguageRules.English ? _english : _russian;
        _culture = CultureInfo.GetCultureInfo(LanguageRules.CultureName(Language));
        _applied = true;

        // Только UI-культура; CurrentCulture (числа, DatePicker, разбор) намеренно не трогаем.
        CultureInfo.CurrentUICulture = _culture;
        CultureInfo.DefaultThreadCurrentUICulture = _culture;

        RaiseChanged();
    }

    /// <summary>Строка по ключу: текущий язык → русский → сам ключ.</summary>
    public string Get(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (_current.TryGetValue(key, out var value) && value.Length > 0)
        {
            return value;
        }

        if (!ReferenceEquals(_current, _russian)
            && _russian.TryGetValue(key, out var russian)
            && russian.Length > 0)
        {
            return russian;
        }

        return key;
    }

    /// <summary>Строка по ключу.</summary>
    public string T(string key) => Get(key);

    /// <summary>Строка по ключу с подстановкой `{0}`… `string.Format`.</summary>
    public string T(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    private void RaiseChanged()
    {
        void Raise()
        {
            OnPropertyChanged(IndexerName);
            OnPropertyChanged(string.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        // Привязки и коллекции — на потоке Dispatcher; смена языка из тестов без Application — напрямую.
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

    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static Dictionary<string, string> Load(string resourceName)
    {
        var assembly = typeof(AppLocale).Assembly;

        using var stream = assembly.GetManifestResourceStream(resourceName);

        if (stream is null)
        {
            // Словарь всегда встроен; пустой fallback не даёт упасть при старте, текст покажется ключом.
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? new Dictionary<string, string>();

        return new Dictionary<string, string>(dictionary, StringComparer.Ordinal);
    }
}

/// <summary>Короткий доступ к локализации в коде.</summary>
public static class Loc
{
    /// <summary>Текущий язык.</summary>
    public static string Language => AppLocale.Instance.Language;

    /// <summary>Культура дат приложения.</summary>
    public static CultureInfo Culture => AppLocale.Instance.Culture;

    /// <summary>Изменение языка.</summary>
    public static event EventHandler? Changed
    {
        add => AppLocale.Instance.Changed += value;
        remove => AppLocale.Instance.Changed -= value;
    }

    /// <summary>Применить язык.</summary>
    public static void Apply(string? language) => AppLocale.Instance.Apply(language);

    /// <summary>Сбросить к умолчанию (для тестов).</summary>
    public static void Reset() => AppLocale.Instance.Reset();

    /// <summary>Язык применён явно.</summary>
    public static bool IsApplied => AppLocale.Instance.IsApplied;

    /// <summary>Строка по ключу.</summary>
    public static string T(string key) => AppLocale.Instance.Get(key);

    /// <summary>Строка по ключу с подстановкой.</summary>
    public static string T(string key, params object?[] args) => AppLocale.Instance.T(key, args);
}
