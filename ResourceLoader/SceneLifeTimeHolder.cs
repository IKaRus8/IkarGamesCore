using Core.ResourceLoader.Interfaces;

namespace Core.ResourceLoader
{
    public static class SceneLifeTimeHolder
    {
        public static ILifetime ProjectLifeTime { get; set; }
        public static ILifetime SceneLifeTime { get; private set; }

        public static void SetSceneLifeTime(ILifetime lifetime)
        {
            SceneLifeTime?.Dispose();

            SceneLifeTime = lifetime;
        }
    }
}