using TrainingLog.Core.Settings;

namespace TrainingLog.Tests;

/// <summary>Правило источника подтягивания значений: канон, негодные значения, умолчание.</summary>
public sealed class PreviousValuesSourceRulesTests
{
    /// <summary>Канонические значения годны: их пишет программа.</summary>
    [Theory]
    [InlineData(PreviousValuesSourceRules.SamePlan)]
    [InlineData(PreviousValuesSourceRules.AnyPlan)]
    public void IsValid_Канон_Годен(string value)
    {
        Assert.True(PreviousValuesSourceRules.IsValid(value));
    }

    /// <summary>Регистр не важен: файл настроек правят руками.</summary>
    [Fact]
    public void IsValid_ДругойРегистр_Годен()
    {
        Assert.True(PreviousValuesSourceRules.IsValid("anyplan"));
    }

    /// <summary>Подпись окна и постороннее слово — не правило: молча принять их нельзя.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Из любого плана")]
    [InlineData("Default")]
    public void IsValid_НеКанон_Негоден(string value)
    {
        Assert.False(PreviousValuesSourceRules.IsValid(value));
    }

    /// <summary>Пустое значение — не правило: в файле может стоять null.</summary>
    [Fact]
    public void IsValid_Null_Негоден()
    {
        Assert.False(PreviousValuesSourceRules.IsValid(null));
    }

    /// <summary>Нормализация приводит к канону: в файле должно лежать то же, что пишет программа.</summary>
    [Theory]
    [InlineData("anyplan", PreviousValuesSourceRules.AnyPlan)]
    [InlineData("ANYPLAN", PreviousValuesSourceRules.AnyPlan)]
    [InlineData(" anyplan ", PreviousValuesSourceRules.AnyPlan)]
    [InlineData("sameplan", PreviousValuesSourceRules.SamePlan)]
    [InlineData("SAMEPLAN", PreviousValuesSourceRules.SamePlan)]
    public void Normalize_КанонПриводитсяККанону(string value, string expected)
    {
        Assert.Equal(expected, PreviousValuesSourceRules.Normalize(value));
    }

    /// <summary>
    /// Негодное значение заменяется умолчанием, а не отвергается: значение из файла не должно
    /// ронять запуск приложения.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("Только из такого же плана")]
    [InlineData(null)]
    public void Normalize_Негодное_ОткатываетсяКУмолчанию(string? value)
    {
        Assert.Equal(PreviousValuesSourceRules.Default, PreviousValuesSourceRules.Normalize(value));
    }

    /// <summary>Умолчание — только из такого же плана: без записи в файле поведение прежнее.</summary>
    [Fact]
    public void Default_ТолькоИзТакогожеПлана()
    {
        Assert.Equal(PreviousValuesSourceRules.SamePlan, PreviousValuesSourceRules.Default);
    }

    /// <summary>Список вариантов — ровно канон, его же показывает окно параметров.</summary>
    [Fact]
    public void Options_ВесьКанон()
    {
        Assert.Equal(
            [PreviousValuesSourceRules.SamePlan, PreviousValuesSourceRules.AnyPlan],
            PreviousValuesSourceRules.Options);
    }
}
