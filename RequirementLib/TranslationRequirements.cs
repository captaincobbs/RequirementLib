using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

using HarmonyLib;

using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace RequirementLib
{
    internal static class TranslationRequirements
    {
        private sealed record Context(ModRequirements Requirements, ILogger Logger);

        private const string HARMONY_OWNER = "requirementlib.translations";
        private static readonly Lock _patchLock = new();
        private static readonly ConditionalWeakTable<IAssetManager, Context> _contexts = new();
        private static int _users;

        internal static void Register(ICoreAPI api, ModRequirements requirements)
        {
            lock (_patchLock)
            {
                if (_users == 0)
                {
                    // The translation service reads from origins directly before AssetsLoaded.
                    MethodInfo target = AccessTools.Method(typeof(TranslationService), "<Load>b__18_0", [typeof(IAssetOrigin)])
                        ?? throw new InvalidOperationException("RequirementLib could not locate the Vintage Story translation asset loader.");
                    MethodInfo postfix = AccessTools.Method(typeof(TranslationRequirements), nameof(FilterTranslations));
                    new Harmony(HARMONY_OWNER).Patch(target, postfix: new HarmonyMethod(postfix));
                }

                _contexts.Add(api.Assets, new Context(requirements, api.Logger));
                _users++;
            }
        }

        internal static void Unregister(ICoreAPI api)
        {
            lock (_patchLock)
            {
                if (_contexts.Remove(api.Assets) && --_users == 0)
                {
                    new Harmony(HARMONY_OWNER).UnpatchAll(HARMONY_OWNER);
                }
            }
        }

        private static void FilterTranslations(IAssetManager ___assetManager, ref IEnumerable<IAsset> __result)
        {
            if (_contexts.TryGetValue(___assetManager, out Context? context))
            {
                __result = Filter(__result, context);
            }
        }

        private static IEnumerable<IAsset> Filter(IEnumerable<IAsset> assets, Context context)
        {
            foreach (IAsset asset in assets)
            {
                if (AssetRequirementFilter.FilterLoadedAsset(asset.Location, asset, context.Requirements, context.Logger, false))
                {
                    yield return asset;
                }
            }
        }
    }
}
