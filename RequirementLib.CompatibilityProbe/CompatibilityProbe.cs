using System.Text.Json;

using Newtonsoft.Json.Linq;

using RequirementLib.Compatibility;

using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace RequirementLib.CompatibilityProbe
{
    public sealed class CompatibilityProbe : ModSystem
    {
        public override double ExecuteOrder() => double.MaxValue;

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                api.Event.RegisterCallback(_ => Report(api), 1);
            });
        }

        private static void Report(ICoreServerAPI api)
        {
            string? requestPath = Environment.GetEnvironmentVariable(Protocol.RequestVariable);
            string? resultPath = Environment.GetEnvironmentVariable(Protocol.ResultVariable);
            if (string.IsNullOrEmpty(requestPath) || string.IsNullOrEmpty(resultPath))
            {
                return;
            }

            ProbeRequest request = JsonSerializer.Deserialize<ProbeRequest>(File.ReadAllText(requestPath), Protocol.Json)
                ?? throw new InvalidDataException("The compatibility probe received an empty request.");
            string[] enabledMods = [.. api.ModLoader.Mods.Select(mod => mod.Info.ModID).Order(StringComparer.Ordinal)];
            string[] missing = [.. request.ExpectedMods.Except(enabledMods, StringComparer.Ordinal)];
            string[] unexpected = [.. enabledMods.Except(request.ExpectedMods, StringComparer.Ordinal).Except(["game", "survival", "creative", Protocol.ProbeModId], StringComparer.Ordinal)];
            List<CheckResult> results = [];
            if (missing.Length > 0 || unexpected.Length > 0)
            {
                results.Add(new CheckResult("Enabled mod set", false,
                    $"Missing [{string.Join(", ", missing)}]. Unexpected [{string.Join(", ", unexpected)}]."));
            }
            else
            {
                results.Add(new CheckResult("Enabled mod set", true, string.Join(", ", enabledMods)));
                results.AddRange(request.Checks.Select(check => RunCheck(api, check)));
            }

            string temporaryPath = resultPath + ".writing";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new ProbeResult(enabledMods, [.. results]), Protocol.Json));
            File.Move(temporaryPath, resultPath);
        }

        private static CheckResult RunCheck(ICoreServerAPI api, Check check)
        {
            string description = check.Path is null ? $"{check.Kind} {check.Target}" : $"{check.Kind} {check.Target} at {check.Path}";
            try
            {
                AssetLocation location = new(check.Target);
                bool exists;
                JToken? actual = null;

                switch (check.Kind)
                {
                    case "item":
                        exists = api.World.GetItem(location) is not null;
                        break;
                    case "block":
                        exists = api.World.GetBlock(location) is not null;
                        break;
                    default:
                        IAsset? asset = api.Assets.TryGet(location, loadAsset: check.Path is not null || check.ExpectedValue.ValueKind != JsonValueKind.Undefined);
                        exists = asset is not null;
                        if (asset is not null && (check.Path is not null || check.ExpectedValue.ValueKind != JsonValueKind.Undefined))
                        {
                            using StringReader source = new(asset.ToText());
                            using Newtonsoft.Json.JsonTextReader reader = new(source) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
                            JToken document = JToken.Load(reader);
                            actual = check.Path is null ? document : document.SelectToken(check.Path);
                            exists = actual is not null;
                        }

                        break;
                }

                if (check.ExpectedValue.ValueKind != JsonValueKind.Undefined)
                {
                    using StringReader source = new(check.ExpectedValue.GetRawText());
                    using Newtonsoft.Json.JsonTextReader reader = new(source) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
                    JToken expected = JToken.Load(reader);
                    bool matches = exists && JToken.DeepEquals(expected, actual);
                    string actualText = exists ? actual?.ToString(Newtonsoft.Json.Formatting.None) ?? "null" : "<missing>";
                    return new CheckResult(description, matches, $"Expected {check.ExpectedValue.GetRawText()}. Actual {actualText}.");
                }

                bool expectedExistence = check.Exists ?? true;
                return new CheckResult(description, exists == expectedExistence,
                    $"Expected {(expectedExistence ? "present" : "absent")}. Actual {(exists ? "present" : "absent")}.");
            }
            catch (Exception exception) when (exception is Newtonsoft.Json.JsonException or ArgumentException or IOException)
            {
                return new CheckResult(description, false, exception.Message);
            }
        }
    }
}
