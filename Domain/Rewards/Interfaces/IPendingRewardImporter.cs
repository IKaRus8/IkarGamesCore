using Core.Inventory.Interfaces;
using Core.Saves.Interfaces;

namespace Core.Rewards.Interfaces
{
    /// <summary>Импортирует отложенные награды из прежнего формата проекта.</summary>
    public interface IPendingRewardImporter
    {
        /// <summary>Восстанавливает записи до первого использования сервиса отложенных наград.</summary>
        void Import(IInventory inventory, ISaveService saves);
    }
}
