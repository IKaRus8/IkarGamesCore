using System;
using System.Collections.Generic;

namespace Core.ModifierSystem.Interfaces
{
    /// <summary>
    /// Хранит модификаторы характеристик сущностей и рассчитывает итоговые значения.
    /// </summary>
    /// <remarks>
    /// Изменения публикуются как <see cref="StatModifierChanged{TStat}"/> с идентификатором сущности и характеристикой.
    /// </remarks>
    public interface IModifierSystem<TStat> where TStat : struct, Enum
    {
        /// <summary>
        /// Добавляет модификатор к сущности.
        /// </summary>
        ModifierHandle AddModifier(string entityId, IStatModifierModel<TStat> modifier);

        /// <summary>
        /// Удаляет модификатор у сущности.
        /// </summary>
        bool RemoveModifier(string entityId, string modifierId);

        /// <summary>
        /// Удаляет все модификаторы сущности от указанного источника.
        /// </summary>
        int RemoveModifiersBySource(string entityId, ModifierSource source);

        /// <summary>
        /// Проверяет наличие модификатора у сущности.
        /// </summary>
        bool HasModifier(string entityId, string modifierId);

        /// <summary>
        /// Рассчитывает значение характеристики с учетом модификаторов сущности.
        /// </summary>
        float Calculate(string entityId, TStat stat, float baseValue);

        /// <summary>
        /// Возвращает неизменяемый снимок действующих вкладов в указанную характеристику.
        /// Значение каждого вклада интерпретируется согласно его операции.
        /// </summary>
        IReadOnlyList<StatModifierModel<TStat>> GetContributions(string entityId, TStat stat);

        /// <summary>
        /// Удаляет все модификаторы сущности.
        /// </summary>
        bool ClearModifiers(string entityId);
    }
}
