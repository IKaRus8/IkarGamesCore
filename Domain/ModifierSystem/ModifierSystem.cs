using System;
using System.Collections.Generic;
using Core.ModifierSystem.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.ModifierSystem
{
    public class ModifierSystem<TStat> : IModifierSystem<TStat> where TStat : struct, Enum
    {
        private readonly Dictionary<string, ModifierController<TStat>> _modifierControllers;
        private readonly StatModifierCalculator<TStat> _calculator;

        private event Action<StatModifierChanged<TStat>> Changed;

        public ModifierSystem(Func<TStat, bool> isPercentStat)
        {
            _modifierControllers = new Dictionary<string, ModifierController<TStat>>();
            _calculator = new StatModifierCalculator<TStat>(isPercentStat);
        }

        /// <inheritdoc />
        public IDisposable SubscribeChanged(Action<StatModifierChanged<TStat>> handler) =>
            new ChangeSubscription(this, handler ?? throw new ArgumentNullException(nameof(handler)));

        public ModifierHandle AddModifier(string entityId, IStatModifierModel<TStat> modifier)
        {
            if (!ValidateEntityId(entityId, nameof(AddModifier)) ||
                !ValidateModifier(modifier, nameof(AddModifier)))
            {
                return ModifierHandle.Invalid;
            }

            var controller = GetOrCreateController(entityId);

            if (!controller.AddModifier(modifier))
            {
                CustomLogger.LogWarning($"Modifier {modifier.Id} already exists for {entityId}.", this);
                return ModifierHandle.Invalid;
            }

            CustomLogger.Log($"Added modifier {modifier.Id} to {entityId}.", this);
            PublishChanged(entityId, modifier, ModifierChangeType.Added);

            return new ModifierHandle(entityId, modifier.Id, modifier.Source);
        }

        public bool RemoveModifier(string entityId, string modifierId)
        {
            if (!ValidateEntityId(entityId, nameof(RemoveModifier)) ||
                !ValidateModifierId(modifierId, nameof(RemoveModifier)))
            {
                return false;
            }

            if (_modifierControllers.TryGetValue(entityId, out var controller))
            {
                if (controller.RemoveModifier(modifierId, out var modifier))
                {
                    CustomLogger.Log($"Removed modifier {modifierId} from {entityId}.", this);
                    PublishChanged(entityId, modifier, ModifierChangeType.Removed);
                    return true;
                }

                CustomLogger.LogWarning($"Modifier {modifierId} was not found for {entityId}.", this);
                return false;
            }

            CustomLogger.LogWarning($"Modifier controller for {entityId} was not found while removing {modifierId}.", this);
            return false;
        }

        public int RemoveModifiersBySource(string entityId, ModifierSource source)
        {
            if (!ValidateEntityId(entityId, nameof(RemoveModifiersBySource)))
            {
                return 0;
            }

            if (!_modifierControllers.TryGetValue(entityId, out var controller))
            {
                CustomLogger.LogWarning($"Modifier controller for {entityId} was not found while removing {source} modifiers.", this);
                return 0;
            }

            var removedModifiers = new List<IStatModifierModel<TStat>>();
            var removedCount = controller.RemoveModifiersBySource(source, removedModifiers);

            foreach (var modifier in removedModifiers)
            {
                PublishChanged(entityId, modifier, ModifierChangeType.Removed);
            }

            if (removedCount > 0)
            {
                CustomLogger.Log($"Removed {removedCount} {source} modifiers from {entityId}.", this);
            }
            else
            {
                CustomLogger.LogWarning($"No {source} modifiers were found for {entityId}.", this);
            }

            return removedCount;
        }

        public bool HasModifier(string entityId, string modifierId)
        {
            return !string.IsNullOrWhiteSpace(entityId) &&
                   !string.IsNullOrWhiteSpace(modifierId) &&
                   _modifierControllers.TryGetValue(entityId, out var controller) &&
                   controller.HasModifier(modifierId);
        }

        public float Calculate(string entityId, TStat stat, float baseValue)
        {
            if (string.IsNullOrWhiteSpace(entityId) ||
                !_modifierControllers.TryGetValue(entityId, out var controller))
            {
                return baseValue;
            }

            return _calculator.Calculate(baseValue, stat, controller.Modifiers);
        }

        public IReadOnlyList<StatModifierModel<TStat>> GetContributions(string entityId, TStat stat)
        {
            if (string.IsNullOrWhiteSpace(entityId) ||
                !_modifierControllers.TryGetValue(entityId, out var controller))
            {
                return Array.Empty<StatModifierModel<TStat>>();
            }

            var contributions = new List<StatModifierModel<TStat>>();
            foreach (var modifier in controller.Modifiers)
            {
                if (!EqualityComparer<TStat>.Default.Equals(modifier.Stat, stat))
                {
                    continue;
                }

                contributions.Add(modifier as StatModifierModel<TStat> ?? new StatModifierModel<TStat>(
                    modifier.Id, modifier.Value, modifier.Stat, modifier.Operation, modifier.Source, modifier.SourceId));
            }

            return contributions.AsReadOnly();
        }

        public bool ClearModifiers(string entityId)
        {
            if (!ValidateEntityId(entityId, nameof(ClearModifiers)))
            {
                return false;
            }

            if (!_modifierControllers.TryGetValue(entityId, out var controller))
            {
                return false;
            }

            var removedModifiers = new List<IStatModifierModel<TStat>>(controller.Modifiers);

            _modifierControllers.Remove(entityId);

            foreach (var modifier in removedModifiers)
            {
                PublishChanged(entityId, modifier, ModifierChangeType.Cleared);
            }

            CustomLogger.Log($"Cleared {removedModifiers.Count} modifiers from {entityId}.", this);
            return true;
        }

        private ModifierController<TStat> GetOrCreateController(string entityId)
        {
            if (!_modifierControllers.TryGetValue(entityId, out var controller))
            {
                controller = new ModifierController<TStat>(entityId);

                _modifierControllers[entityId] = controller;

                CustomLogger.Log($"Created modifier storage for {entityId}.", this);
            }

            return controller;
        }

        private void PublishChanged(string entityId, IStatModifierModel<TStat> modifier, ModifierChangeType changeType)
        {
            Changed?.Invoke(new StatModifierChanged<TStat>(
                entityId,
                modifier.Id,
                modifier.Stat,
                modifier.Source,
                changeType));
        }

        private sealed class ChangeSubscription : IDisposable
        {
            private ModifierSystem<TStat> _owner;
            private Action<StatModifierChanged<TStat>> _handler;

            public ChangeSubscription(ModifierSystem<TStat> owner, Action<StatModifierChanged<TStat>> handler)
            {
                _owner = owner;
                _handler = handler;
                _owner.Changed += Notify;
            }

            private void Notify(StatModifierChanged<TStat> change) => _handler?.Invoke(change);

            public void Dispose()
            {
                if (_owner == null)
                    return;

                _handler = null;
                _owner.Changed -= Notify;
                _owner = null;
            }
        }

        private static bool ValidateEntityId(string entityId, string operation)
        {
            if (!string.IsNullOrWhiteSpace(entityId))
            {
                return true;
            }

            CustomLogger.LogWarning($"ModifierSystem.{operation} ignored: entityId is null or empty.");
            return false;
        }

        private static bool ValidateModifierId(string modifierId, string operation)
        {
            if (!string.IsNullOrWhiteSpace(modifierId))
            {
                return true;
            }

            CustomLogger.LogWarning($"ModifierSystem.{operation} ignored: modifierId is null or empty.");
            return false;
        }

        private static bool ValidateModifier(IStatModifierModel<TStat> modifier, string operation)
        {
            if (modifier == null)
            {
                CustomLogger.LogWarning($"ModifierSystem.{operation} ignored: modifier is null.");
                return false;
            }

            if (!string.IsNullOrWhiteSpace(modifier.Id))
            {
                return true;
            }

            CustomLogger.LogWarning($"ModifierSystem.{operation} ignored: modifier id is null or empty.");
            return false;
        }
    }
}
