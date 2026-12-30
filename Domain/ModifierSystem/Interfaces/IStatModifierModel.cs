using System;

namespace Core.ModifierSystem.Interfaces
{
    /// <summary>
    /// Описывает один модификатор характеристики.
    /// </summary>
    public interface IStatModifierModel<TStat> where TStat : struct, Enum
    {
        /// <summary>
        /// Уникальный идентификатор модификатора.
        /// </summary>
        string Id { get; }

        /// <summary>
        /// Значение модификатора.
        /// </summary>
        float Value { get; }

        /// <summary>
        /// Характеристика, на которую влияет модификатор.
        /// </summary>
        TStat Stat { get; }

        /// <summary>
        /// Способ применения значения модификатора.
        /// </summary>
        ModifierOperation Operation { get; }

        /// <summary>
        /// Категория источника модификатора.
        /// </summary>
        ModifierSource Source { get; }

        /// <summary>
        /// Идентификатор конкретного источника внутри категории. Может отсутствовать.
        /// </summary>
        string SourceId { get; }
    }
}
