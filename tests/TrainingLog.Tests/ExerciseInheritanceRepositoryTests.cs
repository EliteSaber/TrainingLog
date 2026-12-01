using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;

namespace TrainingLog.Tests;

/// <summary>Прямое наследование упражнения в репозитории: родитель, проверки, удаление.</summary>
public sealed class ExerciseInheritanceRepositoryTests
{
    [Fact]
    public async Task Добавление_СРодителем_СохраняетСвязь()
    {
        using var database = new TemporaryDatabase();
        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);

        var child = new Exercise { Name = "Жим лёжа", ParentExerciseId = parent.Id };
        var outcome = await database.Repository.AddAsync(child);

        Assert.Equal(AddExerciseOutcome.Added, outcome);

        var all = await database.Repository.GetAllAsync();
        Assert.Equal(parent.Id, all.Single(e => e.Id == child.Id).ParentExerciseId);
    }

    [Fact]
    public async Task СамоссылкаОтклоняется()
    {
        using var database = new TemporaryDatabase();
        var exercise = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(exercise);

        var outcome = await database.Repository.UpdateAsync(
            new Exercise { Id = exercise.Id, Name = "Жим", ParentExerciseId = exercise.Id });

        Assert.Equal(UpdateExerciseOutcome.InvalidParent, outcome);
    }

    [Fact]
    public async Task НесуществующийРодительОтклоняется()
    {
        using var database = new TemporaryDatabase();

        var addOutcome = await database.Repository.AddAsync(new Exercise { Name = "Жим", ParentExerciseId = 4242 });
        Assert.Equal(AddExerciseOutcome.ParentNotFound, addOutcome);

        var exercise = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(exercise);

        var updateOutcome = await database.Repository.UpdateAsync(
            new Exercise { Id = exercise.Id, Name = "Жим", ParentExerciseId = 4242 });
        Assert.Equal(UpdateExerciseOutcome.ParentNotFound, updateOutcome);
    }

    [Fact]
    public async Task НеположительныйИдентификаторРодителяОтклоняется()
    {
        using var database = new TemporaryDatabase();

        var outcome = await database.Repository.AddAsync(new Exercise { Name = "Жим", ParentExerciseId = -1 });

        Assert.Equal(AddExerciseOutcome.InvalidParent, outcome);
    }

    [Fact]
    public async Task ЦепочкаРазрешена_НоБезТранзитивности()
    {
        using var database = new TemporaryDatabase();
        var ex1 = new Exercise { Name = "упр1" };
        await database.Repository.AddAsync(ex1);
        var ex2 = new Exercise { Name = "упр2", ParentExerciseId = ex1.Id };
        await database.Repository.AddAsync(ex2);
        var ex3 = new Exercise { Name = "упр3", ParentExerciseId = ex2.Id };
        var outcome = await database.Repository.AddAsync(ex3);

        // цепочка упр1-упр2-упр3 законна; за цикл само по себе не считается.
        Assert.Equal(AddExerciseOutcome.Added, outcome);

        var all = await database.Repository.GetAllAsync();
        Assert.Equal(ex1.Id, all.Single(e => e.Id == ex2.Id).ParentExerciseId);
        Assert.Equal(ex2.Id, all.Single(e => e.Id == ex3.Id).ParentExerciseId);
    }

    [Fact]
    public async Task ЦиклОтклоняется()
    {
        using var database = new TemporaryDatabase();
        var ex1 = new Exercise { Name = "упр1" };
        await database.Repository.AddAsync(ex1);
        var ex2 = new Exercise { Name = "упр2", ParentExerciseId = ex1.Id };
        await database.Repository.AddAsync(ex2);

        // ex1 -> ex2 уже; ex2 -> ex1 замкнул бы цикл.
        var outcome = await database.Repository.UpdateAsync(
            new Exercise { Id = ex1.Id, Name = "упр1", ParentExerciseId = ex2.Id });

        Assert.Equal(UpdateExerciseOutcome.InvalidParent, outcome);
    }

    [Fact]
    public async Task ПереименованиеНеСбрасываетРодителя()
    {
        using var database = new TemporaryDatabase();
        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);
        var child = new Exercise { Name = "Жим лёжа", ParentExerciseId = parent.Id };
        await database.Repository.AddAsync(child);

        var outcome = await database.Repository.UpdateAsync(
            new Exercise { Id = child.Id, Name = "Жим лёжа широкий", ParentExerciseId = parent.Id });

        Assert.Equal(UpdateExerciseOutcome.Updated, outcome);
        var stored = (await database.Repository.GetAllAsync()).Single(e => e.Id == child.Id);
        Assert.Equal(parent.Id, stored.ParentExerciseId);
    }

    [Fact]
    public async Task МинимальныйОбъектОбнуляетРодителя_ПолнаяЗамена()
    {
        using var database = new TemporaryDatabase();
        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);
        var child = new Exercise { Name = "Жим лёжа", ParentExerciseId = parent.Id };
        await database.Repository.AddAsync(child);

        // обновление без указания родителя очищает связь — так же, как пустой состав чистит план.
        var outcome = await database.Repository.UpdateAsync(new Exercise { Id = child.Id, Name = "Жим лёжа" });

        Assert.Equal(UpdateExerciseOutcome.Updated, outcome);
        var stored = (await database.Repository.GetAllAsync()).Single(e => e.Id == child.Id);
        Assert.Null(stored.ParentExerciseId);
    }

    [Fact]
    public async Task УдалениеРодителяОбнуляетСвязьНаследникЖивёт()
    {
        using var database = new TemporaryDatabase();
        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);
        var child = new Exercise { Name = "Жим лёжа", ParentExerciseId = parent.Id };
        await database.Repository.AddAsync(child);

        Assert.True(await database.Repository.DeleteAsync(parent.Id));

        var stored = (await database.Repository.GetAllAsync()).Single(e => e.Id == child.Id);
        Assert.Null(stored.ParentExerciseId);
    }
}
