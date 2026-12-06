using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

namespace RequirementLib.Tests
{
    public sealed class ModRequirementsTests
    {
        private readonly ModRequirements _requirements = new(modId => modId is "bricklayers" or "woodworking");
        private static readonly bool[] expected = [true, false];

        [TestCase("""{}""", true)]
        [TestCase("""{"requiresMods":"bricklayers"}""", true)]
        [TestCase("""{"requiresMods":["bricklayers","missing"]}""", false)]
        [TestCase("""{"requiresMods":{"allOf":["bricklayers"],"anyOf":["missing","woodworking"],"noneOf":["legacy"]}}""", true)]
        [TestCase("""{"requiresMods":{"allOf":["bricklayers"],"noneOf":["woodworking"]}}""", false)]
        [TestCase("""{"requiresMods":{"all":[],"none":[]}}""", true)]
        [TestCase("""{"requiresMods":{"anyOf":[]}}""", false)]
        public void EvaluatesRequirementGroups(string json, bool expected)
        {
            Assert.That(_requirements.AreMet(JObject.Parse(json)), Is.EqualTo(expected));
        }

        [TestCase("""{"requiresMods":null}""")]
        [TestCase("""{"requiresMods":{"allOf":"bricklayers"}}""")]
        [TestCase("""{"requiresMods":{"anyOf":["bricklayers",false]}}""")]
        [TestCase("""{"requiresMods":{"unknown":["bricklayers"]}}""")]
        [TestCase("""{"requiresMods":{"allOf":[{"modid":"bricklayers","minimumVersion":"1.2.3","maximumVersionExclusive":"1.2.3"}]}}""")]
        public void ReportsMalformedRequirementsEvenWhenAnotherSelectorMatches(string json)
        {
            Assert.That(() => _requirements.Explain(JObject.Parse(json)), Throws.TypeOf<JsonSerializationException>());
        }

        [Test]
        public void ExplanationPreservesGroupAndCandidateDecisions()
        {
            JObject document = JObject.Parse("""
                {"requiresMods":{"anyOf":["missing","bricklayers"],"noneOf":["woodworking"]}}
                """);

            RequirementExplanation explanation = _requirements.Explain(document);

            Assert.Multiple(() =>
            {
                Assert.That(explanation.Passed, Is.False);
                Assert.That(explanation.Groups.Select(group => group.Passed), Is.EqualTo(expected));
                Assert.That(explanation.Groups[0].Candidates.Select(candidate => candidate.State),
                    Is.EqualTo(new[] { IntegrationState.MissingMod, IntegrationState.Available }));
            });
        }

        [Test]
        public void FiltersNestedObjectsAndArrayRowsInOrder()
        {
            JObject document = JObject.Parse("""
                {
                  "rows": [
                    {"name":"first","requiresMods":"bricklayers","traceRequiresMods":true},
                    {"name":"discarded","requiresMods":"missing"},
                    {"name":"last"}
                  ],
                  "extension":{"requiresMods":"missing"},
                  "flag":false
                }
                """);

            bool keep = _requirements.FilterAsset(document);

            Assert.Multiple(() =>
            {
                Assert.That(keep, Is.True);
                Assert.That(JToken.DeepEquals(document, JObject.Parse("""
                    {"rows":[{"name":"first"},{"name":"last"}],"flag":false}
                    """)), Is.True);
            });
        }

        [Test]
        public void RejectingRootLeavesInputUnchanged()
        {
            JObject document = JObject.Parse("""{"requiresMods":"missing","name":"original"}""");
            JToken original = document.DeepClone();

            bool keep = _requirements.FilterAsset(document);

            Assert.Multiple(() =>
            {
                Assert.That(keep, Is.False);
                Assert.That(JToken.DeepEquals(document, original), Is.True);
            });
        }

        [Test]
        public void MalformedLaterRowDoesNotPartiallyMutatePublicFilterInput()
        {
            JArray document = JArray.Parse("""
                [{"requiresMods":"bricklayers"},{"requiresMods":{"anyOf":false}}]
                """);
            JToken previous = document.DeepClone();

            Assert.That(() => _requirements.FilterAsset(document), Throws.TypeOf<JsonSerializationException>());
            Assert.That(JToken.DeepEquals(document, previous), Is.True);
        }
    }
}
