using TrainingLog.Core.Models;
using TrainingLog.ViewModels;

namespace TrainingLog.Tests;

/// <summary>
/// «Создать наследника» в справочнике: после записи список перечитывается, новый упражнение
/// появляется в видимом списке. Регрессия: раньше перестраивалась только видимая часть из
/// устаревшего <c>_all</c>, и добавленное упражнение не показывалось.
/// </summary>
public sealed class ExercisesViewModelInheritanceTests
{
    [Fact]
    public async Task СоздатьНаследника_ПослеДобавления_СписокПеречитывается()
    {
        using var database = new TemporaryDatabase();
        var windowService = new FakeWindowService();

        var parent = new Exercise { Name = "Жим" };
        await database.Repository.AddAsync(parent);

        var viewModel = new ExercisesViewModel(database.Repository, windowService);
        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.DoesNotContain(viewModel.Visible, exercise => exercise.Name == "Жим лёжа");

        // «Создать наследника» открывает окно добавления с предустановленным родителем.
        viewModel.AddInheritedCommand.Execute(parent);

        var transient = windowService.EditedExercise;
        Assert.NotNull(transient);
        Assert.Equal(parent.Id, transient.ParentExerciseId);

        // имитация «Добавить» в окне правки: записать наследника и поднять onSaved.
        await database.Repository.AddAsync(new Exercise { Name = "Жим лёжа", ParentExerciseId = parent.Id });

        var onSaved = windowService.ExerciseSaved;
        Assert.NotNull(onSaved);
        await onSaved();

        var added = viewModel.Visible.Single(exercise => exercise.Name == "Жим лёжа");
        Assert.Equal(parent.Id, added.ParentExerciseId);
    }
}
