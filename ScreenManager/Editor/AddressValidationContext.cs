using System;
using System.Collections.Generic;
using System.Linq;
using Core.ScreenManager.Interfaces;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.ScreenManager.Editor
{
    /// <summary>Разрешает строковые ключи Addressables и собирает ошибки с указанием источника.</summary>
    public sealed class AddressValidationContext
    {
        private readonly AddressableAssetSettings _settings;
        private readonly List<string> _errors = new();
        private Dictionary<string, Dictionary<string, AddressableAssetEntry>> _entriesByKey;

        internal AddressValidationContext(AddressableAssetSettings settings) => _settings = settings;

        internal IReadOnlyList<string> Errors => _errors.AsReadOnly();

        /// <summary>
        /// Проверяет, что строковый адрес, GUID или метка выбирает ровно один основной ассет нужного типа.
        /// Возвращает ассет для дополнительных проверок или null при ошибке.
        /// </summary>
        /// <param name="address">Строковый ключ в каталоге Addressables.</param>
        /// <param name="source">Имя определения, конфига или поля, где указан ключ.</param>
        public TAsset Require<TAsset>(string address, string source) where TAsset : Object
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                ReportError(source, "An Addressables key is required.");
                return null;
            }

            _entriesByKey ??= BuildIndex();
            if (!_entriesByKey.TryGetValue(address, out var matches))
            {
                ReportError(source, $"Addressables key '{address}' was not found in build groups.");
                return null;
            }

            if (matches.Count != 1)
            {
                var paths = string.Join(", ", matches.Keys.OrderBy(path => path, StringComparer.Ordinal));
                ReportError(source, $"Addressables key '{address}' is ambiguous ({paths}).");
                return null;
            }

            var entry = matches.Values.Single();
            var asset = entry.MainAsset;
            if (asset is TAsset typedAsset && typedAsset)
                return typedAsset;

            var actualType = asset ? asset.GetType().Name : "missing asset";
            ReportError(source, $"Addressables key '{address}' requires {typeof(TAsset).Name}, but '{entry.AssetPath}' is {actualType}.");
            return null;
        }

        /// <summary>Проверяет адрес и префаб экрана по требованиям менеджера экранов.</summary>
        /// <param name="definition">Определение проверяемого экрана.</param>
        /// <param name="source">Имя источника определения.</param>
        public void RequireScreen<T>(ScreenDefinition<T> definition, string source) where T : IBaseScreen
        {
            if (definition == null)
            {
                ReportError(source, "A screen definition is required.");
                return;
            }

            var prefab = Require<GameObject>(definition.Address, source);
            if (!prefab)
                return;

            try
            {
                ScreenManager.ValidatePrefab(prefab, definition);
            }
            catch (InvalidOperationException error)
            {
                ReportError(source, $"Addressables key '{definition.Address}'. {error.Message}");
            }
        }

        /// <summary>Добавляет ошибку заданного ресурса или правила к общему результату проверки.</summary>
        public void ReportError(string source, string message) => _errors.Add($"{source}: {message}");

        private Dictionary<string, Dictionary<string, AddressableAssetEntry>> BuildIndex()
        {
            var index = new Dictionary<string, Dictionary<string, AddressableAssetEntry>>(StringComparer.Ordinal);
            if (!_settings)
                return index;

            var entries = new List<AddressableAssetEntry>();
            _settings.GetAllAssets(entries, includeSubObjects: false, groupFilter: group => group.IncludeInBuild);
            var labels = new HashSet<string>(_settings.GetLabels(), StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                var bundle = entry.parentGroup.GetSchema<BundledAssetGroupSchema>();
                if (bundle is { IsEnabled: true })
                {
                    var folder = entry.GetCatalogFolderKey(bundle.IncludeFolderKeysInCatalog,
                        bundle.IncludeAddressesForFolderChildren, out var includeAddress);
                    AddEntry(index, labels, entry, bundle.IncludeAddressInCatalog && includeAddress,
                        bundle.IncludeGUIDInCatalog, bundle.IncludeLabelsInCatalog, folder);
                }

                var content = entry.parentGroup.GetSchema<ContentDirectoryGroupSchema>();
                if (content is { IsEnabled: true })
                {
                    var includeAddress = true;
                    var folder = content.IncludeLabelsInCatalog
                        ? entry.GetCatalogFolderKey(content.IncludeFolderKeysInCatalog, content.IncludeAddressesForFolderChildren,
                            out includeAddress)
                        : null;
                    AddEntry(index, labels, entry, includeAddress, includeGuid: true,
                        includeLabels: content.IncludeLabelsInCatalog, folder: folder);
                }
            }

            return index;
        }

        private static void AddEntry(Dictionary<string, Dictionary<string, AddressableAssetEntry>> index,
            HashSet<string> labels, AddressableAssetEntry entry, bool includeAddress, bool includeGuid,
            bool includeLabels, string folder)
        {
            if (includeAddress)
                AddKey(entry.address);

            if (includeGuid)
                AddKey(entry.guid);

            if (includeLabels)
            {
                foreach (var label in entry.labels)
                {
                    if (labels.Contains(label))
                        AddKey(label);
                }
            }

            AddKey(folder);

            void AddKey(string key)
            {
                if (string.IsNullOrEmpty(key))
                    return;

                if (!index.TryGetValue(key, out var matches))
                {
                    matches = new Dictionary<string, AddressableAssetEntry>(StringComparer.Ordinal);
                    index.Add(key, matches);
                }

                matches.TryAdd(entry.AssetPath, entry);
            }
        }
    }
}
