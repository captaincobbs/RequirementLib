using System;
using System.Collections.Generic;
using System.Linq;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Vintagestory.API.Common;

namespace RequirementLib
{
    public sealed class ModRequirements
    {
        public const string JSON_PROPERTY_NAME = "requiresMods";
        internal const string TRACE_PROPERTY_NAME = "traceRequiresMods";
        private static readonly ModVersionRange _anyVersion = new(null, null);

        private readonly System.Func<string, bool> _isEnabled;
        private readonly IModLoader? _modLoader;

        public ModRequirements(IModLoader modLoader)
        {
            ArgumentNullException.ThrowIfNull(modLoader);
            _modLoader = modLoader;
            _isEnabled = modLoader.IsModEnabled;
        }

        public ModRequirements(System.Func<string, bool> isEnabled)
        {
            ArgumentNullException.ThrowIfNull(isEnabled);
            _isEnabled = isEnabled;
        }

        public bool IsEnabled(string modId) => _isEnabled(modId);
        public bool AllEnabled(params string[] modIds) => modIds.All(IsEnabled);
        public bool AnyEnabled(params string[] modIds) => modIds.Any(IsEnabled);
        public bool NoneEnabled(params string[] modIds) => !modIds.Any(IsEnabled);
        public string? GetEnabledVersion(string modId) => _modLoader?.GetMod(modId)?.Info.Version;

        internal IntegrationStatus GetStatus(string modId, string? minimumVersion) => GetStatusInRange(modId, minimumVersion is null ? _anyVersion : new ModVersionRange(minimumVersion, null));

        internal IntegrationStatus GetStatusInRange(string modId, ModVersionRange range)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(modId);
            string? version = GetEnabledVersion(modId);
            IntegrationState state = IsEnabled(modId) ? range.Match(version) : IntegrationState.MissingMod;
            string message = state switch
            {
                IntegrationState.MissingMod => $"Mod '{modId}' is not enabled.",
                IntegrationState.InvalidModVersion => $"Mod '{modId}' has no valid semantic version.",
                IntegrationState.VersionTooLow => $"Mod '{modId}' is at {version}. Requires {range.MinimumVersion} or newer.",
                IntegrationState.VersionTooHigh => $"Mod '{modId}' is at {version}. Requires a version below {range.MaximumVersionExclusive}.",
                _ => version is null ? $"Mod '{modId}' is enabled." : $"Mod '{modId}' is enabled at {version} and meets the version requirements."
            };
            return new IntegrationStatus(state, modId, version, range.MinimumVersion, message)
            {
                MaximumVersionExclusive = range.MaximumVersionExclusive
            };
        }

        /// <summary>Explains which <c>requiresMods</c> rules passed or failed and which mods were checked.</summary>
        /// <remarks>Use this to find a missing mod or a version outside the allowed range. The JSON stays unchanged.</remarks>
        public RequirementExplanation Explain(JObject definition)
        {
            ArgumentNullException.ThrowIfNull(definition);
            return definition.Property(JSON_PROPERTY_NAME) is { } property ? ExplainRequirement(property.Value) : new RequirementExplanation(true, []);
        }

        /// <summary>Checks whether a JSON object's <c>requiresMods</c> rules are satisfied.</summary>
        /// <returns><see langword="true"/> when all the rules pass or there is no <c>requiresMods</c> field.</returns>
        /// <exception cref="JsonException">The <c>requiresMods</c> field contains an invalid rule.</exception>
        public bool AreMet(JObject definition)
        {
            ArgumentNullException.ThrowIfNull(definition);
            return Explain(definition).Passed;
        }

        /// <summary>Edits the specified JSON to remove entries whose <c>requiresMods</c> rules fail.</summary>
        /// <remarks>For entries that stay, this removes the requirement fields so the game can use the remaining content.</remarks>
        /// <returns><see langword="false"/> if the rule on the entire JSON object fails. Skip the whole object in that case.</returns>
        public bool FilterAsset(JToken document) => FilterAsset(document, false, null, null, out _);

        internal bool FilterAsset(JToken document, bool patchOperationsOnly, Action<JsonException>? reportInvalid, Action<string>? trace, out bool changed)
        {
            ArgumentNullException.ThrowIfNull(document);
            List<JToken> removals = [];

            bool Visit(JToken token, bool isRoot)
            {
                if (token is JObject definition)
                {
                    if (definition.Property(JSON_PROPERTY_NAME) is { } requirement)
                    {
                        if (!MatchesRequirement(requirement.Value))
                        {
                            // Removing an object-valued property requires removing its key as well.
                            removals.Add(definition.Parent is JProperty property ? property : definition);
                            return false;
                        }

                        removals.Add(requirement);
                        RemoveTraceProperty(definition);
                    }

                    if (patchOperationsOnly
                        && definition.GetValue("op", StringComparison.OrdinalIgnoreCase) is JValue { Value: string operation }
                        && operation.ToLowerInvariant() is "add" or "replace" or "addmerge"
                        && definition.GetValue("value", StringComparison.OrdinalIgnoreCase) is JObject patchValue
                        && patchValue.Property(JSON_PROPERTY_NAME) is { } valueRequirement)
                    {
                        if (!MatchesRequirement(valueRequirement.Value))
                        {
                            // A missing replacement value should leave the original asset value intact.
                            removals.Add(definition);
                            return false;
                        }

                        RemoveTraceProperty(patchValue);
                    }

                    if (!patchOperationsOnly)
                    {
                        foreach (JProperty property in definition.Properties())
                        {
                            if (property.Name != JSON_PROPERTY_NAME)
                            {
                                Visit(property.Value, false);
                            }
                        }
                    }
                }
                else if (token is JArray entries && (isRoot || !patchOperationsOnly))
                {
                    foreach (JToken entry in entries)
                    {
                        Visit(entry, false);
                    }
                }

                return true;
            }

            void RemoveTraceProperty(JObject definition)
            {
                if (definition.Property(TRACE_PROPERTY_NAME) is { } traceProperty)
                {
                    removals.Add(traceProperty);
                }
            }

            bool MatchesRequirement(JToken requirement)
            {
                try
                {
                    RequirementExplanation explanation = ExplainRequirement(requirement);
                    if (trace is not null && requirement.Parent?.Parent is JObject definition
                        && definition[TRACE_PROPERTY_NAME] is JValue { Type: JTokenType.Boolean, Value: true })
                    {
                        string outcome = explanation.Passed ? "included" : "skipped";
                        string details = string.Join("; ", explanation.Groups.Select(group =>
                            $"{group.Group} {(group.Passed ? "passed" : "failed")} [{string.Join(" ", group.Candidates.Select(candidate => candidate.Message))}]"));
                        trace($"{requirement.Path} {outcome}. {details}");
                    }

                    return explanation.Passed;
                }
                catch (JsonException exception) when (reportInvalid is not null)
                {
                    reportInvalid(exception);
                    return false;
                }
            }

            bool keepRoot = Visit(document, true);
            changed = removals.Count > 0;
            if (keepRoot)
            {
                foreach (JToken removal in removals)
                {
                    removal.Remove();
                }
            }

            return keepRoot;
        }

        /// <summary>Checks a requirement value directly, passing null returns true.</summary>
        public bool Matches(JToken? requirement) => requirement is null || ExplainRequirement(requirement).Passed;

        private RequirementExplanation ExplainRequirement(JToken requirement)
        {
            RequirementGroupExplanation[] groups = requirement switch
            {
                JObject grouped => [.. grouped.Properties().Select(group => ExplainGroup(group.Name, group.Value))],
                JArray modIds => [ExplainGroup("allOf", modIds)],
                JValue { Type: JTokenType.String } => [ExplainGroup("allOf", [ExplainSelector(requirement)])],
                _ => throw Invalid(requirement, "Expected an object with allOf, anyOf or noneOf arrays, a mod ID, or an array of mod IDs.")
            };
            return new RequirementExplanation(groups.All(group => group.Passed), Array.AsReadOnly(groups));
        }

        private RequirementGroupExplanation ExplainGroup(string group, JToken value)
        {
            if (group is not ("allOf" or "all" or "anyOf" or "any" or "noneOf" or "none"))
            {
                throw Invalid(value, $"Unknown requirement group '{group}'.");
            }

            return value is JArray selectors
                ? ExplainGroup(group, [.. selectors.Select(ExplainSelector)])
                : throw Invalid(value, "Expected an array of mod IDs or version selectors.");
        }

        private static RequirementGroupExplanation ExplainGroup(string group, IntegrationStatus[] candidates)
        {
            bool anyMatches = candidates.Any(candidate => candidate.State == IntegrationState.Available);
            bool passed = group switch
            {
                "allOf" or "all" => candidates.All(candidate => candidate.State == IntegrationState.Available),
                "anyOf" or "any" => anyMatches,
                "noneOf" or "none" => !anyMatches,
                _ => throw new JsonSerializationException($"Unknown requirement group '{group}'.")
            };

            return new RequirementGroupExplanation(group, passed, Array.AsReadOnly(candidates));
        }

        private IntegrationStatus ExplainSelector(JToken token)
        {
            if (token is not JObject selector)
            {
                return GetStatus(ReadModId(token), null);
            }

            if (selector["modid"] is not { } id || selector.Properties().Any(property =>
                property.Name is not ("modid" or "minimumVersion" or "maximumVersionExclusive"))
                || (selector["minimumVersion"] is null && selector["maximumVersionExclusive"] is null))
            {
                throw Invalid(token, "Expected modid and at least one version bound.");
            }

            return GetStatusInRange(ReadModId(id), ReadVersionRange(selector));
        }

        internal static ModVersionRange ReadVersionRange(JObject selector)
        {
            try
            {
                return new ModVersionRange(ReadOptionalString(selector, "minimumVersion"), ReadOptionalString(selector, "maximumVersionExclusive"));
            }
            catch (ArgumentException exception)
            {
                throw Invalid(selector, exception.Message);
            }
        }

        internal static string? ReadOptionalString(JObject definition, string property)
        {
            if (definition[property] is not { } value)
            {
                return null;
            }

            return value is JValue { Type: JTokenType.String, Value: string text } && !string.IsNullOrWhiteSpace(text)
                ? text
                : throw Invalid(value, $"Expected a non-empty {property} string.");
        }

        internal static string[] ReadModIds(JToken token)
        {
            return token is JArray modIds
                ? [.. modIds.Select(ReadModId)]
                : throw Invalid(token, "Expected an array of mod IDs.");
        }

        internal static string ReadModId(JToken token)
        {
            return token is JValue { Type: JTokenType.String, Value: string modId }
                && modId.Length > 0 && !modId.Any(char.IsWhiteSpace)
                ? modId
                : throw Invalid(token, "Expected a non-empty mod ID without whitespace.");
        }

        private static JsonSerializationException Invalid(JToken token, string message) => new($"{message} JSON path '{token.Path}'.");
    }
}
