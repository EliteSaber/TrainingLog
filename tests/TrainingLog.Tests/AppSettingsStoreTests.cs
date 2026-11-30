using TrainingLog.Core.Data;
using TrainingLog.Core.Settings;

namespace TrainingLog.Tests;

/// <summary>Файл настроек рядом с программой.</summary>
/// <remarks>
/// Отдельный набор проверок, потому что от него зависит запуск целиком: чтение зовётся до
/// показа окон, и исключение здесь означало бы отказ запуска из-за файла, который правили руками.
/// </remarks>
public sealed class AppSettingsStoreTests
{
    /// <summary>Рядом с программой, а не в рабочем каталоге: тот зависит от способа запуска.</summary>
    /// <remarks>
    /// Сравнение через Path.Combine, а не GetDirectoryName: каталог программы кончается
    /// разделителем, а GetDirectoryName его срезает, и равенство падало бы вовсе.
    /// </remarks>
    [Fact]
    public void Resolve_ФайлРядомСПрограммой()
    {
        var path = AppSettingsStore.Resolve();

        Assert.Equal(AppSettingsStore.FileName, Path.GetFileName(path));
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, AppSettingsStore.FileName), path);
    }

    /// <summary>Файла нет — он создаётся со значением по умолчанию, иначе настройки не появились бы.</summary>
    [Fact]
    public void Load_ФайлаНет_СоздаётЗначениеПоУмолчанию()
    {
        using var settings = new TemporarySettings();

        Assert.False(File.Exists(settings.FilePath));

        var loaded = settings.Store.Load();

        Assert.Equal(AppSettings.DefaultDaysCount, loaded.DaysCount);
        Assert.Equal(SqliteDatabasePath.DefaultDirectory, loaded.DatabaseDirectory);
        Assert.Equal(SqliteDatabasePath.FileName, loaded.DatabaseName);
        Assert.True(File.Exists(settings.FilePath));

        // Отдельным хранилищем: значение должно лежать в файле, а не только в памяти.
        var reread = new AppSettingsStore(settings.FilePath).Load();

        Assert.Equal(AppSettings.DefaultDaysCount, reread.DaysCount);
        Assert.Equal(SqliteDatabasePath.DefaultDirectory, reread.DatabaseDirectory);
        Assert.Equal(SqliteDatabasePath.FileName, reread.DatabaseName);
    }

    /// <summary>Фильтр при запуске по умолчанию свёрнут — и в памяти, и в только что созданном файле.</summary>
    [Fact]
    public void Load_ФайлаНет_ФильтрПриЗапускеСвёрнут()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Load().CollapseFiltersOnStartup);
        Assert.True(new AppSettingsStore(settings.FilePath).Load().CollapseFiltersOnStartup);
    }

    /// <summary>Ключа в старом файле нет — это «как по умолчанию», то есть свёрнутый фильтр.</summary>
    [Fact]
    public void Load_КлючаФильтраНет_Свёрнут()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"DaysCount": 5}""");

        Assert.True(settings.Store.Load().CollapseFiltersOnStartup);
    }

    /// <summary>Развёрнутый вид — записанный <c>false</c>: настройка читается обратно без потерь.</summary>
    [Fact]
    public void Save_ФильтрПриЗапуске_ЧитаетсяОбратно()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Save(new AppSettings { CollapseFiltersOnStartup = false }));

        Assert.False(settings.Store.Load().CollapseFiltersOnStartup);
    }

    [Fact]
    public void Save_ПотомЧитаетсяТоЖеЗначение()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Save(new AppSettings
            {
                DaysCount = 7,
                DatabaseDirectory = @"D:\журнал\базы",
                DatabaseName = "спорт.db",
            }));

        var loaded = settings.Store.Load();

        Assert.Equal(7, loaded.DaysCount);
        Assert.Equal(@"D:\журнал\базы", loaded.DatabaseDirectory);
        Assert.Equal("спорт.db", loaded.DatabaseName);
        Assert.Equal(@"D:\журнал\базы\спорт.db", loaded.DatabasePath);
    }

    /// <summary>Секция Hotkeys: круг «сохранили — прочитали» вместе с остальными полями.</summary>
    /// <remarks>
    /// Словарь сериализуется штатным System.Text.Json, но проверяется не сериализатор: та же
    /// запись обязана вернуться из файла целиком, а не только из памяти хранилища.
    /// </remarks>
    [Fact]
    public void Save_ПотоЧитаетсяСекцияГорячихКлавиш()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Save(new AppSettings
        {
            DaysCount = 7,
            DatabaseDirectory = @"D:\журнал\базы",
            DatabaseName = "спорт.db",
            Hotkeys = new Dictionary<string, string>
            {
                ["Day.Save"] = "Ctrl+Shift+S",
                ["Exercises.Add"] = "F2",
            },
        }));

        var loaded = settings.Store.Load();

        Assert.Equal("Ctrl+Shift+S", loaded.Hotkeys["Day.Save"]);
        Assert.Equal("F2", loaded.Hotkeys["Exercises.Add"]);

        // Отдельным хранилищем: секция лежит в файле, а не только в памяти.
        var reread = new AppSettingsStore(settings.FilePath).Load();

        Assert.Equal("Ctrl+Shift+S", reread.Hotkeys["Day.Save"]);
        Assert.Equal("F2", reread.Hotkeys["Exercises.Add"]);
    }

    /// <summary>Секции нет, она пустая, null или негодное содержимое файла — словарь пуст, не null.</summary>
    /// <remarks>
    /// Пустой словарь, а не null: разбор назначений и умолчаний живёт в WPF-слое, и «отсутствует»
    /// и «пусто» обязаны объясняться там одним значением. Явный null в файле JSON-десериализатор
    /// пишет и поверх инициализатора AppSettings — без нормализации дальше падал бы HotkeyService.
    /// </remarks>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"DaysCount": 5}""")]
    [InlineData("""{"Hotkeys": {}}""")]
    [InlineData("""{"Hotkeys": null}""")]
    [InlineData("{ это не json")]
    public void Load_СекцииГорячихКлавишНет_ПустойСловарь(string content)
    {
        using var settings = new TemporarySettings();
        settings.Write(content);

        Assert.Empty(settings.Store.Load().Hotkeys);
    }

    /// <summary>Секция размеров окон: круг «сохранили — прочитали» вместе с остальными полями.</summary>
    /// <remarks>
    /// Словарь сериализуется штатным System.Text.Json, но проверяется не сериализатор: та же
    /// запись обязана вернуться из файла целиком, а не только из памяти хранилища.
    /// </remarks>
    [Fact]
    public void Save_ПотоЧитаетсяСекцияРазмеровОкон()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Save(new AppSettings
        {
            DaysCount = 7,
            DatabaseDirectory = @"D:\журнал\базы",
            DatabaseName = "спорт.db",
            WindowSizes = new Dictionary<string, WindowSize>
            {
                ["Main"] = new WindowSize { Width = 1000, Height = 700 },
                ["EditExercise"] = new WindowSize { Width = 400, Height = null },
            },
        }));

        var loaded = settings.Store.Load();

        Assert.Equal(1000, loaded.WindowSizes["Main"].Width);
        Assert.Equal(700, loaded.WindowSizes["Main"].Height);
        Assert.Equal(400, loaded.WindowSizes["EditExercise"].Width);
        Assert.Null(loaded.WindowSizes["EditExercise"].Height);

        // Отдельным хранилищем: секция лежит в файле, а не только в памяти.
        var reread = new AppSettingsStore(settings.FilePath).Load();

        Assert.Equal(1000, reread.WindowSizes["Main"].Width);
        Assert.Equal(700, reread.WindowSizes["Main"].Height);
    }

    /// <summary>
    /// Секции нет, она пустая или null — словарь пуст, а не null: «размеров нет» и «размеры
    /// пустые» обязаны объясняться в одном месте.
    /// </summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"WindowSizes": {}}""")]
    [InlineData("""{"WindowSizes": null}""")]
    [InlineData("{ это не json")]
    public void Load_СекцииРазмеровНет_ПустойСловарь(string content)
    {
        using var settings = new TemporarySettings();
        settings.Write(content);

        Assert.Empty(settings.Store.Load().WindowSizes);
    }

    /// <summary>
    /// Негодный размер отбрасывается, годный остаётся: окно с шириной в два пикселя не открыть.
    /// Файл при этом не переписывается — тот же договор, что у DaysCount.
    /// </summary>
    [Fact]
    public void Load_НегодныйРазмерОтбрасывается_ГодныйОстаётся()
    {
        const string content = """
            {"WindowSizes": {"Main": {"Width": 10, "Height": 560}, "Plans": {"Width": 520, "Height": 560}}}
            """;

        using var settings = new TemporarySettings();
        settings.Write(content);

        var loaded = settings.Store.Load();

        Assert.False(loaded.WindowSizes.ContainsKey("Main"));
        Assert.Equal(520, loaded.WindowSizes["Plans"].Width);
    }

    /// <summary>
    /// Пустые и пробельные комбинации назначения не дают: записи отбрасываются, годные остаются.
    /// Файл не переписывается — тот же договор, что у DaysCount.
    /// </summary>
    [Fact]
    public void Load_ПустыеКомбинацииОтбрасываются_ГодныеОстаются_ФайлНеПереписывается()
    {
        const string content = """
            {"Hotkeys": {"Day.Save": "Ctrl+S", "Exercises.Add": "", "Plans.Open": "   "}}
            """;

        using var settings = new TemporarySettings();
        settings.Write(content);

        var loaded = settings.Store.Load();

        Assert.Equal(["Day.Save"], [.. loaded.Hotkeys.Keys]);
        Assert.Equal("Ctrl+S", loaded.Hotkeys["Day.Save"]);
        Assert.Equal(content, File.ReadAllText(settings.FilePath));
    }

    /// <summary>Тема из файла читается: значение доезжает до модели как есть.</summary>
    [Fact]
    public void Load_ТемаИзФайла_Читается()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"Theme": "Dark"}""");

        var loaded = settings.Store.Load();

        Assert.Equal(ThemeRules.Dark, loaded.Theme);
    }

    /// <summary>Темы в файле нет — умолчание: «не записано» значит «как в системе».</summary>
    [Fact]
    public void Load_ТемыНет_Умолчание()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"DaysCount": 5}""");

        var loaded = settings.Store.Load();

        Assert.Equal(ThemeRules.Default, loaded.Theme);
    }

    /// <summary>
    /// Негодная тема откатывается к умолчанию в памяти, а файл не переписывается: правят его
    /// руками, и молчаливая замена испортила бы недописанное — тот же договор, что у DaysCount.
    /// </summary>
    [Fact]
    public void Load_НегоднаяТема_ОткатываетсяКУмолчанию_ФайлНеПереписывается()
    {
        const string content = """{"Theme": "Тёмная"}""";

        using var settings = new TemporarySettings();
        settings.Write(content);

        var loaded = settings.Store.Load();

        Assert.Equal(ThemeRules.Default, loaded.Theme);
        Assert.Equal(content, File.ReadAllText(settings.FilePath));
    }

    /// <summary>Примечание из файла читается: значение доезжает до модели как есть.</summary>
    [Fact]
    public void Load_ПримечаниеИзФайла_Читается()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"NotesExpansion": "WhenHint"}""");

        var loaded = settings.Store.Load();

        Assert.Equal(NotesExpansionRules.WhenHint, loaded.NotesExpansion);
    }

    /// <summary>Примечания в файле нет — умолчание: «не записано» значит «свёрнуто».</summary>
    [Fact]
    public void Load_ПримечанияНет_Умолчание()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"DaysCount": 5}""");

        var loaded = settings.Store.Load();

        Assert.Equal(NotesExpansionRules.Default, loaded.NotesExpansion);
    }

    /// <summary>
    /// Негодное значение откатывается к умолчанию в памяти, а файл не переписывается: правят его
    /// руками, и молчаливая замена испортила бы недописанное — тот же договор, что у темы.
    /// </summary>
    [Fact]
    public void Load_НегодноеПримечание_ОткатываетсяКУмолчанию_ФайлНеПереписывается()
    {
        const string content = """{"NotesExpansion": "Свернуто"}""";

        using var settings = new TemporarySettings();
        settings.Write(content);

        var loaded = settings.Store.Load();

        Assert.Equal(NotesExpansionRules.Default, loaded.NotesExpansion);
        Assert.Equal(content, File.ReadAllText(settings.FilePath));
    }

    /// <summary>Сохранённое значение возвращается из файла тем же: круг «записали — прочитали».</summary>
    [Fact]
    public void Save_Примечание_ВозвращаетсяИзФайла()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Save(new AppSettings
        {
            NotesExpansion = NotesExpansionRules.WhenFilledOrHint,
        }));

        Assert.Equal(
            NotesExpansionRules.WhenFilledOrHint,
            settings.Store.Load().NotesExpansion);
    }

    /// <summary>Источник подтягивания из файла читается: значение доезжает до модели как есть.</summary>
    [Fact]
    public void Load_ИсточникПодтягиванияИзФайла_Читается()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"PreviousValuesSource": "AnyPlan"}""");

        var loaded = settings.Store.Load();

        Assert.Equal(PreviousValuesSourceRules.AnyPlan, loaded.PreviousValuesSource);
    }

    /// <summary>Источника в файле нет — умолчание: «не записано» значит «только из такого же плана».</summary>
    [Fact]
    public void Load_ИсточникаПодтягиванияНет_Умолчание()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"DaysCount": 5}""");

        var loaded = settings.Store.Load();

        Assert.Equal(PreviousValuesSourceRules.Default, loaded.PreviousValuesSource);
    }

    /// <summary>
    /// Негодное значение откатывается к умолчанию в памяти, а файл не переписывается — тот же
    /// договор, что у примечания.
    /// </summary>
    [Fact]
    public void Load_НегодныйИсточникПодтягивания_ОткатываетсяКУмолчанию_ФайлНеПереписывается()
    {
        const string content = """{"PreviousValuesSource": "Из любого плана"}""";

        using var settings = new TemporarySettings();
        settings.Write(content);

        var loaded = settings.Store.Load();

        Assert.Equal(PreviousValuesSourceRules.Default, loaded.PreviousValuesSource);
        Assert.Equal(content, File.ReadAllText(settings.FilePath));
    }

    /// <summary>Сохранённое значение возвращается из файла тем же: круг «записали — прочитали».</summary>
    [Fact]
    public void Save_ИсточникПодтягивания_ВозвращаетсяИзФайла()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Save(new AppSettings
        {
            PreviousValuesSource = PreviousValuesSourceRules.AnyPlan,
        }));

        Assert.Equal(
            PreviousValuesSourceRules.AnyPlan,
            settings.Store.Load().PreviousValuesSource);
    }

    /// <summary>Отступы при записи: в файл заглядывают глазами, когда правят руками.</summary>
    [Fact]
    public void Save_ПишетJsonСОтступами()
    {
        using var settings = new TemporarySettings();

        settings.Store.Save(new AppSettings { DaysCount = 9 });

        Assert.Contains("\"DaysCount\": 9", File.ReadAllText(settings.FilePath), StringComparison.Ordinal);
        Assert.Contains("\"DatabaseDirectory\":", File.ReadAllText(settings.FilePath), StringComparison.Ordinal);
        Assert.Contains("\"DatabaseName\":", File.ReadAllText(settings.FilePath), StringComparison.Ordinal);
    }

    /// <summary>
    /// Негодное содержимое не роняет запуск, и файл при этом не переписывается: его правят
    /// руками, и молчаливая замена испортила бы то, что человек ещё не дописал.
    /// </summary>
    /// <remarks>
    /// Три содержимых, а не одно: поломанный JSON, пустой файл и объект без ключа — три разные
    /// причины, и ни одна не должна была дойти до пользователя исключением.
    /// </remarks>
    [Theory]
    [InlineData("{ это не json")]
    [InlineData("")]
    [InlineData("{}")]
    public void Load_СодержимоеНеРазбирается_ОтдаётПоУмолчаниюИНеПереписываетФайл(string content)
    {
        using var settings = new TemporarySettings();
        settings.Write(content);

        Assert.Equal(AppSettings.DefaultDaysCount, settings.Store.Load().DaysCount);
        Assert.Equal(content, File.ReadAllText(settings.FilePath));
    }

    /// <summary>
    /// Правило одно и у ввода, и у того, что лежит на диске: иначе файл открыл бы журнал на
    /// ноль дней.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(DaysCountRules.MaxDaysCount + 1)]
    public void Load_ЗначениеНеПоДиапазону_ОтдаётПоУмолчанию(int daysCount)
    {
        using var settings = new TemporarySettings();
        settings.Write($$"""{"DaysCount": {{daysCount}}}""");

        Assert.Equal(AppSettings.DefaultDaysCount, settings.Store.Load().DaysCount);
    }

    /// <summary>Правило включительное, и оба края годные — иначе проверялось бы не то.</summary>
    [Theory]
    [InlineData(DaysCountRules.MinDaysCount)]
    [InlineData(DaysCountRules.MaxDaysCount)]
    public void Load_ГраницыДиапазона_Принимаются(int daysCount)
    {
        using var settings = new TemporarySettings();
        settings.Write($$"""{"DaysCount": {{daysCount}}}""");

        Assert.Equal(daysCount, settings.Store.Load().DaysCount);
    }

    /// <summary>Пробельное имя гарнитуры — тоже «по цепочке»: срез края и пустое означают одно.</summary>
    /// <remarks>
    /// Ожидание — литерал, а не тот же <c>FontRules.NormalizeName</c>, которым пользуется хранилище:
    /// иначе сломанная нормализация осталась бы незамеченной, ведь обе стороны сравнения шли бы
    /// через неё.
    /// </remarks>
    [Theory]
    [InlineData("   ", "")]
    [InlineData("  Fira Code  ", "Fira Code")]
    public void Load_ИмяШрифтаНормализуется_ПробелыСрезаются(string font, string expected)
    {
        using var settings = new TemporarySettings();
        settings.Write($$"""{"FontFamily": "{{font}}"}""");

        Assert.Equal(expected, settings.Store.Load().FontFamily);
    }

    /// <summary>
    /// Негодный масштаб откатывает к умолчанию в памяти, а файл не переписывается: его правят
    /// руками, и молчаливая замена испортила бы недописанное.
    /// </summary>
    [Theory]
    [InlineData(79)]
    [InlineData(151)]
    [InlineData(0)]
    public void Load_МасштабНеПоДиапазону_ОтдаётПоУмолчанию(int percent)
    {
        using var settings = new TemporarySettings();
        settings.Write($$"""{"FontSizePercent": {{percent}}}""");

        Assert.Equal(AppSettings.DefaultFontSizePercent, settings.Store.Load().FontSizePercent);
    }

    /// <summary>Правило включительное, и оба края годные — иначе проверялось бы не то.</summary>
    [Theory]
    [InlineData(FontRules.MinScalePercent)]
    [InlineData(FontRules.MaxScalePercent)]
    public void Load_ГраницыМасштаба_Принимаются(int percent)
    {
        using var settings = new TemporarySettings();
        settings.Write($$"""{"FontSizePercent": {{percent}}}""");

        Assert.Equal(percent, settings.Store.Load().FontSizePercent);
    }

    /// <summary>Шрифтовые поля проходят тот же круг «сохранили — прочитали», что и остальные.</summary>
    [Fact]
    public void Save_ПотомЧитаютсяШрифтовыеПоля()
    {
        using var settings = new TemporarySettings();

        Assert.True(settings.Store.Save(new AppSettings
        {
            FontFamily = "Fira Code",
            FontSizePercent = 125,
        }));

        var loaded = settings.Store.Load();

        Assert.Equal("Fira Code", loaded.FontFamily);
        Assert.Equal(125, loaded.FontSizePercent);

        // Отдельным хранилищем: значения лежат в файле, а не только в памяти.
        var reread = new AppSettingsStore(settings.FilePath).Load();

        Assert.Equal("Fira Code", reread.FontFamily);
        Assert.Equal(125, reread.FontSizePercent);
    }

    /// <summary>
    /// Негодное число дней не выбрасывает адрес базы: значения отбираются по одному полю, а не
    /// «весь файл годен или весь файл уходит в умолчание».
    /// </summary>
    [Fact]
    public void Load_СчётчикНегоден_ПоляБазыСохраняются()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"DaysCount": 0, "DatabaseDirectory": "D:\\базы", "DatabaseName": "спорт.db"}""");

        var loaded = settings.Store.Load();

        Assert.Equal(AppSettings.DefaultDaysCount, loaded.DaysCount);
        Assert.Equal(@"D:\базы", loaded.DatabaseDirectory);
        Assert.Equal("спорт.db", loaded.DatabaseName);
    }

    /// <summary>
    /// Пустые поля базы означают брошенное редактирование, а не правку руками: умолчание
    /// подставляется и дописывается в файл, чтобы адрес базы в нём появился целиком.
    /// </summary>
    [Fact]
    public void Load_ПоляБазыПустые_ПодставляетУмолчанияИДописываетВФайл()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"DaysCount": 5, "DatabaseDirectory": "", "DatabaseName": " "}""");

        var loaded = settings.Store.Load();

        Assert.Equal(5, loaded.DaysCount);
        Assert.Equal(SqliteDatabasePath.DefaultDirectory, loaded.DatabaseDirectory);
        Assert.Equal(SqliteDatabasePath.FileName, loaded.DatabaseName);

        var reread = new AppSettingsStore(settings.FilePath).Load();

        Assert.Equal(SqliteDatabasePath.DefaultDirectory, reread.DatabaseDirectory);
        Assert.Equal(SqliteDatabasePath.FileName, reread.DatabaseName);
    }

    /// <summary>
    /// Совсем без ключей поля базы: ключи не видны, но значения всё равно умолчания. Файл не
    /// переписывается — признака, что поля отсутствуют, у разобранного объекта нет.
    /// </summary>
    [Fact]
    public void Load_КлючейБазыНет_БерутсяУмолчанияБезПереписиФайла()
    {
        using var settings = new TemporarySettings();
        settings.Write("""{"DaysCount": 5}""");

        var loaded = settings.Store.Load();

        Assert.Equal(SqliteDatabasePath.DefaultDirectory, loaded.DatabaseDirectory);
        Assert.Equal(SqliteDatabasePath.FileName, loaded.DatabaseName);
        Assert.Equal("""{"DaysCount": 5}""", File.ReadAllText(settings.FilePath));
    }

    /// <summary>Запись в папку не бросает наружу: окно показывает отказ, а не падает.</summary>
    [Fact]
    public void Save_ПутьЗанятКаталогом_ВозвращаетОтказ()
    {
        using var settings = new TemporarySettings();

        Assert.False(new AppSettingsStore(settings.AsDirectory()).Save(new AppSettings()));
    }

    [Fact]
    public void Load_ПутьЗанятКаталогом_ОтдаётПоУмолчанию()
    {
        using var settings = new TemporarySettings();

        Assert.Equal(
            AppSettings.DefaultDaysCount,
            new AppSettingsStore(settings.AsDirectory()).Load().DaysCount);
    }
}
