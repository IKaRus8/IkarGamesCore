using System;
using System.Collections.Generic;
using System.Linq;
using Core.ScreenManager.Editor;
using Core.ScreenManager.Interfaces;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using ScreenStore = Core.ScreenManager.ScreenManager;

namespace Core.Tests.EditMode
{
    public sealed class AddressValidationTests
    {
        private const string Source = "CampaignSettings.DefaultLevel";
        private AddressableAssetSettings _settings;
        private AddressableAssetGroup _group;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            var folderName = $"__CoreAddressValidationTests_{Guid.NewGuid():N}";
            AssetDatabase.CreateFolder("Assets", folderName);
            _folder = $"Assets/{folderName}";
            _settings = AddressableAssetSettings.Create(_folder, "Validation", createDefaultGroups: false, isPersisted: false);
            _group = _settings.CreateGroup("Validation", false, false, false, null, typeof(BundledAssetGroupSchema));
        }

        [TearDown]
        public void TearDown()
        {
            if (_settings)
            {
                foreach (var group in _settings.groups)
                {
                    foreach (var schema in group.Schemas)
                        Object.DestroyImmediate(schema);

                    Object.DestroyImmediate(group);
                }

                Object.DestroyImmediate(_settings);
            }

            if (_folder != null)
                AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void MissingKeyReportsItsSource()
        {
            var errors = Check(context => context.Require<Texture2D>("missing", Source));

            Assert.That(errors.Single(), Does.Contain(Source).And.Contain("missing").And.Contain("not found"));
        }

        [Test]
        public void WrongAssetTypeReportsExpectedAndActualTypes()
        {
            AddTexture("level", "Map");

            var errors = Check(context => context.Require<GameObject>("level", Source));

            Assert.That(errors.Single(), Does.Contain(Source).And.Contain("level").And.Contain("Map.asset")
                .And.Contain(nameof(GameObject)).And.Contain(nameof(Texture2D)));
        }

        [Test]
        public void DuplicateAddressesReportBothAssets()
        {
            AddTexture("shared", "First");
            AddTexture("shared", "Second");

            var errors = Check(context => context.Require<Texture2D>("shared", Source));

            Assert.That(errors.Single(), Does.Contain(Source).And.Contain("ambiguous")
                .And.Contain("First.asset").And.Contain("Second.asset"));
        }

        [Test]
        public void LabelOnSameAssetIsUniqueAndLabelOnAnotherAssetIsAmbiguous()
        {
            var primary = AddTexture("shared", "Primary");
            primary.SetLabel("shared", true, force: true, postEvent: false);
            Texture2D resolved = null;

            Assert.That(Check(context => resolved = context.Require<Texture2D>("shared", Source)), Is.Empty);
            Assert.That(AssetDatabase.GetAssetPath(resolved), Is.EqualTo(primary.AssetPath));

            var secondary = AddTexture("other", "Secondary");
            secondary.SetLabel("shared", true, postEvent: false);
            Assert.That(Check(context => context.Require<Texture2D>("shared", Source)).Single(),
                Does.Contain("ambiguous").And.Contain("Secondary.asset"));

            _group.GetSchema<BundledAssetGroupSchema>().IncludeLabelsInCatalog = false;
            Assert.That(Check(context => context.Require<Texture2D>("shared", Source)), Is.Empty);
        }

        [Test]
        public void GroupsExcludedFromBuildDoNotSupplyKeys()
        {
            AddTexture("hidden", "Hidden");
            _group.IncludeInBuild = false;

            Assert.That(Check(context => context.Require<Texture2D>("hidden", Source)).Single(), Does.Contain("not found"));
        }

        [Test]
        public void ScreenRuleIncludesTheSharedPrefabFailure()
        {
            const string address = "screens/campaign";
            var prefabPath = $"{_folder}/Campaign.prefab";
            var instance = new GameObject("Campaign");
            try
            {
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }

            var entry = AddEntry(address, prefabPath);
            var definition = new ScreenDefinition<ResourceAndNavigationTests.NavigationTestView>(address);
            var shared = Assert.Throws<InvalidOperationException>(() => ScreenStore.ValidatePrefab((GameObject)entry.MainAsset, definition));

            var errors = Check(context => context.RequireScreen(definition, Source));

            Assert.That(errors.Single(), Does.Contain(Source).And.Contain(address).And.Contain(shared.Message));
        }

        [Test]
        public void SharedPrefabRuleRequiresDocumentAndAcceptsInactiveChildDocument()
        {
            var root = new GameObject("Root");
            try
            {
                root.AddComponent<ResourceAndNavigationTests.NavigationTestView>();
                var definition = new ScreenDefinition<ResourceAndNavigationTests.NavigationTestView>("screen");

                Assert.That(Assert.Throws<InvalidOperationException>(() => ScreenStore.ValidatePrefab(root, definition)).Message,
                    Does.Contain(nameof(UIDocument)));

                var child = new GameObject("Document");
                child.SetActive(false);
                child.transform.SetParent(root.transform);
                child.AddComponent<UIDocument>();
                Assert.DoesNotThrow(() => ScreenStore.ValidatePrefab(root, definition));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private IReadOnlyList<string> Check(Action<AddressValidationContext> check) =>
            AddressValidation.Validate(_settings, new Rule(check));

        private AddressableAssetEntry AddTexture(string address, string name)
        {
            var path = $"{_folder}/{name}.asset";
            AssetDatabase.CreateAsset(new Texture2D(1, 1), path);
            return AddEntry(address, path);
        }

        private AddressableAssetEntry AddEntry(string address, string path)
        {
            var entry = _settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), _group, postEvent: false);
            Assert.That(entry, Is.Not.Null);
            entry.SetAddress(address, postEvent: false);
            return entry;
        }

        private sealed class Rule : IAddressValidationRule
        {
            private readonly Action<AddressValidationContext> _check;

            public Rule(Action<AddressValidationContext> check) => _check = check;

            public void Validate(AddressValidationContext context) => _check(context);
        }
    }
}
