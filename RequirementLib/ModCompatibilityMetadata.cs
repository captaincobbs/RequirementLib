using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Vintagestory.API.Common;

namespace RequirementLib
{
    public sealed record ModIncompatibility(string ModId, ModVersionRange VersionRange, string? Reason);

    public sealed class ModCompatibilityMetadata
    {
        internal static ModCompatibilityMetadata Empty { get; } = new([], []);

        public IReadOnlyList<string> Incompatibilities { get; }
        public IReadOnlyList<ModIncompatibility> IncompatibilityDetails { get; }
        public IReadOnlyList<string> OptionalDependencies { get; }

        private ModCompatibilityMetadata(ModIncompatibility[] incompatibilities, string[] optionalDependencies)
        {
            IncompatibilityDetails = Array.AsReadOnly(incompatibilities);
            Incompatibilities = Array.AsReadOnly(incompatibilities.Select(conflict => conflict.ModId).Distinct(StringComparer.Ordinal).ToArray());
            OptionalDependencies = Array.AsReadOnly(optionalDependencies);
        }

        internal static ModCompatibilityMetadata Read(Mod mod, ILogger logger)
        {
            try
            {
                JObject? modInfo = ReadModInfo(mod);
                if (modInfo is null)
                {
                    return Empty;
                }

                ModIncompatibility[] incompatibilities = ReadIncompatibilities(modInfo["incompatibilities"], mod.Info.ModID, logger);
                string[] optionalDependencies = [.. ReadField("optionalDependencies").Concat(ReadField("discretionaryDependencies")).Distinct(StringComparer.Ordinal)];
                return new ModCompatibilityMetadata(incompatibilities, optionalDependencies);

                string[] ReadField(string name)
                {
                    if (modInfo[name] is not { } value)
                    {
                        return [];
                    }

                    try
                    {
                        return [.. ModRequirements.ReadModIds(value).Distinct(StringComparer.Ordinal)];
                    }
                    catch (JsonException exception)
                    {
                        logger.Warning($"RequirementLib: invalid {name} in '{mod.Info.ModID}' modinfo.json. {exception.Message}");
                        return [];
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                logger.Warning($"RequirementLib: could not read modinfo.json for '{mod.Info.ModID}'. {exception.Message}");
                return Empty;
            }
        }

        private static ModIncompatibility[] ReadIncompatibilities(JToken? value, string owner, ILogger logger)
        {
            if (value is null)
            {
                return [];
            }

            if (value is not JArray entries)
            {
                logger.Warning($"RequirementLib: invalid incompatibilities in '{owner}' modinfo.json. Expected an array.");
                return [];
            }

            List<ModIncompatibility> conflicts = [];
            foreach (JToken entry in entries)
            {
                try
                {
                    if (entry is not JObject details)
                    {
                        conflicts.Add(new ModIncompatibility(ModRequirements.ReadModId(entry), new ModVersionRange(null, null), null));
                        continue;
                    }

                    if (details["modid"] is not { } id || details.Properties().Any(property =>
                        property.Name is not ("modid" or "reason" or "minimumVersion" or "maximumVersionExclusive")))
                    {
                        throw new JsonSerializationException($"Expected modid and optional reason or version bounds at '{entry.Path}'.");
                    }

                    conflicts.Add(new ModIncompatibility(ModRequirements.ReadModId(id), ModRequirements.ReadVersionRange(details),
                        ModRequirements.ReadOptionalString(details, "reason")));
                }
                catch (JsonException exception)
                {
                    logger.Warning($"RequirementLib: invalid incompatibility in '{owner}' modinfo.json. {exception.Message}");
                }
            }

            return [.. conflicts];
        }

        private static JObject? ReadModInfo(Mod mod)
        {
            switch (mod.SourceType)
            {
                case EnumModSourceType.Folder:
                {
                    string path = Path.Combine(mod.SourcePath, "modinfo.json");
                    if (!File.Exists(path))
                    {
                        return null;
                    }

                    using (StreamReader reader = File.OpenText(path))
                    {
                        return ReadObject(reader);
                    }
                }
                case EnumModSourceType.ZIP:
                {
                    using (ZipArchive archive = ZipFile.OpenRead(mod.SourcePath))
                    {
                        ZipArchiveEntry? entry = archive.Entries.FirstOrDefault(entry => string.Equals(entry.FullName, "modinfo.json", StringComparison.OrdinalIgnoreCase));
                        if (entry is null)
                        {
                            return null;
                        }

                        using (StreamReader reader = new(entry.Open()))
                        {
                            return ReadObject(reader);
                        }
                    }
                }
                default:
                {
                    return null;
                }
            }
        }

        private static JObject ReadObject(TextReader input)
        {
            using (JsonTextReader reader = new(input) { DateParseHandling = DateParseHandling.None })
            {
                return JObject.Load(reader);
            }
        }
    }
}
