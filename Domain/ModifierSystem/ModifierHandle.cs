namespace Core.ModifierSystem
{
    public readonly struct ModifierHandle
    {
        public static ModifierHandle Invalid { get; } = new(string.Empty, string.Empty, ModifierSource.None, false);

        public string EntityId { get; }
        public string ModifierId { get; }
        public ModifierSource Source { get; }
        public bool IsValid { get; }

        public ModifierHandle(string entityId, string modifierId, ModifierSource source, bool isValid = true)
        {
            EntityId = entityId;
            ModifierId = modifierId;
            Source = source;
            IsValid = isValid;
        }
    }
}
