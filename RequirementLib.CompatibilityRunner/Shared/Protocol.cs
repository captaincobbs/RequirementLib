using System.Text.Json;
using System.Text.Json.Serialization;

namespace RequirementLib.Compatibility
{
    internal static class Protocol
    {
        public const string ProbeModId = "requirementlibcompatibilityprobe";
        public const string RequestVariable = "REQUIREMENTLIB_COMPATIBILITY_REQUEST";
        public const string ResultVariable = "REQUIREMENTLIB_COMPATIBILITY_RESULT";

        public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
        {
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = true
        };
    }

    internal sealed record Check
    {
        public string Kind { get; init; } = "asset";
        public required string Target { get; init; }
        public string? Path { get; init; }
        public bool? Exists { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        [JsonPropertyName("equals")]
        public JsonElement ExpectedValue { get; init; }
    }

    internal sealed record ProbeRequest(string[] ExpectedMods, Check[] Checks);
    internal sealed record CheckResult(string Description, bool Passed, string Detail);
    internal sealed record ProbeResult(string[] EnabledMods, CheckResult[] Checks);
}
