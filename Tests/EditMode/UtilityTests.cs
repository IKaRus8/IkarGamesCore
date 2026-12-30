using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Core.FolderStructureGenerator;
using Core.Utilities.Extensions;
using Core.Utilities.Tools;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.TestTools;
using Random = System.Random;

namespace Core.Tests.EditMode
{
    public sealed class UtilityTests
    {
        [TestCase("коток")]
        [TestCase("")]
        [TestCase("к")]
        public void ShuffleCopiesInputPreservesCountsAndUsesSuppliedRandom(string letters)
        {
            var source = letters.ToList();
            var shuffled = source.Shuffled(new Random(17));
            var repeated = source.Shuffled(new Random(17));

            Assert.That(shuffled, Is.Not.SameAs(source));
            Assert.That(shuffled, Is.EquivalentTo(letters.ToCharArray()));
            Assert.That(shuffled, Is.EqualTo(repeated));
            Assert.That(source, Is.EqualTo(letters.ToCharArray()));
        }

        [Test]
        public void CollectionNotificationsSeeEachMutationAndStopAfterUnsubscribe()
        {
            using var collection = new ReactiveCollection<string> { "first" };
            var snapshots = new List<string[]>();
            using var subscription = collection.ObserveCollectionChanged().Subscribe(items => snapshots.Add(items.ToArray()));

            collection.Add("added");
            collection[0] = "changed";
            collection.Remove("added");
            collection.Clear();
            subscription.Dispose();
            collection.Add("later");

            Assert.That(snapshots, Is.EqualTo(new[]
            {
                new[] { "first", "added" },
                new[] { "changed", "added" },
                new[] { "changed" },
                Array.Empty<string>(),
            }));
        }

        [Test]
        public void JsonParserRestoresTheModel()
        {
            var model = JsonParser.Deserialize<JsonModel>("{\"Value\":17}");

            Assert.That(model, Is.Not.Null);
            Assert.That(model.Value, Is.EqualTo(17));
        }

        [Test]
        public void EmptyJsonReturnsNullAndLogsError()
        {
            LogAssert.Expect(LogType.Error, new Regex("json is null or empty"));

            Assert.That(JsonParser.Deserialize<JsonModel>(string.Empty), Is.Null);
        }

        [Test]
        public void MalformedJsonReturnsNullAndLogsException()
        {
            LogAssert.Expect(LogType.Exception, new Regex("Json(Serialization|Reader)Exception:"));

            Assert.That(JsonParser.Deserialize<JsonModel>("{"), Is.Null);
        }

        [Test]
        public void EmptyFolderTemplateSurvivesRoundTrip()
        {
            var json = FolderStructureSerializer.Serialize(new List<FolderNode>());

            Assert.That(FolderStructureSerializer.Deserialize(json), Is.Empty);
        }

        [Test]
        public void FolderTemplateRoundTripPreservesHierarchyNamesAndSiblingOrder()
        {
            var source = new List<FolderNode>
            {
                new("First") { children = { new FolderNode("Nested") } },
                new("Second"),
            };

            var loaded = FolderStructureSerializer.Deserialize(FolderStructureSerializer.Serialize(source));

            Assert.That(loaded.Select(node => node.name), Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(loaded[0].children.Single().name, Is.EqualTo("Nested"));
            Assert.That(loaded[0].children[0].children, Is.Empty);
            Assert.That(loaded[1].children, Is.Empty);
        }

        private sealed class JsonModel
        {
            public int Value { get; set; }
        }
    }
}
