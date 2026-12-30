using System;
using System.Linq;
using Core.Currencies.Interfaces;
using Core.Inventory.Interfaces;
using Core.Saves;
using Core.Saves.Interfaces;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class AssemblyBoundaryTests
    {
        [Test]
        public void DomainHasOnlyStandardLibraryAndJsonDependencies()
        {
            var domain = typeof(JsonSaveStore).Assembly;
            Assert.That(domain.GetName().Name, Is.EqualTo("Core.Domain"));
            Assert.That(typeof(ICurrency).Assembly, Is.SameAs(domain));
            Assert.That(typeof(IInventory).Assembly, Is.SameAs(domain));
            Assert.That(typeof(ISaveService).Assembly, Is.SameAs(domain));

            var dependencies = domain.GetReferencedAssemblies().Select(reference => reference.Name).ToArray();
            Assert.That(dependencies, Does.Contain("Newtonsoft.Json"));
            Assert.That(dependencies, Does.Not.Contain("Core"));
            foreach (var dependency in dependencies)
            {
                Assert.That(dependency is "mscorlib" or "netstandard" or "System" or "Newtonsoft.Json" ||
                            dependency.StartsWith("System.", StringComparison.Ordinal),
                    Is.True, $"Unexpected Core.Domain dependency: {dependency}");
            }

            var unityAdapter = typeof(SaveService).Assembly;
            Assert.That(unityAdapter.GetName().Name, Is.EqualTo("Core"));
            Assert.That(unityAdapter.GetReferencedAssemblies().Select(reference => reference.Name),
                Does.Contain(domain.GetName().Name));
        }
    }
}
