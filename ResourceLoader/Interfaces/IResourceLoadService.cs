using System;
using System.Threading;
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
        /// Загружает ресурс по ключу, синхронно преобразует его и освобождает загрузку
        /// перед возвратом результата, в том числе при ошибке или отмене.
        /// </summary>
        /// <typeparam name="TAsset">Тип загружаемого ресурса.</typeparam>
        /// <typeparam name="TResult">Тип независимого результата преобразования.</typeparam>
        /// <param name="key">Ключ Addressables.</param>
        /// <param name="convert">
        /// Преобразование на главном потоке Unity. Оно должно полностью материализовать данные
        /// без сохранения ссылок на загруженные Unity-объекты. Живые ресурсы загружайте
        /// через <see cref="LoadAsync{T}(string, ILifetime)"/> со временем жизни владельца.
        /// </param>
        /// <param name="cancellationToken">Отменяет ожидание загрузки до начала преобразования.</param>
        /// <returns>Данные, доступные после выгрузки ресурса.</returns>
        /// <exception cref="OperationCanceledException">Ожидание загрузки отменено.</exception>
        /// <exception cref="ArgumentNullException">Преобразование не задано.</exception>
        /// <exception cref="InvalidOperationException">Преобразование вернуло Unity-объект.</exception>
        public UniTask<TResult> LoadAndConvertAsync<TAsset, TResult>(
            string key, Func<TAsset, TResult> convert, CancellationToken cancellationToken = default);

        /// <summary>
        /// Загружает ресурс по ссылке Addressables, синхронно преобразует его
        /// и освобождает загрузку перед возвратом результата, в том числе при ошибке или отмене.
        /// </summary>
        /// <typeparam name="TAsset">Тип загружаемого ресурса.</typeparam>
        /// <typeparam name="TResult">Тип независимого результата преобразования.</typeparam>
        /// <param name="assetReference">Ссылка Addressables.</param>
        /// <param name="convert">
        /// Преобразование на главном потоке Unity. Оно должно полностью материализовать данные
        /// без сохранения ссылок на загруженные Unity-объекты. Живые ресурсы загружайте
        /// через <see cref="LoadAsync{T}(AssetReference, ILifetime)"/> со временем жизни владельца.
        /// </param>
        /// <param name="cancellationToken">Отменяет ожидание загрузки до начала преобразования.</param>
        /// <returns>Данные, доступные после выгрузки ресурса.</returns>
        /// <exception cref="OperationCanceledException">Ожидание загрузки отменено.</exception>
        /// <exception cref="ArgumentNullException">Преобразование не задано.</exception>
        /// <exception cref="InvalidOperationException">Преобразование вернуло Unity-объект.</exception>
        public UniTask<TResult> LoadAndConvertAsync<TAsset, TResult>(
            AssetReference assetReference, Func<TAsset, TResult> convert, CancellationToken cancellationToken = default);
    }
}
