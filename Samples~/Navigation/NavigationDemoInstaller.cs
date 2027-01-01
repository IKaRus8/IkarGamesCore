using Core.Events;
using Core.ResourceLoader;
using Core.ScreenManager;
using Zenject;

namespace IkarGames.Samples.Navigation
{
    /// <summary>Регистрирует сервисы, используемые сценой примера.</summary>
    public sealed class NavigationDemoInstaller : MonoInstaller
    {
        /// <inheritdoc />
        public override void InstallBindings()
        {
            EventBusInstaller.Install(Container);
            ResourceLoaderInstaller.Install(Container);
            ScreenManagerInstaller.Install(Container);
        }
    }
}
