using Zenject;

namespace Core.ScreenManager
{
    /// <summary>Подключает общую навигацию, состояние подложки и регистрацию сценовых контейнеров.</summary>
    public class ScreenManagerInstaller : Installer<ScreenManagerInstaller>
    {
        /// <inheritdoc />
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<ScreenManager>().AsSingle();
        }
    }
}
