namespace TrainingLog.Core.Repositories;

/// <summary>Результат добавления упражнения в справочник.</summary>
public enum AddExerciseOutcome
{
    /// <summary>Идентификатор присвоен.</summary>
    Added,

    /// <summary>Название пустое либо из одних пробелов.</summary>
    NameIsEmpty,

    /// <summary>Сравнение с уже существующими регистронезависимое.</summary>
    DuplicateName,

    /// <summary>Родительского упражнения с указанным идентификатором в справочнике нет.</summary>
    ParentNotFound,

    /// <summary>Родитель негоден: самоссылка, неположительный идентификатор или цикл наследования.</summary>
    InvalidParent
}
