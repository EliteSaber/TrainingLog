using Microsoft.EntityFrameworkCore;
using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;

namespace TrainingLog.Tests;

/// <summary>
/// Журнал тренировок. Порядок выполнения и порядок подходов проверяются как инвариант: на них
/// держится вся раскладка строки дня.
/// </summary>
public sealed class TrainingSessionRepositoryTests
{
    [Fact]
    public async Task AddAsync_ДеньСупражнениямиИПодходами_СохраняетВсёИНормализуетНомера()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var bench = await AddExerciseAsync(database, "Жим");
        var plan = await AddPlanAsync(database, "Ноги", squat, bench);

        // Ссылка на план задаётся идентификатором: так её передаёт окно добавления дня, а навигация
        // остаётся незаполненной, и тянуть её в граф вставки не нужно.
        var session = new TrainingSession
        {
            Date = new DateOnly(2026, 10, 5),
            PlanId = plan.Id,
            PlanName = plan.Name,
        };

        var legs = session.AddExercise(bench, "сначала жим");
        legs.AddSet(8, 60m);
        legs.AddSet(6, 70m);

        var upper = session.AddExercise(squat);
        upper.AddSet(10, 40m);

        var outcome = await database.SessionRepository.AddAsync(session);

        Assert.Equal(AddTrainingSessionOutcome.Added, outcome);
        Assert.True(session.Id > 0);

        var stored = Assert.Single(await database.SessionRepository.GetAsync());

        Assert.Equal("Ноги", stored.PlanName);
        Assert.Equal(plan.Id, stored.PlanId);

        Assert.Collection(
            stored.Exercises.OrderBy(entry => entry.Order),
            first =>
            {
                Assert.Equal(1, first.Order);
                Assert.Equal(bench.Id, first.ExerciseId);
                Assert.Equal("Жим", first.ExerciseName);
                Assert.Equal("сначала жим", first.Notes);
            },
            second =>
            {
                Assert.Equal(2, second.Order);
                Assert.Equal(squat.Id, second.ExerciseId);
            });

        var sets = stored.Exercises.First(entry => entry.ExerciseId == bench.Id).Sets;

        Assert.Collection(
            sets.OrderBy(set => set.Order),
            first =>
            {
                Assert.Equal(1, first.Order);
                Assert.Equal(8, first.Repetitions);
                Assert.Equal(60m, first.Weight);
            },
            second =>
            {
                Assert.Equal(2, second.Order);
                Assert.Equal(6, second.Repetitions);
                Assert.Equal(70m, second.Weight);
            });
    }

    /// <summary>SQLite хранит вес как текст: тихо обрезанный вес в журнале недопустим.</summary>
    [Fact]
    public async Task AddAsync_ДробныйВес_ВозвращаетсяБезОкругления()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 5), PlanName = "День" };
        session.AddExercise(squat).AddSet(5, 82.5m);

        await database.SessionRepository.AddAsync(session);

        Assert.Equal(82.5m, Assert.Single(Assert.Single((await database.SessionRepository.GetAsync()).Single().Exercises).Sets).Weight);
    }

    [Fact]
    public async Task AddAsync_НаДатуУжеЕстьЗапись_ВозвращаетDateTaken()
    {
        using var database = new TemporaryDatabase();
        var date = new DateOnly(2026, 10, 5);

        Assert.Equal(
            AddTrainingSessionOutcome.Added,
            await database.SessionRepository.AddAsync(new TrainingSession { Date = date, PlanName = "День" }));

        var second = new TrainingSession { Date = date, PlanName = "День" };

        Assert.Equal(AddTrainingSessionOutcome.DateTaken, await database.SessionRepository.AddAsync(second));
        Assert.Single(await database.SessionRepository.GetAsync());
        Assert.Equal(0, second.Id);
    }

    [Fact]
    public async Task AddAsync_БезНазванияПлана_ВозвращаетPlanIsEmpty()
    {
        using var database = new TemporaryDatabase();

        var outcome = await database.SessionRepository.AddAsync(
            new TrainingSession { Date = new DateOnly(2026, 10, 5), PlanName = "   " });

        Assert.Equal(AddTrainingSessionOutcome.PlanIsEmpty, outcome);
        Assert.Empty(await database.SessionRepository.GetAsync());
    }

    [Fact]
    public async Task GetAsync_СвежиеСверху_АДатаПоУбыванию()
    {
        using var database = new TemporaryDatabase();
        await AddSessionAsync(database, new DateOnly(2026, 10, 1));
        await AddSessionAsync(database, new DateOnly(2026, 10, 5));
        await AddSessionAsync(database, new DateOnly(2026, 10, 3));

        var all = await database.SessionRepository.GetAsync();

        Assert.Equal(
            [new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 3), new DateOnly(2026, 10, 1)],
            all.Select(session => session.Date));
    }

    [Fact]
    public async Task GetAsync_Период_ОграничиваетПоДатамВключительно()
    {
        using var database = new TemporaryDatabase();
        await AddSessionAsync(database, new DateOnly(2026, 10, 1));
        await AddSessionAsync(database, new DateOnly(2026, 10, 3));
        await AddSessionAsync(database, new DateOnly(2026, 10, 5));

        var period = await database.SessionRepository.GetAsync(
            new DateOnly(2026, 10, 3),
            new DateOnly(2026, 10, 5));

        Assert.Equal(
            [new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 3)],
            period.Select(session => session.Date));
    }

    [Fact]
    public async Task GetAsync_ПериодИЛимит_ПоследниеВнутриПериода()
    {
        using var database = new TemporaryDatabase();
        for (var day = 1; day <= 5; day++)
        {
            await AddSessionAsync(database, new DateOnly(2026, 10, day));
        }

        var latest = await database.SessionRepository.GetAsync(
            new DateOnly(2026, 10, 2),
            new DateOnly(2026, 10, 5),
            count: 2);

        // Лимит считается после отбора периода и сортировки: «последние два» — это 5 и 4,
        // а не первые два дня периода.
        Assert.Equal(
            [new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 4)],
            latest.Select(session => session.Date));
    }

    [Fact]
    public async Task GetAsync_ОткрытыеГраницы_ОграничиваютТолькоСвоюСторону()
    {
        using var database = new TemporaryDatabase();
        for (var day = 1; day <= 5; day++)
        {
            await AddSessionAsync(database, new DateOnly(2026, 10, day));
        }

        var fromThird = await database.SessionRepository.GetAsync(new DateOnly(2026, 10, 3));
        var toThird = await database.SessionRepository.GetAsync(toInclusive: new DateOnly(2026, 10, 3));

        Assert.Equal(
            [new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 4), new DateOnly(2026, 10, 3)],
            fromThird.Select(session => session.Date));

        Assert.Equal(
            [new DateOnly(2026, 10, 3), new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 1)],
            toThird.Select(session => session.Date));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetAsync_НегодныйЛимит_Пусто(int count)
    {
        using var database = new TemporaryDatabase();
        await AddSessionAsync(database, new DateOnly(2026, 10, 5));

        Assert.Empty(await database.SessionRepository.GetAsync(count: count));
    }

    [Fact]
    public async Task GetLatestAsync_БерётТолькоПоследниеСоСставом()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");

        foreach (var day in new[] { 1, 3, 5 })
        {
            var session = new TrainingSession { Date = new DateOnly(2026, 10, day), PlanName = "День" };
            session.AddExercise(squat).AddSet(8, 60m);
            await database.SessionRepository.AddAsync(session);
        }

        var latest = await database.SessionRepository.GetLatestAsync(2);

        Assert.Equal(
            [new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 3)],
            latest.Select(session => session.Date));

        // Граф приходит целиком: строка дня без подходов показывать нечего.
        Assert.All(latest, session => Assert.Single(Assert.Single(session.Exercises).Sets));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetLatestAsync_НольЗаписей_Пусто(int count)
    {
        using var database = new TemporaryDatabase();
        await AddSessionAsync(database, new DateOnly(2026, 10, 5));

        Assert.Empty(await database.SessionRepository.GetLatestAsync(count));
    }

    [Fact]
    public async Task GetByDateAsync_ЗаписиНет_ВозвращаетNull()
    {
        using var database = new TemporaryDatabase();
        await AddSessionAsync(database, new DateOnly(2026, 10, 1));

        Assert.NotNull(await database.SessionRepository.GetByDateAsync(new DateOnly(2026, 10, 1)));
        Assert.Null(await database.SessionRepository.GetByDateAsync(new DateOnly(2026, 10, 2)));
    }

    /// <summary>Ушедшие упражнения и подходы должны исчезнуть из базы, а не остаться с прошлой редакции.</summary>
    [Fact]
    public async Task UpdateAsync_ПравкаДня_ПереписываетСоставИПодходы()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var bench = await AddExerciseAsync(database, "Жим");
        var plan = await AddPlanAsync(database, "Ноги", squat, bench);

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 5), Plan = plan, PlanName = plan.Name };
        var first = session.AddExercise(squat);
        first.AddSet(10, 40m);
        first.AddSet(8, 45m);
        session.AddExercise(bench).AddSet(5, 60m);

        await database.SessionRepository.AddAsync(session);

        var edit = new TrainingSession { Id = session.Id, Date = session.Date, Plan = plan, PlanName = "  Ноги  " };
        var only = edit.AddExercise(bench);
        only.AddSet(5, 65m);
        only.AddSet(5, 70m);

        Assert.Equal(UpdateTrainingSessionOutcome.Updated, await database.SessionRepository.UpdateAsync(edit));

        var stored = Assert.Single(await database.SessionRepository.GetAsync());

        Assert.Equal("Ноги", stored.PlanName);
        Assert.Equal(bench.Id, Assert.Single(stored.Exercises).ExerciseId);
        Assert.Equal([65m, 70m], stored.Exercises.Single().Sets.OrderBy(set => set.Order).Select(set => set.Weight));

        // Отдельный контекст: каскад от базы проверяется на том, что осталось в самой таблице.
        await using var context = await database.Factory.CreateDbContextAsync();
        Assert.Equal(2, await context.TrainingSets.CountAsync());
        Assert.Equal(1, await context.ExerciseEntries.CountAsync());
    }

    /// <summary>
    /// Дату могли занять, пока окно правки было открыто: отказ возвращается значением, а не
    /// исключением — иначе окно падало бы вместо сообщения.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_НоваяДатаЗанята_ВозвращаетDateTaken()
    {
        using var database = new TemporaryDatabase();
        var first = new TrainingSession { Date = new DateOnly(2026, 10, 5), PlanName = "День" };
        var second = new TrainingSession { Date = new DateOnly(2026, 10, 6), PlanName = "День" };

        await database.SessionRepository.AddAsync(first);
        await database.SessionRepository.AddAsync(second);

        var edit = new TrainingSession
        {
            Id = first.Id,
            Date = second.Date,
            PlanName = first.PlanName,
        };

        Assert.Equal(
            UpdateTrainingSessionOutcome.DateTaken,
            await database.SessionRepository.UpdateAsync(edit));

        // Неудачная правка ничего не переписала: обе записи стоят на своих датах прежними.
        var unchanged = await database.SessionRepository.GetByDateAsync(first.Date);
        Assert.Equal(first.Id, unchanged!.Id);
        Assert.Equal(first.PlanName, unchanged.PlanName);
        Assert.Equal(second.Id, (await database.SessionRepository.GetByDateAsync(second.Date))!.Id);
    }

    /// <summary>
    /// Проверяется именно идентификатор: навигация при чтении не грузится, обнуление её ничего бы
    /// не доказало.
    /// </summary>
    [Fact]
    public async Task УдалениеУпражнения_ЗаписьОстаётсяСКопиейНазвания()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 5), PlanName = "Ноги" };
        session.AddExercise(squat).AddSet(10, 40m);
        await database.SessionRepository.AddAsync(session);

        await database.Repository.DeleteAsync(squat.Id);

        var stored = Assert.Single(await database.SessionRepository.GetAsync());
        var entry = Assert.Single(stored.Exercises);

        Assert.Null(entry.ExerciseId);
        Assert.Equal("Приседание", entry.ExerciseName);
    }

    [Fact]
    public async Task УдалениеПлана_ЗаписьОстаётсяСКопиейНазвания()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 5), Plan = plan, PlanName = plan.Name };
        session.AddExercise(squat).AddSet(10, 40m);
        await database.SessionRepository.AddAsync(session);

        await database.PlanRepository.DeleteAsync(plan.Id);

        var stored = Assert.Single(await database.SessionRepository.GetAsync());

        Assert.Null(stored.PlanId);
        Assert.Equal("Ноги", stored.PlanName);
        Assert.Equal("Приседание", Assert.Single(stored.Exercises).ExerciseName);
    }

    /// <summary>Запись собирается по тому, что есть в базе, — как и у плана.</summary>
    [Fact]
    public async Task AddAsync_УпражнениеУдаленоПокаОткрыто_ВыпадаетИзЗаписи()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 5), PlanName = "Ноги" };
        session.AddExercise(squat).AddSet(10, 40m);

        await database.Repository.DeleteAsync(squat.Id);
        await database.SessionRepository.AddAsync(session);

        var entry = Assert.Single(Assert.Single(await database.SessionRepository.GetAsync()).Exercises);

        Assert.Null(entry.ExerciseId);
        Assert.Equal("Приседание", entry.ExerciseName);
        Assert.Equal(40m, Assert.Single(entry.Sets).Weight);
    }

    [Fact]
    public async Task GetPreviousByPlanAsync_ОтдаётБлижайшуюПрошедшуюСТемЖеПланом()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);
        var other = await AddPlanAsync(database, "Верх", squat);

        // Записи с тем же планом: подтягиваться должна ближайшая прошедшая, а не самая давняя.
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 1), plan, 10, 40m);
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 8), plan, 8, 60m);
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 10), plan, 5, 80m);

        // Записи с другим планом пропускаются: план сопоставляется по идентификатору, а не по дате.
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 9), other, 12, 20m);

        var previous = await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, new DateOnly(2026, 10, 10));

        Assert.NotNull(previous);
        Assert.Equal(new DateOnly(2026, 10, 8), previous.Date);
        Assert.Equal(plan.Id, previous.PlanId);

        var set = Assert.Single(Assert.Single(previous.Exercises).Sets);

        Assert.Equal(8, set.Repetitions);
        Assert.Equal(60m, set.Weight);
    }

    /// <summary>Иначе «раньше» незаметно превратилось бы в «не позже».</summary>
    [Fact]
    public async Task GetPreviousByPlanAsync_ДатаИПозже_НеБерутся()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        var same = new DateOnly(2026, 10, 10);

        await AddSessionWithSetsAsync(database, same, plan, 5, 80m);
        await AddSessionWithSetsAsync(database, same.AddDays(1), plan, 5, 90m);

        Assert.Null(await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, same));

        // На следующий день берётся запись самой граничной даты — то есть «раньше» нацело.
        Assert.Equal(
            same,
            (await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, same.AddDays(1)))!.Date);
    }

    [Fact]
    public async Task GetPreviousByPlanAsync_ПрошлогоДняНет_ВозвращаетNull()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        Assert.Null(await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, new DateOnly(2026, 10, 10)));

        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 10), plan, 5, 80m);

        // Запись без плана источником быть не может: подтягивать нечего, и иначе в пустое
        // упражнение попали бы веса чужой тренировки.
        var withoutPlan = new TrainingSession { Date = new DateOnly(2026, 10, 9), PlanName = "День" };

        await database.SessionRepository.AddAsync(withoutPlan);

        Assert.Null(await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, new DateOnly(2026, 10, 10)));
    }

    /// <summary>Запрос по нулевому идентификатору вернул бы первую запись без плана — веса чужой тренировки.</summary>
    [Fact]
    public async Task GetPreviousByPlanAsync_ПланНеСохранён_ВозвращаетNull()
    {
        using var database = new TemporaryDatabase();

        await AddSessionAsync(database, new DateOnly(2026, 10, 1));

        Assert.Null(await database.SessionRepository.GetPreviousByPlanAsync(0, new DateOnly(2026, 10, 10)));
    }

    /// <summary>Подтягивание обязано вести себя так же, как чтение дня.</summary>
    [Fact]
    public async Task GetPreviousByPlanAsync_ПодходыПоПорядку()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var bench = await AddExerciseAsync(database, "Жим");
        var plan = await AddPlanAsync(database, "Ноги", squat, bench);

        var session = new TrainingSession
        {
            Date = new DateOnly(2026, 10, 8),
            PlanId = plan.Id,
            PlanName = plan.Name,
        };

        var legs = session.AddExercise(squat);

        legs.AddSet(10, 40m);
        legs.AddSet(8, 45m);

        session.AddExercise(bench).AddSet(5, 60m);

        await database.SessionRepository.AddAsync(session);

        var previous = await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, new DateOnly(2026, 10, 10));

        Assert.Equal(
            [(10, 40m), (8, 45m)],
            previous!.Exercises
                .Single(entry => entry.ExerciseId == squat.Id)
                .Sets
                .OrderBy(set => set.Order)
                .Select(set => (set.Repetitions, set.Weight)));
    }

    /// <summary>Упражнение, повторяющееся в нескольких планах, подтягивается из последнего выполнения, а не из последнего такого же плана.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_БерётПоследнееВыполнениеУпражненияНезависимоОтПлана()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var legs = await AddPlanAsync(database, "Ноги", squat);
        var other = await AddPlanAsync(database, "Верх", squat);

        // Тот же план раньше, другой план позже: план-источник не приоритет.
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 5), legs, 10, 40m);
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 8), other, 8, 60m);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10));

        Assert.NotNull(previous);
        Assert.Equal(new DateOnly(2026, 10, 8), previous.Date);

        var set = Assert.Single(Assert.Single(previous.Exercises).Sets);

        Assert.Equal(8, set.Repetitions);
        Assert.Equal(60m, set.Weight);
    }

    /// <summary>Последняя запись с тем же планом не приоритет: берётся последнее упражнение где угодно.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_ПоследнийТакойжеПланНеПриоритет()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var legs = await AddPlanAsync(database, "Ноги", squat);
        var other = await AddPlanAsync(database, "Верх", squat);

        // Такой же план позже, чужой план ещё позже — но упражнения в нём нет: берётся последнее с упражнением.
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 8), legs, 8, 60m);

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 9), PlanId = other.Id, PlanName = other.Name };
        session.AddExercise(squat).AddSet(12, 20m);
        await database.SessionRepository.AddAsync(session);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10));

        Assert.Equal(new DateOnly(2026, 10, 9), previous!.Date);
        Assert.Null(previous.PlanId); // собранная запись не несёт плана
        Assert.Equal(12, Assert.Single(Assert.Single(previous.Exercises).Sets).Repetitions);
    }

    /// <summary>Запись без плана (удалённый из справочника) тоже источник: план не фильтр.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_УчитываютсяЗаписиБезПлана()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 5), plan, 8, 60m);

        // Запись без плана, позже, с тем же упражнением.
        var withoutPlan = new TrainingSession { Date = new DateOnly(2026, 10, 8), PlanName = "День" };
        withoutPlan.AddExercise(squat).AddSet(6, 70m);
        await database.SessionRepository.AddAsync(withoutPlan);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10));

        Assert.Equal(new DateOnly(2026, 10, 8), previous!.Date);
        Assert.Equal(6, Assert.Single(Assert.Single(previous.Exercises).Sets).Repetitions);
    }

    /// <summary>Иначе «раньше» незаметно превратилось бы в «не позже».</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_ДатаИПозже_НеБерутся()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        var same = new DateOnly(2026, 10, 10);

        await AddSessionWithSetsAsync(database, same, plan, 5, 80m);
        await AddSessionWithSetsAsync(database, same.AddDays(1), plan, 5, 90m);

        // На ту же дату и позже — не берётся: текущий день не свой источник.
        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], same));

        // На следующий день берётся запись самой граничной даты.
        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], same.AddDays(1));
        Assert.Equal(same, previous!.Date);
    }

    /// <summary>Упражнения вне списка не возвращаются, но история остальных не страдает.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_УпражненияВнеСпискаНеВозвращаются()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var bench = await AddExerciseAsync(database, "Жим");
        var plan = await AddPlanAsync(database, "Всё", squat, bench);

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 8), PlanId = plan.Id, PlanName = plan.Name };
        session.AddExercise(squat).AddSet(10, 40m);
        session.AddExercise(bench).AddSet(5, 60m);
        await database.SessionRepository.AddAsync(session);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10));

        var only = Assert.Single(previous!.Exercises);
        Assert.Equal(squat.Id, only.ExerciseId);
    }

    /// <summary>Совпадение — по идентификатору упражнения, а не по названию; неизвестные id не мешают.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_ПоИдентификатору_НеПоНазванию_НеизвестныеПропускаются()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 8), plan, 8, 60m);

        // Незнакомый идентификатор в списке — просто нечего подтянуть для него.
        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync(
            [squat.Id, int.MaxValue], new DateOnly(2026, 10, 10));
        Assert.Equal(squat.Id, Assert.Single(previous!.Exercises).ExerciseId);

        // Только незнакомый идентификатор — null, а не совпадение по названию.
        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([int.MaxValue], new DateOnly(2026, 10, 10)));
    }

    /// <summary>Упражнение, удалённое из справочника (нет ссылки), совпадений не даёт.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_БезСсылкиВСправочник_НеМатчится()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");

        // Запись с тем же названием, но без ссылки на упражнение справочника.
        var session = new TrainingSession { Date = new DateOnly(2026, 10, 8), PlanName = "День" };
        session.AddExercise("Приседание").AddSet(8, 60m);
        await database.SessionRepository.AddAsync(session);

        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10)));
    }

    /// <summary>Каждое упражнение — из своего последнего выполнения; дата ответа — самая свежая среди источников.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_ПерУпражненческийИсточник_ДатаСамогоСвежего()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var bench = await AddExerciseAsync(database, "Жим");
        var plan = await AddPlanAsync(database, "Всё", squat, bench);

        // Приседание — недавно и в одном плане, жим — давно в другом.
        var legs = await AddPlanAsync(database, "Ноги", squat);

        var squatSession = new TrainingSession { Date = new DateOnly(2026, 10, 9), PlanId = legs.Id, PlanName = legs.Name };
        squatSession.AddExercise(squat).AddSet(8, 60m);
        await database.SessionRepository.AddAsync(squatSession);

        var benchSession = new TrainingSession { Date = new DateOnly(2026, 10, 3), PlanName = "День" };
        benchSession.AddExercise(bench).AddSet(5, 70m);
        await database.SessionRepository.AddAsync(benchSession);

        // План окна не обязан совпадать с источником.
        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync(
            [squat.Id, bench.Id], new DateOnly(2026, 10, 10));

        Assert.Equal(2, previous!.Exercises.Count);
        Assert.Equal(8, previous.Exercises.Single(e => e.ExerciseId == squat.Id).Sets.Single().Repetitions);
        Assert.Equal(5, previous.Exercises.Single(e => e.ExerciseId == bench.Id).Sets.Single().Repetitions);

        // Самая свежая дата среди источников.
        Assert.Equal(new DateOnly(2026, 10, 9), previous.Date);
    }

    /// <summary>Подходы копируются по порядку, примечание и название — тоже; план собранной записи не заполняется.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_ПодходыПоПорядку_ПоляСкопированы_ПланНеЗаполняется()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 8), PlanId = plan.Id, PlanName = plan.Name };
        var entry = session.AddExercise(squat, "держать спину");
        entry.AddSet(10, 40m);
        entry.AddSet(8, 45m);
        await database.SessionRepository.AddAsync(session);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10));

        var only = Assert.Single(previous!.Exercises);

        Assert.Equal(squat.Id, only.ExerciseId);
        Assert.Equal("Приседание", only.ExerciseName);
        Assert.Equal("держать спину", only.Notes);
        Assert.Equal([(10, 40m), (8, 45m)], only.Sets.OrderBy(set => set.Order).Select(set => (set.Repetitions, set.Weight)));

        // Собранная заново запись не несёт плана источника.
        Assert.Null(previous.PlanId);
        Assert.Null(previous.Plan);
    }

    /// <summary>
    /// Пер-упражненческая дата источника (<c>ExerciseEntry.SourceDate</c>): своя у каждого, а не
    /// самая свежая в <c>TrainingSession.Date</c>. Немаппимое поле, колонкой не становится.
    /// </summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_SourceDate_СвояУКаждогоУпражнения_ДатаЗаписиМаксимум()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var bench = await AddExerciseAsync(database, "Жим");
        var plan = await AddPlanAsync(database, "Всё", squat, bench);

        // Приседание — недавно, жим — давно, в разных записях.
        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 9), plan, 8, 60m);
        var benchSession = new TrainingSession { Date = new DateOnly(2026, 10, 3), PlanName = "День" };
        benchSession.AddExercise(bench).AddSet(5, 70m);
        await database.SessionRepository.AddAsync(benchSession);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync(
            [squat.Id, bench.Id], new DateOnly(2026, 10, 10));

        // Своя дата у каждого упражнения…
        Assert.Equal(new DateOnly(2026, 10, 9), previous!.Exercises.Single(e => e.ExerciseId == squat.Id).SourceDate);
        Assert.Equal(new DateOnly(2026, 10, 3), previous.Exercises.Single(e => e.ExerciseId == bench.Id).SourceDate);

        // …а дата записи — по-прежнему максимум среди источников.
        Assert.Equal(new DateOnly(2026, 10, 9), previous.Date);
    }

    /// <summary>Внутри одной записи при повторе упражнения берётся последнее по номеру выполнения.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_ПовторУпражненияВОднойЗаписи_ПоследнийПоПорядку()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 8), PlanId = plan.Id, PlanName = plan.Name };

        session.AddExercise(squat).AddSet(10, 40m);
        session.AddExercise(squat).AddSet(5, 80m); // повтор того же упражнения позже в дне

        await database.SessionRepository.AddAsync(session);

        var previous = await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10));

        var only = Assert.Single(previous!.Exercises);
        Assert.Equal(5, Assert.Single(only.Sets).Repetitions);
        Assert.Equal(80m, Assert.Single(only.Sets).Weight);
    }

    /// <summary>Пустой список упражнений и отсутствие совпадений — null, а не пустая запись.</summary>
    [Fact]
    public async Task GetPreviousAnyPlanAsync_СовпаденийНет_ВозвращаетNull()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var plan = await AddPlanAsync(database, "Ноги", squat);

        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([], new DateOnly(2026, 10, 10)));
        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([squat.Id], new DateOnly(2026, 10, 10)));

        await AddSessionWithSetsAsync(database, new DateOnly(2026, 10, 8), plan, 8, 60m);

        // Пустой список не «показать всё».
        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([], new DateOnly(2026, 10, 10)));
        // Неположительные идентификаторы не совпадают с ничем.
        Assert.Null(await database.SessionRepository.GetPreviousAnyPlanAsync([0], new DateOnly(2026, 10, 10)));
    }

    [Fact]
    public async Task DeleteAsync_ЗаписиНет_ВозвращаетFalse()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");

        var session = new TrainingSession { Date = new DateOnly(2026, 10, 5), PlanName = "День" };
        session.AddExercise(squat).AddSet(8, 60m);
        await database.SessionRepository.AddAsync(session);

        Assert.True(await database.SessionRepository.DeleteAsync(session.Id));
        Assert.False(await database.SessionRepository.DeleteAsync(session.Id));
        Assert.Empty(await database.SessionRepository.GetAsync());

        // Каскад от базы: упражнения и подходы удалены вместе с записью, а не осиротели
        // в таблицах — чтение журнала осиротевшие строки не показало бы.
        await using var context = await database.Factory.CreateDbContextAsync();
        Assert.Equal(0, await context.ExerciseEntries.CountAsync());
        Assert.Equal(0, await context.TrainingSets.CountAsync());
    }

    /// <summary>
    /// Порядок упражнений и подходов при чтении — по номеру, а не по порядку строк в базе.
    /// </summary>
    /// <remarks>
    /// Строки лежат в базе в физическом порядке вставки, и он не обязан совпадать с порядком
    /// выполнения: номер (`Order`) задаёт хранилище, а физический порядок — дело случая. Чтение
    /// обязано сортировать по номеру, иначе строка дня показала бы упражнения и подходы как
    /// попало. Проверка на данных, вставленных нарочно вразнобой: при обычной записи порядок
    /// строк совпадает с номером, и проверка прошла бы вхолостую.
    ///
    /// Все четыре пути чтения обязаны вести себя одинаково: журнал берёт день и последние дни
    /// разными запросами, и разный порядок в них выглядел бы как «иногда список перепутан».
    /// </remarks>
    [Fact]
    public async Task Чтение_ПорядокУпражненийИПодходов_ПоНомеру()
    {
        using var database = new TemporaryDatabase();
        var squat = await AddExerciseAsync(database, "Приседание");
        var bench = await AddExerciseAsync(database, "Жим");
        var plan = await AddPlanAsync(database, "Ноги", squat, bench);

        var date = new DateOnly(2026, 10, 5);

        // Запись вставляется мимо репозитория: он перенумеровывает строки по порядку, а
        // нужен физический порядок, не совпадающий с номером.
        using (var context = database.Factory.CreateDbContext())
        {
            var session = new TrainingSession { Date = date, PlanId = plan.Id, PlanName = plan.Name };

            context.TrainingSessions.Add(session);

            await context.SaveChangesAsync();

            var first = new ExerciseEntry { ExerciseId = squat.Id, ExerciseName = squat.Name, Order = 2 };
            var second = new ExerciseEntry { ExerciseId = bench.Id, ExerciseName = bench.Name, Order = 1 };

            // Строки связи вставляются вразнобой с номерами.
            session.Exercises.Add(first);
            session.Exercises.Add(second);

            await context.SaveChangesAsync();

            foreach (var set in new[]
            {
                new TrainingSet { ExerciseEntryId = first.Id, Order = 3, Repetitions = 12, Weight = 50m },
                new TrainingSet { ExerciseEntryId = first.Id, Order = 1, Repetitions = 10, Weight = 40m },
                new TrainingSet { ExerciseEntryId = first.Id, Order = 2, Repetitions = 11, Weight = 45m },
            })
            {
                context.TrainingSets.Add(set);
            }

            await context.SaveChangesAsync();

            // Порядок строк в базе — по вставке, и он по замыслу не совпадает с номером:
            // без этой проверки тест незаметно стал бы пустым.
            Assert.Equal(
                ["Приседание", "Жим"],
                context.ExerciseEntries
                    .OrderBy(entry => entry.Id)
                    .Select(entry => entry.ExerciseName));
        }

        var byDate = await database.SessionRepository.GetByDateAsync(date);
        var latest = Assert.Single(await database.SessionRepository.GetLatestAsync(5));
        var byPeriod = Assert.Single(await database.SessionRepository.GetAsync(date, date));
        var previous = await database.SessionRepository.GetPreviousByPlanAsync(plan.Id, date.AddDays(1));

        foreach (var session in new[] { byDate, latest, byPeriod, previous })
        {
            Assert.NotNull(session);

            // Порядок как пришёл, без сортировки: сортировка скрыла бы сам дефект.
            Assert.Equal([1, 2], session!.Exercises.Select(entry => entry.Order));
            Assert.Equal([1, 2, 3], session.Exercises.Single(entry => entry.ExerciseName == "Приседание").Sets.Select(set => set.Order));

            // По номеру: «Жим» — первый, хотя в базу он вставлен вторым.
            Assert.Equal(["Жим", "Приседание"], session.Exercises.Select(entry => entry.ExerciseName));
        }
    }

    private static async Task<Exercise> AddExerciseAsync(TemporaryDatabase database, string name)
    {
        var exercise = new Exercise { Name = name };
        await database.Repository.AddAsync(exercise);

        return exercise;
    }

    private static async Task<TrainingPlan> AddPlanAsync(
        TemporaryDatabase database,
        string name,
        params Exercise[] exercises)
    {
        var plan = new TrainingPlan { Name = name };

        foreach (var exercise in exercises)
        {
            plan.AddExercise(exercise);
        }

        await database.PlanRepository.AddAsync(plan);

        return plan;
    }

    private static async Task<TrainingSession> AddSessionAsync(TemporaryDatabase database, DateOnly date)
    {
        var session = new TrainingSession { Date = date, PlanName = "День" };

        await database.SessionRepository.AddAsync(session);

        return session;
    }

    private static async Task AddSessionWithSetsAsync(
        TemporaryDatabase database,
        DateOnly date,
        TrainingPlan plan,
        int repetitions,
        decimal weight)
    {
        var session = new TrainingSession { Date = date, PlanId = plan.Id, PlanName = plan.Name };

        session.AddExercise(plan.Exercises[0]).AddSet(repetitions, weight);

        await database.SessionRepository.AddAsync(session);
    }
}