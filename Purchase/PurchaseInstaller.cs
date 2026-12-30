using Zenject;

namespace Core.Purchase
{
    public class PurchaseInstaller : Installer<PurchaseInstaller>
    {
        public override void InstallBindings()
        {
            Container.Bind<PurchaseCostHandlers>().AsSingle();
            Container.BindInterfacesTo<PurchaseService>().AsSingle();
        }
    }
}
