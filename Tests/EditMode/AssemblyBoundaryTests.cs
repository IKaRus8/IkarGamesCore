using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Core.Currencies;
using Core.Currencies.Interfaces;
using Core.EffectSystem.Interfaces;
using Core.Events;
using Core.Events.Interfaces;
using Core.Initialization.Interfaces;
using Core.Inventory.Interfaces;
using Core.ModifierSystem.Interfaces;
using Core.Pools.Interfaces;
using Core.Purchase.Interfaces;
using Core.ResourceLoader.Interfaces;
using Core.Resources.Interfaces;
using Core.Rewards;
using Core.Rewards.Interfaces;
using Core.Saves;
using Core.Saves.Interfaces;
using Core.ScreenManager.Interfaces;
using Core.Utilities.Tools;
using Core.Utilities.Tools.Logger;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class AssemblyBoundaryTests
    {
        private static readonly (Type Api, string Name, string[] AllowedReferences)[] DomainModules =
        {
            (typeof(IEventBus), "Core.Domain", new[] { "Newtonsoft.Json" }),
            (typeof(IResourceModel), "Core.Resources", Array.Empty<string>()),
            (typeof(ICurrency), "Core.Currencies", new[] { "Core.Domain", "Core.Resources", "Core.Saves.Api" }),
            (typeof(IInventory), "Core.Inventory", new[] { "Core.Domain", "Core.Resources", "Core.Saves.Api" }),
            (typeof(ISaveService), "Core.Saves.Api", new[] { "Core.Domain" }),
            (typeof(JsonSaveStore), "Core.Saves.Json",
                new[] { "Core.Domain", "Core.Inventory", "Core.Resources", "Core.Rewards", "Core.Saves.Api", "Newtonsoft.Json" }),
            (typeof(IRewardService), "Core.Rewards", new[] { "Core.Domain", "Core.Inventory", "Core.Resources", "Core.Saves.Api" }),
            (typeof(IPurchaseService), "Core.Purchase",
                new[] { "Core.Currencies", "Core.Domain", "Core.Inventory", "Core.Resources", "Core.Rewards", "Core.Saves.Api" }),
            (typeof(IEffectSystem), "Core.EffectSystem", new[] { "Core.Domain" }),
            (typeof(IModifierSystem<>), "Core.ModifierSystem", new[] { "Core.Domain" })
        };

        private static readonly (Type Api, string Name)[] UnityModules =
        {
            (typeof(CoreInstaller), "Core"),
            (typeof(CurrenciesInstaller), "Core.Currencies.Unity"),
            (typeof(EventBusExtensions), "Core.Events"),
            (typeof(IProjectInitializer), "Core.Initialization"),
            (typeof(IPoolController<>), "Core.Pools"),
            (typeof(IResourceLoadService), "Core.ResourceLoader"),
            (typeof(SaveService), "Core.Saves.Unity"),
            (typeof(IScreenManager), "Core.ScreenManager"),
            (typeof(AsyncLazyLoader<>), "Core.Utilities")
        };

        [Test]
        public void DomainHasOnlyStandardLibraryAndJsonDependencies()
        {
            Assert.That(typeof(ChoiceReward).Assembly, Is.SameAs(typeof(IResourceModel).Assembly));
            Assert.That(typeof(EventBus).Assembly, Is.SameAs(typeof(IEventBus).Assembly));
            Assert.That(typeof(CustomLogger).Assembly, Is.SameAs(typeof(IEventBus).Assembly));
            foreach (var (api, name, allowedReferences) in DomainModules)
            {
                var assembly = api.Assembly;
                Assert.That(assembly.GetName().Name, Is.EqualTo(name), api.FullName);
                var dependencies = assembly.GetReferencedAssemblies().Select(reference => reference.Name);
                foreach (var dependency in dependencies)
                {
                    Assert.That(IsStandardLibrary(dependency) || allowedReferences.Contains(dependency),
                        Is.True, $"Unexpected {name} dependency: {dependency}");
                }
            }
        }

        [Test]
        public void UnitySystemsCompileIntoTheirOwnAssemblies()
        {
            foreach (var (api, name) in UnityModules)
            {
                Assert.That(api.Assembly.GetName().Name, Is.EqualTo(name), api.FullName);
            }
        }

        [Test]
        public void CoreAssembliesDoNotExposeInternalsToOtherModules()
        {
            var assemblies = DomainModules.Select(module => module.Api.Assembly)
                .Concat(UnityModules.Select(module => module.Api.Assembly));
            foreach (var assembly in assemblies)
            {
                Assert.That(assembly.IsDefined(typeof(InternalsVisibleToAttribute), inherit: false),
                    Is.False, assembly.GetName().Name);
            }
        }

        [Test]
        public void UnityModulesCompileWithoutRemovedDependencies()
        {
            var assemblies = UnityModules.Select(module => module.Api.Assembly)
                .Append(typeof(AssemblyBoundaryTests).Assembly);
            foreach (var assembly in assemblies)
            {
                var removedReferences = assembly.GetReferencedAssemblies()
                    .Select(reference => reference.Name)
                    .Where(name => name is "UniRx" or "UnityEngine.UI" or "Unity.TextMeshPro" or
                        "UnityEngine.AudioModule" or "UnityEngine.Physics2DModule" or "UnityEngine.UnityWebRequestWWWModule" or
                        "DOTween" or "DOTween.Modules");
                Assert.That(removedReferences, Is.Empty, assembly.GetName().Name);
            }

            var utilitiesReferences = typeof(AsyncLazyLoader<>).Assembly.GetReferencedAssemblies()
                .Select(reference => reference.Name);
            Assert.That(utilitiesReferences, Does.Contain("UniTask"));
        }

        private static bool IsStandardLibrary(string name) =>
            name is "mscorlib" or "netstandard" or "System" || name.StartsWith("System.", StringComparison.Ordinal);
    }
}
