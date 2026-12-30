using Zenject;

namespace Core.Rewards
{
    public class RewardsInstaller : Installer<RewardsInstaller>
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesTo<RewardService>().AsSingle();
            Container.BindInterfacesTo<PendingRewardService>().AsSingle();
        }
    }
}
