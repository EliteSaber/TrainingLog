using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;
using TrainingLog.Core.Settings;
using TrainingLog.ViewModels;

namespace TrainingLog.Tests;

/// <summary>
/// Окно дня с учётом прямого наследования упражнения и плана («на основе»):
/// подтягивание значений так, будто наследник — это родитель.
/// </summary>
public sealed class AddDayInheritanceTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);

    [Fact]
    public async Task НаследникУпражнения_ПодтягиваетЗначенияРодителяНаДобавлении()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);

        // план содержит наследника; запись прошлого дня — упражнением‑родителем.
        var plan = await AddPlan(database, "День", child);
        await AddSession(database, Day.AddDays(-1), plan, parent, (8, 60m), notes: "носи ремень");

        var viewModel = await CreateInitializedAsync(database, plan);

        var row = viewModel.Exercises.Single();
        var set = row.Sets.Single();

        // как будто выбрано родительское упражнение.
        Assert.True(set.TryParseWeight(out var weight));
        Assert.Equal(60m, weight);
        Assert.Equal("8", set.RepetitionPlaceholder);
        Assert.Equal("носи ремень", row.NotePlaceholder);
    }

    [Fact]
    public async Task Родитель_ПодтягиваетЗначенияНаследника()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);

        var plan = await AddPlan(database, "День", parent);
        await AddSession(database, Day.AddDays(-1), plan, child, (8, 60m));

        var viewModel = await CreateInitializedAsync(database, plan);

        var set = viewModel.Exercises.Single().Sets.Single();

        Assert.True(set.TryParseWeight(out var weight));
        Assert.Equal(60m, weight);
    }

    [Fact]
    public async Task ТочноеСовпадение_ИмеетПриоритетНадРодственным()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);

        var plan = await AddPlan(database, "День", child);
        var session = new TrainingSession { Date = Day.AddDays(-1), PlanId = plan.Id, PlanName = plan.Name };
        session.AddExercise(parent).AddSet(8, 50m);
        session.AddExercise(child).AddSet(8, 70m);
        await database.SessionRepository.AddAsync(session);

        var viewModel = await CreateInitializedAsync(database, plan);

        var set = viewModel.Exercises.Single().Sets.Single();

        // в одной записи есть и родитель, и наследник: строка наследника берёт точное совпадение.
        Assert.True(set.TryParseWeight(out var weight));
        Assert.Equal(70m, weight);
    }

    [Fact]
    public async Task БезТранзитивности_ЦепочкаУпражнений()
    {
        using var database = new TemporaryDatabase();
        var ex1 = await AddExercise(database, "упр1");
        var ex2 = await AddExercise(database, "упр2", parentExerciseId: ex1.Id);
        var ex3 = await AddExercise(database, "упр3", parentExerciseId: ex2.Id);

        var plan = await AddPlan(database, "День", ex3);
        await AddSession(database, Day.AddDays(-1), plan, ex1, (8, 60m));

        var viewModel = await CreateInitializedAsync(database, plan);

        // упр3 знает только упр2; запись упр1 не подтягивается.
        var set = viewModel.Exercises.Single().Sets.Single();
        Assert.False(set.TryParseWeight(out var weight) && weight != 0m);
    }

    [Fact]
    public async Task НовыйПланНаОсновеТекущего_ПодтягиваетИзТекущегоТамГдеСовпадаютУпражнения()
    {
        using var database = new TemporaryDatabase();
        var exercise = await AddExercise(database, "Жим");

        var basePlan = await AddPlan(database, "День", exercise);

        // новый план «на основе» текущего; тот же состав.
        var newPlan = new TrainingPlan { Name = "День Б", ParentPlanId = basePlan.Id };
        newPlan.AddExercise(exercise);
        await database.PlanRepository.AddAsync(newPlan);

        // запись под ТЕКУЩИМ планом, а окно открыто на НОВОМ.
        await AddSession(database, Day.AddDays(-1), basePlan, exercise, (8, 60m));

        var viewModel = await CreateInitializedAsync(database, newPlan);

        var set = viewModel.Exercises.Single().Sets.Single();

        Assert.True(set.TryParseWeight(out var weight));
        Assert.Equal(60m, weight);
    }

    [Fact]
    public async Task НовыйПланНаОсновеТекущего_СовпадениеУпражненийНаследниками()
    {
        using var database = new TemporaryDatabase();
        var parentExercise = await AddExercise(database, "Жим");
        var childExercise = await AddExercise(database, "Жим лёжа", parentExerciseId: parentExercise.Id);

        var basePlan = await AddPlan(database, "День", parentExercise);

        // новый план «на основе» текущего, но упражнение — наследник записанного в текущем.
        var newPlan = new TrainingPlan { Name = "День Б", ParentPlanId = basePlan.Id };
        newPlan.AddExercise(childExercise);
        await database.PlanRepository.AddAsync(newPlan);

        await AddSession(database, Day.AddDays(-1), basePlan, parentExercise, (8, 60m));

        var viewModel = await CreateInitializedAsync(database, newPlan);

        var set = viewModel.Exercises.Single().Sets.Single();

        Assert.True(set.TryParseWeight(out var weight));
        Assert.Equal(60m, weight);
    }

    [Fact]
    public async Task AnyPlan_Наследник_ПоследняяПоДатеВОбъединении()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);

        var plan = await AddPlan(database, "День", child);
        await AddSession(database, Day.AddDays(-3), plan, parent, (8, 50m));
        await AddSession(database, Day.AddDays(-1), plan, child, (8, 70m));

        var viewModel = await CreateInitializedAsync(database, plan, PreviousValuesSourceRules.AnyPlan);

        var set = viewModel.Exercises.Single().Sets.Single();

        Assert.True(set.TryParseWeight(out var weight));
        Assert.Equal(70m, weight);
    }

    // ---- helpers ----

    private static async Task<Exercise> AddExercise(TemporaryDatabase database, string name, int? parentExerciseId = null)
    {
        var exercise = new Exercise { Name = name, ParentExerciseId = parentExerciseId };
        await database.Repository.AddAsync(exercise);

        return exercise;
    }

    private static async Task<TrainingPlan> AddPlan(TemporaryDatabase database, string name, Exercise exercise)
    {
        var plan = new TrainingPlan { Name = name };
        plan.AddExercise(exercise);
        await database.PlanRepository.AddAsync(plan);

        return plan;
    }

    private static async Task AddSession(
        TemporaryDatabase database,
        DateOnly date,
        TrainingPlan plan,
        Exercise exercise,
        (int Repetitions, decimal Weight) set,
        string? notes = null)
    {
        var session = new TrainingSession { Date = date, PlanId = plan.Id, PlanName = plan.Name };
        var entry = session.AddExercise(exercise);
        entry.AddSet(set.Repetitions, set.Weight);
        entry.Notes = notes;

        await database.SessionRepository.AddAsync(session);
    }

    private static async Task<AddDayViewModel> CreateInitializedAsync(
        TemporaryDatabase database,
        TrainingPlan plan,
        string previousValuesSource = PreviousValuesSourceRules.Default)
    {
        var viewModel = new AddDayViewModel(
            database.SessionRepository,
            database.PlanRepository,
            Day,
            previousValuesSource: previousValuesSource);

        await viewModel.InitializeCommand.ExecuteAsync(null);

        viewModel.SelectedPlan = viewModel.Plans.Single(candidate => candidate.Id == plan.Id);
        await WaitUntilAsync(() => !viewModel.IsLoading);

        return viewModel;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
