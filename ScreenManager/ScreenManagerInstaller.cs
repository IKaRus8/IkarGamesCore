using Zenject;

namespace Core.ScreenManager
{
    public class ScreenManagerInstaller : Installer<ScreenManagerInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<ScreenManager>().AsSingle();
            Container.Bind<ScreenContainerProvider>().AsSingle();
        }
    }
}
