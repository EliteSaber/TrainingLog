using TrainingLog.Core.Models;
using TrainingLog.Core.Repositories;
using TrainingLog.ViewModels;

namespace TrainingLog.Tests;

/// <summary>Окно правки упражнения: родитель прямого наследования, добавление наследника.</summary>
public sealed class EditExerciseInheritanceViewModelTests
{
    [Fact]
    public async Task Родитель_ВыставляетсяИСнимается()
    {
        using var database = new TemporaryDatabase();
        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);
        var exercise = new Exercise { Name = "Жим лёжа" };
        await database.Repository.AddAsync(exercise);

        var viewModel = new EditExerciseViewModel(exercise, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        // первый пункт — «нет».
        Assert.Null(viewModel.SelectedParent);
        Assert.Contains(viewModel.ParentOptions, option => option == null);

        viewModel.SelectedParent = viewModel.ParentOptions.Single(option => option != null && option.Id == parent.Id);

        // изменение только родителя, без переименования, допустимо.
        Assert.True(viewModel.AcceptCommand.CanExecute(null));

        await viewModel.AcceptCommand.ExecuteAsync(null);

        Assert.True(viewModel.Accepted);
        Assert.Equal(parent.Id, exercise.ParentExerciseId);

        // снять родителя обратно на «нет».
        var again = new EditExerciseViewModel(exercise, database.Repository);
        await again.InitializeCommand.ExecuteAsync(null);
        Assert.Equal(parent.Id, again.SelectedParent?.Id);

        again.SelectedParent = null;
        await again.AcceptCommand.ExecuteAsync(null);

        Assert.Null(exercise.ParentExerciseId);
    }

    [Fact]
    public async Task Родитель_СебяИЦиклНеПредлагается()
    {
        using var database = new TemporaryDatabase();
        var ex1 = new Exercise { Name = "упр1" };
        await database.Repository.AddAsync(ex1);
        var ex2 = new Exercise { Name = "упр2", ParentExerciseId = ex1.Id };
        await database.Repository.AddAsync(ex2);

        // редактируем упр1: упр2 — наследник упр1, выбор упр2 замкнул бы цикл; упр1 себя не вариант.
        var viewModel = new EditExerciseViewModel(ex1, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.DoesNotContain(viewModel.ParentOptions, option => option != null && option.Id == ex1.Id);
        Assert.DoesNotContain(viewModel.ParentOptions, option => option != null && option.Id == ex2.Id);
    }

    [Fact]
    public async Task Новое_УпражнениеНаследник_ДобавляетсяСРодителем()
    {
        using var database = new TemporaryDatabase();
        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);

        // новое упражнение‑наследник: без идентификатора, родитель предустановлен.
        var fresh = new Exercise { ParentExerciseId = parent.Id };
        var viewModel = new EditExerciseViewModel(fresh, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsNew);
        Assert.Equal(parent.Id, viewModel.SelectedParent?.Id);

        viewModel.Name = "Жим лёжа";

        // родитель предустановлен, поэтому перемена родителя не требуется.
        Assert.True(viewModel.AcceptCommand.CanExecute(null));

        await viewModel.AcceptCommand.ExecuteAsync(null);

        Assert.True(viewModel.Accepted);

        var all = await database.Repository.GetAllAsync();
        var created = all.Single(e => e.Name == "Жим лёжа");
        Assert.Equal(parent.Id, created.ParentExerciseId);
    }

    [Fact]
    public async Task ПереименованиеНеСбрасываетРодителяВОкне()
    {
        using var database = new TemporaryDatabase();
        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);
        var child = new Exercise { Name = "Жим лёжа", ParentExerciseId = parent.Id };
        await database.Repository.AddAsync(child);

        var viewModel = new EditExerciseViewModel(child, database.Repository);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        // переименование без трогания «Родитель» сохраняет связь.
        viewModel.Name = "Жим лёжа широкий";
        await viewModel.AcceptCommand.ExecuteAsync(null);

        Assert.True(viewModel.Accepted);
        Assert.Equal(parent.Id, child.ParentExerciseId);
    }
}
