using TrainingLog.Core.Models;

namespace TrainingLog.Core;

/// <summary>
/// Сопоставление упражнения с записанным в журнале упражнением для подтягивания значений
/// в окне дня.
/// </summary>
/// <remarks>
/// Прямое наследование, ровно один уровень, без транзитивности. Запись <c>H</c> совпадает
/// с текущим упражнением <c>X</c>, если <c>H.ExerciseId == X.Id</c>, либо <c>X</c> — прямой
/// наследник записанного (<c>X.ParentExerciseId == H.ExerciseId</c>), либо записанное —
/// прямой наследник <c>X</c> (<c>H.Exercise.ParentExerciseId == X.Id</c>). Запись об удалённом
/// из справочника упражнении (<c>ExerciseId == null</c>) совпадений не даёт; родитель записанного
/// доступен только если навигация <see cref="ExerciseEntry.Exercise"/> подгружена.
/// </remarks>
public static class ExerciseMatching
{
    /// <summary>Совпадает ли запись журнала с упражнением.</summary>
    public static bool Matches(Exercise current, ExerciseEntry recorded)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(recorded);

        return Matches(current, recorded.ExerciseId, recorded.Exercise?.ParentExerciseId);
    }

    /// <summary>
    /// Совпадает ли упражнение с записанным идентификатором. <paramref name="recordedParentExerciseId"/>
    /// — родитель записанного упражнения в справочнике (<c>null</c>, если нет или неизвестен).
    /// </summary>
    public static bool Matches(Exercise current, int? recordedExerciseId, int? recordedParentExerciseId)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (current.Id <= 0 || recordedExerciseId is not { } recordedId || recordedId <= 0)
        {
            return false;
        }

        if (recordedId == current.Id)
        {
            return true;
        }

        if (current.ParentExerciseId is { } parentId && parentId > 0 && parentId == recordedId)
        {
            return true;
        }

        if (recordedParentExerciseId is { } recordedParent && recordedParent > 0 && recordedParent == current.Id)
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Находит запись журнала для упражнения. Точное совпадение по идентификатору имеет
    /// приоритет над родственным; внутри каждой группы сохраняется порядок коллекции.
    /// </summary>
    public static ExerciseEntry? FindMatching(Exercise current, IEnumerable<ExerciseEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(entries);

        var list = entries as IList<ExerciseEntry> ?? entries.ToList();

        if (current.Id > 0)
        {
            foreach (var entry in list)
            {
                if (entry.ExerciseId == current.Id)
                {
                    return entry;
                }
            }
        }

        foreach (var entry in list)
        {
            if (Matches(current, entry))
            {
                return entry;
            }
        }

        return null;
    }
}
