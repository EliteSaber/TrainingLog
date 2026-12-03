using TrainingLog.Core.Settings;

namespace TrainingLog.Tests;

/// <summary>Правило языка интерфейса: канон, регистр, негодные значения, умолчание русский.</summary>
public sealed class LanguageRulesTests
{
    [Fact]
    public void Канон_РусскийАнглийский()
    {
        Assert.Equal("Russian", LanguageRules.Russian);
        Assert.Equal("English", LanguageRules.English);
        Assert.Equal(LanguageRules.Russian, LanguageRules.Default);
        Assert.Equal([LanguageRules.Russian, LanguageRules.English], LanguageRules.Options);
    }

    [Theory]
    [InlineData("Russian")]
    [InlineData("English")]
    [InlineData("russian")]
    [InlineData(" english ")]
    public void IsValid_Годные(string value) => Assert.True(LanguageRules.IsValid(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("German")]
    [InlineData("ru")]
    public void IsValid_Негодные(string? value) => Assert.False(LanguageRules.IsValid(value));

    [Theory]
    [InlineData(null, LanguageRules.Russian)]
    [InlineData("", LanguageRules.Russian)]
    [InlineData("German", LanguageRules.Russian)]
    [InlineData("english", LanguageRules.English)]
    [InlineData("Russian", LanguageRules.Russian)]
    public void Normalize_НегодноеКУмолчанию(string? value, string expected) =>
        Assert.Equal(expected, LanguageRules.Normalize(value));

    [Theory]
    [InlineData(LanguageRules.Russian, "ru-RU")]
    [InlineData(LanguageRules.English, "en-US")]
    [InlineData("nonsense", "ru-RU")]
    public void CultureName(string value, string expected) => Assert.Equal(expected, LanguageRules.CultureName(value));
}
