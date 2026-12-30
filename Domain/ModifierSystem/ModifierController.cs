using System;
using System.Collections.Generic;
using System.Linq;
using Core.ModifierSystem.Interfaces;

namespace Core.ModifierSystem
{
    internal class ModifierController<TStat> where TStat : struct, Enum
    {
        private readonly Dictionary<string, IStatModifierModel<TStat>> _modifiers;

        public string EntityId { get; }
        public IEnumerable<IStatModifierModel<TStat>> Modifiers => _modifiers.Values;

        public ModifierController(string entityId)
        {
            _modifiers = new Dictionary<string, IStatModifierModel<TStat>>();
            EntityId = entityId;
        }

        public bool AddModifier(IStatModifierModel<TStat> modifier)
        {
            if (_modifiers.ContainsKey(modifier.Id))
            {
                return false;
            }

            _modifiers.Add(modifier.Id, modifier);
            return true;
        }

        public bool RemoveModifier(string modifierId, out IStatModifierModel<TStat> modifier)
        {
            if (!_modifiers.TryGetValue(modifierId, out modifier))
            {
                return false;
            }

            _modifiers.Remove(modifierId);
            return true;
        }

        public int RemoveModifiersBySource(ModifierSource source, List<IStatModifierModel<TStat>> removedModifiers)
        {
            var modifiersToRemove = _modifiers.Values
                .Where(modifier => modifier.Source == source)
                .ToList();

            foreach (var modifier in modifiersToRemove)
            {
                _modifiers.Remove(modifier.Id);
                removedModifiers.Add(modifier);
            }

            return modifiersToRemove.Count;
        }

        public bool HasModifier(string modifierId)
        {
            return _modifiers.ContainsKey(modifierId);
        }
    }
}
