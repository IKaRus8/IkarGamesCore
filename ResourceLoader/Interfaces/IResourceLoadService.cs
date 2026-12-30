using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Core.ResourceLoader.Interfaces
{
    /// <summary>
    /// Загружает Addressables-ресурсы и связывает их с временем жизни.
    /// </summary>
    public interface IResourceLoadService
    {
        /// <summary>
        /// Загружает ресурс по ссылке Addressables.
        /// </summary>
        /// <exception cref="System.OperationCanceledException">Владелец завершился до или во время загрузки.</exception>
        public UniTask<T> LoadAsync<T>(AssetReference assetReference, ILifetime lifetime);

        /// <summary>
        /// Загружает ресурс по строковому ключу Addressables.
        /// </summary>
        /// <exception cref="System.OperationCanceledException">Владелец завершился до или во время загрузки.</exception>
        public UniTask<T> LoadAsync<T>(string key, ILifetime lifetime);

        /// <summary>
        /// Загружает GameObject по ссылке Addressables и возвращает его компонент.
        /// </summary>
        public UniTask<T> LoadWithComponentAsync<T>(AssetReference assetReference, ILifetime lifetime) where T : Component;

        /// <summary>
        /// Загружает GameObject по строковому ключу Addressables и возвращает его компонент.
        /// </summary>
        public UniTask<T> LoadWithComponentAsync<T>(string key, ILifetime lifetime) where T : Component;

        /// <summary>
        /// Загружает ресурс по ключу и сразу освобождает связанный handle.
        /// </summary>
        public UniTask<T> LoadAndReleaseAsync<T>(string key);

        /// <summary>
        /// Загружает ресурс по ссылке и сразу освобождает связанный handle.
        /// </summary>
        public UniTask<T> LoadAndReleaseAsync<T>(AssetReference assetReference);
    }
}
