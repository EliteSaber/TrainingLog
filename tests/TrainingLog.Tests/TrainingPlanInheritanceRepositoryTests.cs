using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;

namespace TrainingLog.Tests;

/// <summary>Прямое наследование плана («На основе») в репозитории: базовый план, проверки, удаление.</summary>
public sealed class TrainingPlanInheritanceRepositoryTests
{
    [Fact]
    public async Task Добавление_НаОсновеСохраняетСвязь()
    {
        using var database = new TemporaryDatabase();
        var basePlan = new TrainingPlan { Name = "День" };
        await database.PlanRepository.AddAsync(basePlan);

        var child = new TrainingPlan { Name = "День Б", ParentPlanId = basePlan.Id };
        var outcome = await database.PlanRepository.AddAsync(child);

        Assert.Equal(AddTrainingPlanOutcome.Added, outcome);

        var stored = (await database.PlanRepository.GetAllAsync()).Single(p => p.Id == child.Id);
        Assert.Equal(basePlan.Id, stored.ParentPlanId);
    }

    [Fact]
    public async Task СамоссылкаОтклоняется()
    {
        using var database = new TemporaryDatabase();
        var plan = new TrainingPlan { Name = "День" };
        await database.PlanRepository.AddAsync(plan);

        var outcome = await database.PlanRepository.UpdateAsync(
            new TrainingPlan { Id = plan.Id, Name = "День", ParentPlanId = plan.Id });

        Assert.Equal(UpdateTrainingPlanOutcome.InvalidParent, outcome);
    }

    [Fact]
    public async Task НесуществующийБазовыйПланОтклоняется()
    {
        using var database = new TemporaryDatabase();

        var addOutcome = await database.PlanRepository.AddAsync(new TrainingPlan { Name = "День", ParentPlanId = 4242 });
        Assert.Equal(AddTrainingPlanOutcome.ParentNotFound, addOutcome);

        var plan = new TrainingPlan { Name = "День" };
        await database.PlanRepository.AddAsync(plan);

        var updateOutcome = await database.PlanRepository.UpdateAsync(
            new TrainingPlan { Id = plan.Id, Name = "День", ParentPlanId = 4242 });
        Assert.Equal(UpdateTrainingPlanOutcome.ParentNotFound, updateOutcome);
    }

    [Fact]
    public async Task ЦиклОтклоняется()
    {
        using var database = new TemporaryDatabase();
        var p1 = new TrainingPlan { Name = "план1" };
        await database.PlanRepository.AddAsync(p1);
        var p2 = new TrainingPlan { Name = "план2", ParentPlanId = p1.Id };
        await database.PlanRepository.AddAsync(p2);

        var outcome = await database.PlanRepository.UpdateAsync(
            new TrainingPlan { Id = p1.Id, Name = "план1", ParentPlanId = p2.Id });

        Assert.Equal(UpdateTrainingPlanOutcome.InvalidParent, outcome);
    }

    [Fact]
    public async Task МинимальныйОбъектОбнуляетБазовыйПлан_ПолнаяЗамена()
    {
        using var database = new TemporaryDatabase();
        var basePlan = new TrainingPlan { Name = "День" };
        await database.PlanRepository.AddAsync(basePlan);
        var child = new TrainingPlan { Name = "День Б", ParentPlanId = basePlan.Id };
        await database.PlanRepository.AddAsync(child);

        var outcome = await database.PlanRepository.UpdateAsync(new TrainingPlan { Id = child.Id, Name = "День Б" });

        Assert.Equal(UpdateTrainingPlanOutcome.Updated, outcome);
        var stored = (await database.PlanRepository.GetAllAsync()).Single(p => p.Id == child.Id);
        Assert.Null(stored.ParentPlanId);
    }

    [Fact]
    public async Task УдалениеБазовогоПланаОбнуляетСвязьНаследникЖивёт()
    {
        using var database = new TemporaryDatabase();
        var basePlan = new TrainingPlan { Name = "День" };
        await database.PlanRepository.AddAsync(basePlan);
        var child = new TrainingPlan { Name = "День Б", ParentPlanId = basePlan.Id };
        await database.PlanRepository.AddAsync(child);

        Assert.True(await database.PlanRepository.DeleteAsync(basePlan.Id));

        var stored = (await database.PlanRepository.GetAllAsync()).Single(p => p.Id == child.Id);
        Assert.Null(stored.ParentPlanId);
    }
}
