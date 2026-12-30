using Zenject;

namespace Core.Events
{
    public sealed class EventBusInstaller : Installer<EventBusInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<EventBus>().AsSingle();
        }
    }
}
