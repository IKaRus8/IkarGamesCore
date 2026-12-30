using Zenject;

namespace Core.EffectSystem
{
    public class EffectSystemInstaller : Installer<EffectSystemInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<EffectSystem>().AsSingle();
        }
    }
}
