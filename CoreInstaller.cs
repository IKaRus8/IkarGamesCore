using Core.Events;
using Core.ResourceLoader;
using Core.Rewards;
using Core.Saves;
using Core.ScreenManager;
using Zenject;

namespace Core
{
    public class CoreInstaller  : Installer<CoreInstaller>
    {
        public override void InstallBindings()
        {
            EventBusInstaller.Install(Container);
            ResourceLoaderInstaller.Install(Container);
            SavesInstaller.Install(Container);
            Currencies.CurrenciesInstaller.Install(Container);
            Inventory.InventoryInstaller.Install(Container);
            RewardsInstaller.Install(Container);
            ScreenManagerInstaller.Install(Container);
            Purchase.PurchaseInstaller.Install(Container);
        }
    }
}
