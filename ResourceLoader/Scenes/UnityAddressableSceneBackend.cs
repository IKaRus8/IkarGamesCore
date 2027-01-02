using System;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace Core.ResourceLoader.Scenes
{
    internal sealed class UnityAddressableSceneBackend : AddressableSceneLoader.IBackend
    {
        public async UniTask<AddressableSceneLoader.ILoadedScene> LoadAsync(string address)
        {
            var load = Addressables.LoadSceneAsync(address, LoadSceneMode.Additive,
                SceneReleaseMode.OnlyReleaseSceneOnHandleRelease, activateOnLoad: true);
            try
            {
                var scene = (await load.ToUniTask()).Scene;
                return new LoadedScene(address, scene, load);
            }
            catch
            {
                if (load.IsValid())
                    Addressables.Release(load);

                throw;
            }
        }

        private sealed class LoadedScene : AddressableSceneLoader.ILoadedScene
        {
            private readonly string _address;
            private readonly Scene _scene;
            private AsyncOperationHandle<SceneInstance> _load;

            public LoadedScene(string address, Scene scene, AsyncOperationHandle<SceneInstance> load)
            {
                _address = address;
                _scene = scene;
                _load = load;
            }

            public bool IsLoaded => _scene.IsValid() && _scene.isLoaded;

            public bool SetActive() => SceneManager.SetActiveScene(_scene);

            public async UniTask UnloadAsync()
            {
                if (IsLoaded)
                {
                    // Addressables 4.2 может списать ссылку загрузки, даже если Unity отказала в выгрузке.
                    var unloadScene = SceneManager.UnloadSceneAsync(_scene);
                    if (unloadScene != null)
                        await unloadScene.ToUniTask();

                    if (IsLoaded)
                        throw new InvalidOperationException($"Could not unload scene '{_address}'.");
                }

                if (!_load.IsValid())
                    return;

                // Теперь Addressables освобождает ссылку загрузки и обновляет диагностику сцены.
                var release = Addressables.UnloadSceneAsync(_load, autoReleaseHandle: false);
                try
                {
                    await release.ToUniTask();
                    _load = default;
                }
                finally
                {
                    if (release.IsValid())
                        Addressables.Release(release);
                }
            }
        }
    }
}
