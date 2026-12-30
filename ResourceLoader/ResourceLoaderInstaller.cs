using Zenject;

namespace Core.ResourceLoader
{
    public class ResourceLoaderInstaller : Installer<ResourceLoaderInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<ResourcesLoadService>().AsSingle();
        }
    }
}
