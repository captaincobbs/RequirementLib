using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Vintagestory.API.Common;

namespace RequirementLib
{
    internal static class AssetRequirementFilter
    {
        private static readonly JsonLoadSettings _loadSettings = new()
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
        };

        internal static void Apply(ICoreAPI api, ModRequirements requirements, bool patchFiles, Predicate<AssetLocation>? isDeferred = null)
        {
            IAssetManager assets = api.Assets;
            List<AssetLocation> disabledAssets = [];

            foreach ((AssetLocation location, IAsset asset) in assets.AllAssets)
            {
                if (!location.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    || location.Path.StartsWith("patches/", StringComparison.Ordinal) != patchFiles
                    || isDeferred?.Invoke(location) == true)
                {
                    continue;
                }

                bool wasLoaded = asset.IsLoaded();
                try
                {
                    if ((wasLoaded || asset.Origin?.TryLoadAsset(asset) == true)
                        && !FilterLoadedAsset(location, asset, requirements, api.Logger, patchFiles))
                    {
                        disabledAssets.Add(location);
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    api.Logger.Warning($"RequirementLib: could not read asset '{location}'. {exception.Message}");
                }
                finally
                {
                    if (!wasLoaded && !asset.IsPatched)
                    {
                        asset.Data = null;
                    }
                }
            }

            if (disabledAssets.Count > 0)
            {
                RemoveDisabledAssets(assets, disabledAssets);
            }
        }

        internal static bool FilterLoadedAsset(AssetLocation location, IAsset asset, ModRequirements requirements, ILogger logger, bool patchOperationsOnly)
        {
            ReadOnlySpan<byte> data = asset.Data;
            if (data.IndexOf("requiresMods"u8) < 0 && data.IndexOf("\\u"u8) < 0)
            {
                return true;
            }

            try
            {
                using (JsonTextReader reader = new(new StringReader(asset.ToText().TrimStart('\uFEFF'))) { DateParseHandling = DateParseHandling.None })
                {
                    JToken document = JToken.Load(reader, _loadSettings);
                    while (reader.Read())
                    {
                        if (reader.TokenType != JsonToken.Comment)
                        {
                            throw new JsonReaderException("Expected a single JSON document.");
                        }
                    }

                    void ReportInvalid(JsonException exception) => logger.Warning($"RequirementLib: skipped a definition in '{location}'. {exception.Message}");

                    if (!requirements.FilterAsset(document, patchOperationsOnly, ReportInvalid, message => logger.Notification($"RequirementLib: {location} {message}"), out bool changed))
                    {
                        return false;
                    }

                    if (changed)
                    {
                        asset.Data = Encoding.UTF8.GetBytes(document.ToString(Formatting.None));
                        asset.IsPatched = true;
                    }
                }
            }
            catch (JsonException exception)
            {
                logger.Warning($"RequirementLib: could not process asset '{location}'. {exception.Message}");
            }

            return true;
        }

        internal static void RemoveDisabledAssets(IAssetManager assets, List<AssetLocation> disabledAssets)
        {
            // As of 1.22, the game stores category scans and runtime assets by separate indexes
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Type managerType = assets.GetType();
            if (managerType.GetField("assetsByCategory", flags)?.GetValue(assets) is not IDictionary<string, List<IAsset>> categories
                || managerType.GetField("RuntimeAssets", flags)?.GetValue(assets) is not IDictionary<AssetLocation, IAsset> runtimeAssets)
            {
                throw new InvalidOperationException("RequirementLib could not remove disabled assets because the Vintage Story asset indexes have changed.");
            }

            Dictionary<string, HashSet<AssetLocation>> disabledByCategory = new(StringComparer.Ordinal);
            foreach (AssetLocation location in disabledAssets)
            {
                string categoryCode = location.Category.Code;
                if (!disabledByCategory.TryGetValue(categoryCode, out HashSet<AssetLocation>? locations))
                {
                    locations = [];
                    disabledByCategory.Add(categoryCode, locations);
                }

                locations.Add(location);
                assets.AllAssets.Remove(location);
                runtimeAssets.Remove(location);
            }

            foreach ((string category, HashSet<AssetLocation> locations) in disabledByCategory)
            {
                if (categories.TryGetValue(category, out List<IAsset>? entries))
                {
                    entries.RemoveAll(asset => locations.Contains(asset.Location));
                }
            }
        }
    }
}
