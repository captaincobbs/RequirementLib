using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

namespace RequirementLib.Tests
{
    public sealed class PatchFilteringTests
    {
        private readonly ModRequirements _requirements = new(modId => modId == "enabled");
        private static readonly string[] expected = ["/object", "/copy"];

        [TestCase("add")]
        [TestCase("replace")]
        [TestCase("addMerge")]
        public void DropsWholeOperationWhenItsValueIsUnavailable(string operation)
        {
            JArray patches = new(new JObject
            {
                ["op"] = operation, ["path"] = "/original",
                ["value"] = new JObject { ["requiresMods"] = "missing" }
            });

            bool keep = _requirements.FilterAsset(patches, true, null, null, out bool changed);

            Assert.Multiple(() =>
            {
                Assert.That(keep, Is.True);
                Assert.That(changed, Is.True);
                Assert.That(patches, Is.Empty);
            });
        }

        [Test]
        public void LeavesNestedPatchValuesForThePostPatchAssetPhase()
        {
            JArray patches = JArray.Parse("""
                [
                  {"op":"add","path":"/discard","requiresMods":"missing","value":true},
                  {"op":"add","path":"/object","requiresMods":"enabled","value":{"nested":{"requiresMods":"missing"}}},
                  {"op":"copy","fromPath":"/object","path":"/copy"}
                ]
                """);

            _requirements.FilterAsset(patches, true, null, null, out _);

            Assert.Multiple(() =>
            {
                Assert.That(patches.Select(patch => (string?)patch["path"]), Is.EqualTo(expected));
                Assert.That(patches[0]["requiresMods"], Is.Null);
                Assert.That((string?)patches.SelectToken("[0].value.nested.requiresMods"), Is.EqualTo("missing"));
            });
        }

        [Test]
        public void StartupFilterReportsMalformedRowsAndPreservesVanillaSiblings()
        {
            JArray patches = JArray.Parse("""
                [
                  {"op":"replace","path":"/malformed","requiresMods":{"anyOf":false},"value":true},
                  {"op":"replace","path":"/vanilla","dependsOn":[{"modid":"other"}],"value":true}
                ]
                """);
            List<JsonException> errors = [];

            _requirements.FilterAsset(patches, true, errors.Add, null, out bool changed);

            Assert.Multiple(() =>
            {
                Assert.That(changed, Is.True);
                Assert.That(errors, Has.Count.EqualTo(1));
                Assert.That(errors[0].Message, Does.Contain("[0].requiresMods.anyOf"));
                Assert.That((string?)patches.SelectToken("[0].dependsOn[0].modid"), Is.EqualTo("other"));
            });
        }

        [Test]
        public void TraceReportsOriginalPatchIndexAndOnlyOptedInDecisions()
        {
            JArray patches = JArray.Parse("""
                [
                  {"op":"remove","path":"/first","requiresMods":"missing"},
                  {"op":"remove","path":"/second","requiresMods":"enabled","traceRequiresMods":true},
                  {"op":"remove","path":"/third","requiresMods":"missing","traceRequiresMods":true}
                ]
                """);
            List<string> traces = [];

            _requirements.FilterAsset(patches, true, null, traces.Add, out _);

            Assert.Multiple(() =>
            {
                Assert.That(traces, Has.Count.EqualTo(2));
                Assert.That(traces[0], Does.Contain("[1].requiresMods included"));
                Assert.That(traces[1], Does.Contain("[2].requiresMods skipped"));
                Assert.That(patches[0]["traceRequiresMods"], Is.Null);
            });
        }
    }
}
