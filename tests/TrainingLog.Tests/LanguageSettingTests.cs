using System.Text.Json;
using TrainingLog.Core.Settings;

namespace TrainingLog.Tests;

/// <summary>Настройка языка в файле: русский по умолчанию, круг, негодное откатывается, файл не переписывается.</summary>
public sealed class LanguageSettingTests
{
    [Fact]
    public void AppSettings_Умолчание_Русский() => Assert.Equal(LanguageRules.Russian, new AppSettings().Language);

    [Fact]
    public void Store_Отсутствует_Русский()
    {
        using var temp = new TemporarySettings();

        temp.Write("{}");

        Assert.Equal(LanguageRules.Russian, temp.Store.Load().Language);
    }

    [Fact]
    public void Store_Круг()
    {
        using var temp = new TemporarySettings();

        temp.Write("{}");

        Assert.True(temp.Store.Save(new AppSettings { Language = LanguageRules.English }));
        Assert.Equal(LanguageRules.English, temp.Store.Load().Language);
        Assert.Equal(
            LanguageRules.English,
            JsonDocument.Parse(File.ReadAllText(temp.FilePath)).RootElement.GetProperty("Language").GetString());
    }

    [Fact]
    public void Store_Негодное_Русский_ФайлНеТронут()
    {
        using var temp = new TemporarySettings();

        temp.Write("{ \"Language\": \"German\" }");

        var before = File.ReadAllText(temp.FilePath);

        Assert.Equal(LanguageRules.Russian, temp.Store.Load().Language);
        Assert.Equal(before, File.ReadAllText(temp.FilePath));
    }
}
