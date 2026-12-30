using Zenject;

namespace Core.Currencies
{
    public class CurrenciesInstaller : Installer<CurrenciesInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<CurrenciesController>().AsSingle();
        }
    }
}
