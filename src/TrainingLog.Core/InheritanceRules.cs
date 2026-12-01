namespace TrainingLog.Core;

/// <summary>
/// Правило прямого наследования, общее для упражнений и планов: у наследника один родитель,
/// у родителя — сколько угодно наследников; без транзитивности; запрещены самоссылка и циклы.
/// </summary>
public static class InheritanceRules
{
    /// <summary>
    /// Создало бы связь «<paramref name="entityId"/> → <paramref name="parentId"/>» цикл?
    /// Самоссылка — частный случай. Обход идёт по цепочке родителей родителя до конца;
    /// уже зацикленные данные не зацикливают обход (множество посещённых).
    /// </summary>
    /// <param name="entityId">Идентификатор наследника; <c>null</c> или <c>0</c> — ещё не сохранён.</param>
    /// <param name="parentId">Идентификатор выбранного родителя.</param>
    /// <param name="parentOf">Родитель записанной сущности по её идентификатору; <c>null</c> — нет.</param>
    public static bool WouldCreateCycle(int? entityId, int parentId, Func<int, int?> parentOf)
    {
        ArgumentNullException.ThrowIfNull(parentOf);

        if (entityId is { } id && id > 0 && parentId == id)
        {
            return true;
        }

        var seen = new HashSet<int>();
        int? current = parentId;

        while (current is { } node)
        {
            if (!seen.Add(node))
            {
                return true;
            }

            if (entityId is { } owner && owner > 0 && node == owner)
            {
                return true;
            }

            current = parentOf(node);
        }

        return false;
    }
}
