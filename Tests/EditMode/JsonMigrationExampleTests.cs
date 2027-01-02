using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class JsonMigrationExampleTests
    {
        [Test]
        public void MigratesInOrderAndWritesAReopenableCopy()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            var sourcePath = Path.Combine(directory.FullName, "profile-v1.json");
            var resultPath = Path.Combine(directory.FullName, "profile-v3.json");
            try
            {
                const string source = @"{""version"":1,""settings"":{""volume"":60}}";
                File.WriteAllText(sourcePath, source);
                var original = JObject.Parse(File.ReadAllText(sourcePath));
                var steps = new Dictionary<int, Action<JObject>>
                {
                    [1] = profile =>
                    {
                        var settings = (JObject)profile["settings"];
                        settings["volumePercent"] = settings["volume"].DeepClone();
                        settings.Remove("volume");
                    },
                    [2] = profile =>
                    {
                        var settings = (JObject)profile["settings"];
                        settings["volume"] = (double)settings["volumePercent"] / 100.0;
                        settings.Remove("volumePercent");
                    }
                };

                var updated = Migrate(original, 3, steps);
                File.WriteAllText(resultPath, updated.ToString(Formatting.None));
                var reopened = JObject.Parse(File.ReadAllText(resultPath));

                Assert.That((int)reopened["version"], Is.EqualTo(3));
                Assert.That((double)reopened["settings"]["volume"], Is.EqualTo(0.6));
                Assert.That(reopened["settings"]["volumePercent"], Is.Null);
                Assert.That((int)original["settings"]["volume"], Is.EqualTo(60));
                Assert.That(File.ReadAllText(sourcePath), Is.EqualTo(source));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Test]
        public void FailedStepReportsItsVersionAndLeavesTheNestedOriginalIntact()
        {
            var original = ParseOriginal();
            var before = original.DeepClone();
            var failure = new InvalidOperationException("Example transform failed.");
            var steps = new Dictionary<int, Action<JObject>>
            {
                [1] = profile => profile["settings"]["volume"] = 30,
                [2] = profile =>
                {
                    profile["settings"]["volume"] = 0;
                    throw failure;
                }
            };

            var error = Assert.Throws<MigrationFailure>(() => Migrate(original, 3, steps));

            Assert.That(error.FromVersion, Is.EqualTo(2));
            Assert.That(error.InnerException, Is.SameAs(failure));
            Assert.That(JToken.DeepEquals(original, before), Is.True);
        }

        [Test]
        public void MissingStepRejectsTheChainWithoutChangingTheOriginal()
        {
            var original = ParseOriginal();
            var before = original.DeepClone();
            var steps = new Dictionary<int, Action<JObject>>
            {
                [1] = profile => profile["settings"]["volume"] = 30
            };

            var error = Assert.Throws<MigrationFailure>(() => Migrate(original, 3, steps));

            Assert.That(error.FromVersion, Is.EqualTo(2));
            Assert.That(JToken.DeepEquals(original, before), Is.True);
        }

        [Test]
        public void UnknownVersionsAreRejectedBeforeApplyingAnyStep()
        {
            var original = ParseOriginal();
            var applied = false;
            var steps = new Dictionary<int, Action<JObject>>
            {
                [1] = _ => applied = true
            };

            foreach (var unknown in new[] { 0, 4 })
            {
                original["version"] = unknown;
                var before = original.DeepClone();

                var error = Assert.Throws<MigrationFailure>(() => Migrate(original, 3, steps));

                Assert.That(error.FromVersion, Is.EqualTo(unknown));
                Assert.That(JToken.DeepEquals(original, before), Is.True);
            }

            Assert.That(applied, Is.False);
        }

        private static JObject ParseOriginal() => JObject.Parse(@"{""version"":1,""settings"":{""volume"":60}}");

        private static JObject Migrate(JObject original, int target, IReadOnlyDictionary<int, Action<JObject>> steps)
        {
            var version = original["version"];
            if (version?.Type != JTokenType.Integer ||
                !int.TryParse(version.ToString(Formatting.None), NumberStyles.Integer, CultureInfo.InvariantCulture, out var start))
                throw new MigrationFailure(null, "Profile version is invalid.");

            if (start < 1 || start > target)
                throw new MigrationFailure(start, "Profile version is unsupported.");

            var updated = (JObject)original.DeepClone();
            for (var from = start; from < target; from++)
            {
                if (!steps.TryGetValue(from, out var apply))
                    throw new MigrationFailure(from, "Migration step is missing.");

                try
                {
                    apply(updated);
                    updated["version"] = from + 1;
                }
                catch (Exception error)
                {
                    throw new MigrationFailure(from, "Migration step failed.", error);
                }
            }

            return updated;
        }

        private sealed class MigrationFailure : Exception
        {
            public int? FromVersion { get; }

            public MigrationFailure(int? fromVersion, string message, Exception inner = null) : base(message, inner)
            {
                FromVersion = fromVersion;
            }
        }
    }
}
