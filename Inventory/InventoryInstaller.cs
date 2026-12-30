using Zenject;

namespace Core.Inventory
{
    public class InventoryInstaller : Installer<InventoryInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<Inventory>().AsSingle();
        }
    }
}
