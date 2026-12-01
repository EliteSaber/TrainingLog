using TrainingLog.Core.Models;
using TrainingLog.ViewModels;

namespace TrainingLog.Tests;

/// <summary>«На основе» в окне плана: связь восстанавливается, сохраняется, снимается; состав не перекопируется зря.</summary>
public sealed class EditPlanInheritanceViewModelTests
{
    [Fact]
    public async Task НовыйПлан_НаОсновеВыбран_СохраняетСвязьИКопируетСостав()
    {
        using var database = new TemporaryDatabase();
        var squat = new Exercise { Name = "Приседание" };
        await database.Repository.AddAsync(squat);

        var basePlan = new TrainingPlan { Name = "День" };
        basePlan.AddExercise(squat);
        await database.PlanRepository.AddAsync(basePlan);

        var viewModel = new EditPlanViewModel(new TrainingPlan(), isNew: true, database.PlanRepository, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        viewModel.Name = "День Б";
        viewModel.BasePlan = viewModel.BasePlans.Single(p => p.Id == basePlan.Id);

        // состав скопирован из источника (как раньше)...
        Assert.Equal([squat.Id], viewModel.SelectedExercises.Select(row => row.Exercise.Id));

        await viewModel.AcceptCommand.ExecuteAsync(null);

        Assert.True(viewModel.Accepted);

        var created = (await database.PlanRepository.GetAllAsync()).Single(p => p.Name == "День Б");

        // ...и постоянная связь «на основе» сохранена.
        Assert.Equal(basePlan.Id, created.ParentPlanId);
        Assert.Equal([squat.Id], created.Exercises.Select(e => e.Id));
    }

    [Fact]
    public async Task Правка_БазовыйПланВосстанавливается_СоставНеПерекопируется()
    {
        using var database = new TemporaryDatabase();
        var squat = new Exercise { Name = "Приседание" };
        await database.Repository.AddAsync(squat);
        var bench = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(bench);

        var basePlan = new TrainingPlan { Name = "День" };
        basePlan.AddExercise(squat);
        await database.PlanRepository.AddAsync(basePlan);

        // план‑наследник со своим (отличающимся от базового) составом.
        var childPlan = new TrainingPlan { Name = "День Б", ParentPlanId = basePlan.Id };
        childPlan.AddExercise(bench);
        await database.PlanRepository.AddAsync(childPlan);

        var viewModel = new EditPlanViewModel(childPlan, isNew: false, database.PlanRepository, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        // базовый план выбран...
        Assert.Equal(basePlan.Id, viewModel.BasePlan?.Id);

        // ...но состав НЕ перекопирован с базового плана поверх правки.
        Assert.Equal([bench.Id], viewModel.SelectedExercises.Select(row => row.Exercise.Id));

        // восстановление не считается изменением.
        Assert.False(viewModel.AcceptCommand.CanExecute(null));
    }

    [Fact]
    public async Task Правка_ТолькоБазовыйПлан_АктивируетПринять()
    {
        using var database = new TemporaryDatabase();
        var basePlan = new TrainingPlan { Name = "День" };
        await database.PlanRepository.AddAsync(basePlan);

        var childPlan = new TrainingPlan { Name = "День Б" };
        await database.PlanRepository.AddAsync(childPlan);

        var viewModel = new EditPlanViewModel(childPlan, isNew: false, database.PlanRepository, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.False(viewModel.AcceptCommand.CanExecute(null));

        viewModel.BasePlan = viewModel.BasePlans.Single(p => p.Id == basePlan.Id);

        Assert.True(viewModel.AcceptCommand.CanExecute(null));

        await viewModel.AcceptCommand.ExecuteAsync(null);

        var stored = (await database.PlanRepository.GetAllAsync()).Single(p => p.Id == childPlan.Id);
        Assert.Equal(basePlan.Id, stored.ParentPlanId);
    }

    [Fact]
    public async Task Сбросить_СнимаетБазовыйПлан()
    {
        using var database = new TemporaryDatabase();
        var basePlan = new TrainingPlan { Name = "День" };
        await database.PlanRepository.AddAsync(basePlan);
        var childPlan = new TrainingPlan { Name = "День Б", ParentPlanId = basePlan.Id };
        await database.PlanRepository.AddAsync(childPlan);

        var viewModel = new EditPlanViewModel(childPlan, isNew: false, database.PlanRepository, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        viewModel.ResetBaseCommand.Execute(null);

        Assert.Null(viewModel.BasePlan);

        await viewModel.AcceptCommand.ExecuteAsync(null);

        var stored = (await database.PlanRepository.GetAllAsync()).Single(p => p.Id == childPlan.Id);
        Assert.Null(stored.ParentPlanId);
    }

    [Fact]
    public async Task БазовыйПлан_СебяИЦиклНеПредлагается()
    {
        using var database = new TemporaryDatabase();
        var p1 = new TrainingPlan { Name = "план1" };
        await database.PlanRepository.AddAsync(p1);
        var p2 = new TrainingPlan { Name = "план2", ParentPlanId = p1.Id };
        await database.PlanRepository.AddAsync(p2);

        // редактируем план1: план2 — наследник план1, выбор план2 замкнул бы цикл.
        var viewModel = new EditPlanViewModel(p1, isNew: false, database.PlanRepository, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.DoesNotContain(viewModel.BasePlans, p => p.Id == p1.Id);
        Assert.DoesNotContain(viewModel.BasePlans, p => p.Id == p2.Id);
    }
}
