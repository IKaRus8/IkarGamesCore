using Zenject;

namespace Core.Saves
{
    public class SavesInstaller : Installer<SavesInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<SaveService>().AsSingle();
        }
    }
}
