using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;

namespace TrainingLog.Tests;

/// <summary>Подтягивание прошлого с учётом прямого наследования упражнения и плана.</summary>
public sealed class TrainingSessionInheritanceRepositoryTests
{
    private static readonly DateOnly Day = new(2026, 11, 30);
    private static readonly DateOnly Before = new(2026, 12, 1);

    // ---- SamePlan + наследование плана ----

    [Fact]
    public async Task SamePlan_ПланНаследник_ЗаписиБазовогоПланаСчитаютсяОднимПланом()
    {
        using var database = new TemporaryDatabase();
        var exercise = await AddExercise(database, "Жим");
        var basePlan = await AddPlan(database, "День", exercise);
        var childPlan = await AddPlan(database, "День Б", exercise, parentPlanId: basePlan.Id);

        // запись под базовым планом
        await AddSession(database, Day, basePlan, exercise, sets: [(8, 60m)]);

        var previous = await database.SessionRepository.GetPreviousByPlanAsync(childPlan.Id, Before);

        Assert.NotNull(previous);
        Assert.Equal(basePlan.Id, previous.PlanId);
        Assert.Equal(60m, previous.Exercises.Single().Sets.Single().Weight);
    }

    [Fact]
    public async Task SamePlan_ПланНаследник_БлижайшаяПоДатеПоОбъединению()
    {
        using var database = new TemporaryDatabase();
        var exercise = await AddExercise(database, "Жим");
        var basePlan = await AddPlan(database, "День", exercise);
        var childPlan = await AddPlan(database, "День Б", exercise, parentPlanId: basePlan.Id);

        await AddSession(database, new DateOnly(2026, 11, 28), basePlan, exercise, sets: [(8, 50m)]);
        // более свежая запись под самим планом‑наследником
        await AddSession(database, new DateOnly(2026, 11, 29), childPlan, exercise, sets: [(8, 70m)]);

        var previous = await database.SessionRepository.GetPreviousByPlanAsync(childPlan.Id, Before);

        Assert.Equal(70m, previous!.Exercises.Single().Sets.Single().Weight);
    }

    [Fact]
    public async Task SamePlan_Симметрично_БазовыйПланТянетЗаписиНаследника()
    {
        using var database = new TemporaryDatabase();
        var exercise = await AddExercise(database, "Жим");
        var basePlan = await AddPlan(database, "День", exercise);
        var childPlan = await AddPlan(database, "День Б", exercise, parentPlanId: basePlan.Id);

        await AddSession(database, Day, childPlan, exercise, sets: [(8, 60m)]);

        var previous = await database.SessionRepository.GetPreviousByPlanAsync(basePlan.Id, Before);

        Assert.NotNull(previous);
        Assert.Equal(childPlan.Id, previous.PlanId);
    }

    [Fact]
    public async Task SamePlan_БезТранзитивности_ЦепочкаПланов()
    {
        using var database = new TemporaryDatabase();
        var exercise = await AddExercise(database, "Жим");
        var p1 = await AddPlan(database, "план1", exercise);
        var p2 = await AddPlan(database, "план2", exercise, parentPlanId: p1.Id);
        var p3 = await AddPlan(database, "план3", exercise, parentPlanId: p2.Id);

        // запись под план1 (дед); план3 знает только план2.
        await AddSession(database, Day, p1, exercise, sets: [(8, 60m)]);

        Assert.Null(await database.SessionRepository.GetPreviousByPlanAsync(p3.Id, Before));
    }

    // ---- SamePlan + наследование упражнения ----

    [Fact]
    public async Task SamePlan_УпражнениеНаследник_ЗаписиРодителяСовпадают()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);
        var plan = await AddPlan(database, "День", child);

        // запись упражнением‑родителем; план содержит наследника.
        await AddSession(database, Day, plan, parent, sets: [(8, 60m)]);

        var previous = await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, Before);

        Assert.NotNull(previous);
        // сопоставление упражнения делает окно дня; репозиторий отдаёт записанное упражнение.
        Assert.Equal(parent.Id, previous.Exercises.Single().ExerciseId);
        Assert.Equal(60m, previous.Exercises.Single().Sets.Single().Weight);
    }

    // ---- AnyPlan + наследование упражнения + последняя в объединении ----

    [Fact]
    public async Task AnyPlan_НаследникИРодитель_ПоследняяПоДатеВОбъединении()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);
        var plan = await AddPlan(database, "День", child);

        await AddSession(database, new DateOnly(2026, 11, 28), plan, parent, sets: [(8, 50m)]);
        await AddSession(database, new DateOnly(2026, 11, 29), plan, child, sets: [(8, 70m)]);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([child.Id], Before);

        // строка сопоставляется текущему идентификатору; победила свежая запись наследника.
        Assert.NotNull(previous);
        Assert.Equal(child.Id, previous.Exercises.Single().ExerciseId);
        Assert.Equal(70m, previous.Exercises.Single().Sets.Single().Weight);
    }

    [Fact]
    public async Task AnyPlan_НаследникТянетРодителя_ЕслиСвоейЗаписиНет()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);
        var plan = await AddPlan(database, "День", parent);

        await AddSession(database, Day, plan, parent, sets: [(8, 60m)]);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([child.Id], Before);

        Assert.NotNull(previous);
        Assert.Equal(child.Id, previous.Exercises.Single().ExerciseId);
        Assert.Equal(60m, previous.Exercises.Single().Sets.Single().Weight);
    }

    [Fact]
    public async Task AnyPlan_РодительТянетНаследника()
    {
        using var database = new TemporaryDatabase();
        var parent = await AddExercise(database, "Жим");
        var child = await AddExercise(database, "Жим лёжа", parentExerciseId: parent.Id);
        var plan = await AddPlan(database, "День", child);

        await AddSession(database, Day, plan, child, sets: [(8, 60m)]);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([parent.Id], Before);

        Assert.NotNull(previous);
        Assert.Equal(parent.Id, previous.Exercises.Single().ExerciseId);
        Assert.Equal(60m, previous.Exercises.Single().Sets.Single().Weight);
    }

    [Fact]
    public async Task AnyPlan_БезТранзитивности()
    {
        using var database = new TemporaryDatabase();
        var ex1 = await AddExercise(database, "упр1");
        var ex2 = await AddExercise(database, "упр2", parentExerciseId: ex1.Id);
        var ex3 = await AddExercise(database, "упр3", parentExerciseId: ex2.Id);
        var plan = await AddPlan(database, "День", ex1);

        // запись упр1; для упр3 родитель только упр2.
        await AddSession(database, Day, plan, ex1, sets: [(8, 60m)]);

        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([ex3.Id], Before));
    }

    // ---- helpers ----

    private static async Task<Exercise> AddExercise(TemporaryDatabase database, string name, int? parentExerciseId = null)
    {
        var exercise = new Exercise { Name = name, ParentExerciseId = parentExerciseId };
        await database.Repository.AddAsync(exercise);

        return exercise;
    }

    private static async Task<TrainingPlan> AddPlan(
        TemporaryDatabase database,
        string name,
        Exercise exercise,
        int? parentPlanId = null)
    {
        var plan = new TrainingPlan { Name = name, ParentPlanId = parentPlanId };
        plan.AddExercise(exercise);
        await database.PlanRepository.AddAsync(plan);

        return plan;
    }

    private static async Task AddSession(
        TemporaryDatabase database,
        DateOnly date,
        TrainingPlan plan,
        Exercise exercise,
        (int Repetitions, decimal Weight)[] sets)
    {
        var session = new TrainingSession { Date = date, PlanId = plan.Id, PlanName = plan.Name };
        var entry = session.AddExercise(exercise);

        foreach (var (repetitions, weight) in sets)
        {
            entry.AddSet(repetitions, weight);
        }

        await database.SessionRepository.AddAsync(session);
    }
}
