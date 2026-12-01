using TrainingLog.Core;
using TrainingLog.Core.Models;

namespace TrainingLog.Tests;

/// <summary>
/// Сопоставление упражнения с записанным в журнале: точное, прямое наследование в обе стороны,
/// один уровень, без транзитивности, приоритет точного.
/// </summary>
public sealed class ExerciseMatchingTests
{
    [Fact]
    public void ТочноеСовпадение()
    {
        var current = new Exercise { Id = 5 };

        Assert.True(ExerciseMatching.Matches(current, recordedExerciseId: 5, recordedParentExerciseId: null));
    }

    [Fact]
    public void НаследникТянетРодителя()
    {
        var child = new Exercise { Id = 3, ParentExerciseId = 1 };

        Assert.True(ExerciseMatching.Matches(child, recordedExerciseId: 1, recordedParentExerciseId: null));
    }

    [Fact]
    public void РодительТянетНаследника()
    {
        var parent = new Exercise { Id = 1 };

        Assert.True(ExerciseMatching.Matches(parent, recordedExerciseId: 3, recordedParentExerciseId: 1));
    }

    [Fact]
    public void БезТранзитивности_Упр3НеВидитУпр1()
    {
        // упр1 -> упр2 -> упр3: для упр3 родитель только упр2; запись упр1 совпадений не даёт.
        var ex3 = new Exercise { Id = 3, ParentExerciseId = 2 };

        Assert.False(ExerciseMatching.Matches(ex3, recordedExerciseId: 1, recordedParentExerciseId: null));
    }

    [Fact]
    public void БезТранзитивности_Упр1НеВидитУпр3()
    {
        var ex1 = new Exercise { Id = 1 };

        // записанное упр3 имеет родителем упр2, а не упр1.
        Assert.False(ExerciseMatching.Matches(ex1, recordedExerciseId: 3, recordedParentExerciseId: 2));
    }

    [Fact]
    public void СоседиНаследниковНеСовпадают()
    {
        // два наследника одного родителя не совпадают друг с другом.
        var childA = new Exercise { Id = 2, ParentExerciseId = 1 };

        Assert.False(ExerciseMatching.Matches(childA, recordedExerciseId: 3, recordedParentExerciseId: 1));
    }

    [Fact]
    public void NullИНеположительныеИдентификаторыНеСовпадают()
    {
        var current = new Exercise { Id = 1 };

        Assert.False(ExerciseMatching.Matches(current, recordedExerciseId: null, recordedParentExerciseId: null));
        Assert.False(ExerciseMatching.Matches(current, recordedExerciseId: 0, recordedParentExerciseId: null));
        // неположительный родитель записанного не создаёт родства; точное совпадение это не отменяет.
        Assert.False(ExerciseMatching.Matches(current, recordedExerciseId: 99, recordedParentExerciseId: 0));
    }

    [Fact]
    public void НесохранённоеУпражнениеНеСовпадает()
    {
        var current = new Exercise { Id = 0 };

        Assert.False(ExerciseMatching.Matches(current, recordedExerciseId: 0, recordedParentExerciseId: null));
    }

    [Fact]
    public void FindMatching_ТочноеСовпадениеИмеетПриоритетНадРодственным()
    {
        var current = new Exercise { Id = 1 };
        var kin = Entry(3, parentExerciseId: 1);
        var exact = Entry(1, parentExerciseId: null);

        // родственное стоит первым в коллекции, но точное побеждает.
        var found = ExerciseMatching.FindMatching(current, [kin, exact]);

        Assert.Same(exact, found);
    }

    [Fact]
    public void FindMatching_ПорядокВнутриГруппыСохраняется()
    {
        var current = new Exercise { Id = 1, ParentExerciseId = 7 };
        var firstKin = Entry(7, parentExerciseId: null); // наследник тянет родителя
        var secondKin = Entry(3, parentExerciseId: 1);   // родитель тянет наследника

        var found = ExerciseMatching.FindMatching(current, [firstKin, secondKin]);

        Assert.Same(firstKin, found);
    }

    [Fact]
    public void FindMatching_НичегоНеНашлось_Null()
    {
        var current = new Exercise { Id = 1 };

        Assert.Null(ExerciseMatching.FindMatching(current, [Entry(99, parentExerciseId: null)]));
    }

    private static ExerciseEntry Entry(int exerciseId, int? parentExerciseId) => new()
    {
        ExerciseId = exerciseId,
        Exercise = new Exercise { Id = exerciseId, ParentExerciseId = parentExerciseId },
    };
}
