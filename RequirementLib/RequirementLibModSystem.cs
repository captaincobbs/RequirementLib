using System;
using System.Collections.Generic;
using System.Linq;

using Vintagestory.API.Common;

namespace RequirementLib
{
    public sealed class RequirementLibModSystem : ModSystem
    {
        private readonly Dictionary<string, ModCompatibilityMetadata> _metadata = new(StringComparer.Ordinal);
        private ModRequirements? _requirements;
        private ICoreAPI? _translationApi;
        private IntegrationRegistry? _integrations;
        private ContentRequirements? _content;

        public ContentRequirements Content => _content ?? throw new InvalidOperationException("RequirementLib content checks are available after StartPre.");

        public IntegrationRegistry Integrations => _integrations ?? throw new InvalidOperationException("RequirementLib integrations are available after StartPre.");

        public ModRequirements Requirements => _requirements ?? throw new InvalidOperationException("RequirementLib is available after StartPre.");

        // Run after vanilla JSON patches (0.05) and before registry asset consumers (0.2)
        public override double ExecuteOrder() => 0.055;

        public override void StartPre(ICoreAPI api)
        {
            ArgumentNullException.ThrowIfNull(api);
            _requirements = new ModRequirements(api.ModLoader);
            _integrations = new IntegrationRegistry(_requirements, api.Logger);
            _content = new ContentRequirements(api);
            TranslationRequirements.Register(api, _requirements);
            _translationApi = api;
        }

        public override void Dispose()
        {
            _integrations?.Close();
            _integrations = null;
            _content = null;
            if (_translationApi is { } api)
            {
                TranslationRequirements.Unregister(api);
                _translationApi = null;
            }

            base.Dispose();
        }

        public override void Start(ICoreAPI api)
        {
            ArgumentNullException.ThrowIfNull(api);
            _metadata.Clear();

            foreach (Mod mod in api.ModLoader.Mods)
            {
                string modId = mod.Info.ModID;
                ModCompatibilityMetadata metadata = ModCompatibilityMetadata.Read(mod, api.Logger);
                _metadata[modId] = metadata;

                HashSet<string> warnings = new(StringComparer.Ordinal);
                foreach (ModIncompatibility conflict in metadata.IncompatibilityDetails)
                {
                    IntegrationStatus status = Requirements.GetStatusInRange(conflict.ModId, conflict.VersionRange);
                    if (status.State == IntegrationState.Available)
                    {
                        string reason = conflict.Reason is null ? string.Empty : $" {conflict.Reason}";
                        string message = $"RequirementLib: '{modId}' declares an incompatibility with enabled mod '{conflict.ModId}' ({status.EnabledVersion}).{reason}";
                        if (warnings.Add(message))
                        {
                            api.Logger.Warning(message);
                        }
                    }
                }
            }
        }

        public ModCompatibilityMetadata GetMetadata(string modId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(modId);
            _ = Requirements;
            return _metadata.TryGetValue(modId, out ModCompatibilityMetadata? metadata) ? metadata : ModCompatibilityMetadata.Empty;
        }

        public override void AssetsLoaded(ICoreAPI api)
        {
            ArgumentNullException.ThrowIfNull(api);
            AssetRequirementFilter.Apply(api, Requirements, patchFiles: false);
        }
    }

    public sealed class PatchRequirementModSystem : ModSystem
    {
        private IAssetManager? _assets;

        // Compatibility assets are handled at 0.04, operation gates must run before 0.05
        public override double ExecuteOrder() => 0.045;

        public override void AssetsLoaded(ICoreAPI api)
        {
            ArgumentNullException.ThrowIfNull(api);
            AssetRequirementFilter.Apply(api, new ModRequirements(api.ModLoader), patchFiles: true);
            List<AssetLocation> lateFiles = [.. api.Assets.AllAssets.Keys.Where(location => location.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && location.Path.StartsWith(LateJSONPatches.DIRECTORY, StringComparison.Ordinal))];
            if (lateFiles.Count > 0)
            {
                try
                {
                    LateJSONPatches.Register(api.Assets);
                    _assets = api.Assets;
                }
                catch (Exception exception)
                {
                    api.Logger.Error($"RequirementLib: late JSON patches were skipped because the ordering hook could not be installed. {exception}");
                    AssetRequirementFilter.RemoveDisabledAssets(api.Assets, lateFiles);
                }
            }
        }

        public override void Dispose()
        {
            if (_assets is { } assets)
            {
                LateJSONPatches.Unregister(assets);
                _assets = null;
            }

            base.Dispose();
        }
    }
}
