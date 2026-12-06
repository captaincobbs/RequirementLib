using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;

using HarmonyLib;

using Vintagestory.API.Common;

namespace RequirementLib
{
    internal static class LateJSONPatches
    {
        internal const string DIRECTORY = "patches/requirementlib-late/";
        private const string HARMONY_OWNER = "requirementlib.latejsonpatches";
        private static readonly Lock _patchLock = new();
        private static readonly ConditionalWeakTable<IAssetManager, object> _activeManagers = [];
        private static readonly object _marker = new();
        private static int _users;

        internal static void Register(IAssetManager assets)
        {
            lock (_patchLock)
            {
                if (_activeManagers.TryGetValue(assets, out _))
                {
                    return;
                }

                if (_users == 0)
                {
                    MethodInfo target = AccessTools.Method("Vintagestory.ServerMods.NoObf.ModJsonPatchLoader:ApplyPatches", [typeof(string)]) ?? throw new InvalidOperationException("Could not locate the Vintage Story JSON patch loader.");
                    new Harmony(HARMONY_OWNER).Patch(target, transpiler: new HarmonyMethod(typeof(LateJSONPatches), nameof(TranspilePatchSource)));
                }

                _activeManagers.Add(assets, _marker);
                _users++;
            }
        }

        internal static void Unregister(IAssetManager assets)
        {
            lock (_patchLock)
            {
                if (_activeManagers.Remove(assets) && --_users == 0)
                {
                    new Harmony(HARMONY_OWNER).UnpatchAll(HARMONY_OWNER);
                }
            }
        }

        private static IEnumerable<CodeInstruction> TranspilePatchSource(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> body = [.. instructions];
            MethodInfo getMany = AccessTools.Method(typeof(IAssetManager), nameof(IAssetManager.GetMany), [typeof(string), typeof(string), typeof(bool)]);
            MethodInfo replacement = AccessTools.Method(typeof(LateJSONPatches), nameof(GetPatchFiles));
            int[] sourceCalls = [.. Enumerable.Range(0, body.Count - 3)
                .Where(index => body[index].opcode == OpCodes.Ldstr && Equals(body[index].operand, "patches/") && body[index + 3].Calls(getMany))];
            if (sourceCalls.Length != 1)
            {
                throw new InvalidOperationException("Could not identify the JSON patch file enumeration in Vintage Story.");
            }

            // Only replace the patchfile's enumeration, later alls expand the wildcard patch targets
            CodeInstruction call = body[sourceCalls[0] + 3];
            call.opcode = OpCodes.Call;
            call.operand = replacement;
            return body;
        }

        private static List<IAsset> GetPatchFiles(IAssetManager assets, string path, string? domain, bool loadAsset)
        {
            List<IAsset> files = assets.GetMany(path, domain, loadAsset);
            if (!_activeManagers.TryGetValue(assets, out _))
            {
                return files;
            }

            files = [.. files];
            List<IAsset> lateFiles = [];
            files.RemoveAll(file =>
            {
                if (!file.Location.Path.StartsWith(DIRECTORY, StringComparison.Ordinal))
                {
                    return false;
                }

                lateFiles.Add(file);
                return true;
            });

            // Different late files use asset-location order, vanilla retains operation order within each file
            files.AddRange(lateFiles.OrderBy(file => file.Location.Domain, StringComparer.Ordinal)
                .ThenBy(file => file.Location.Path, StringComparer.Ordinal));
            return files;
        }
    }
}
