using System;
using System.Collections.Generic;

namespace Core.EffectSystem.Interfaces
{
    /// <summary>Предоставляет идентификаторы истёкших эффектов по результатам уменьшения сроков.</summary>
    public interface IEffectSystemWithExpiry : IEffectSystem
    {
        /// <summary>
        /// Уменьшает сроки выбранных эффектов и удаляет истёкшие. Без фильтра уменьшает сроки всех эффектов цели.
        /// </summary>
        /// <returns>Список идентификаторов эффектов, истёкших в этом вызове. Может быть пустым.</returns>
        IReadOnlyList<string> AdvanceDurationsAndGetExpiredIds(Guid targetId, Predicate<EffectState> shouldAdvance = null);
    }
}
