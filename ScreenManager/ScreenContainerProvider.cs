using Zenject;

namespace Core.ScreenManager
{
    public class ScreenContainerProvider
    {
        public ScreensContainer CurrentContainer { get; private set; }
        public IInstantiator Instantiator { get; private set; }

        internal void RegisterContainer(ScreensContainer container, IInstantiator instantiator)
        {
            CurrentContainer = container;
            Instantiator = instantiator;
        }

        internal void UnregisterContainer(ScreensContainer container)
        {
            if (CurrentContainer == container)
            {
                CurrentContainer = null;
                Instantiator = null;
            }
        }
    }
}
