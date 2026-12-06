using System;
using System.IO;
using System.IO.Compression;

using Cake.Common;
using Cake.Common.IO;
using Cake.Core.Diagnostics;
using Cake.Common.Tools.DotNet;
using Cake.Common.Tools.DotNet.Clean;
using Cake.Common.Tools.DotNet.Publish;
using Cake.Core;
using Cake.Core.IO;
using Cake.Frosting;
using Cake.Json;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Vintagestory.API.Common;

using Path = System.IO.Path;

namespace CakeBuild
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            return new CakeHost().UseContext<BuildContext>().Run(args);
        }
    }

    public class BuildContext : FrostingContext
    {
        public const string ProjectName = "RequirementLib";
        public string BuildConfiguration { get; }
        public string Version { get; }
        public string Name { get; }
        public bool SkipJsonValidation { get; }

        public BuildContext(ICakeContext context) : base(context)
        {
            BuildConfiguration = context.Argument("configuration", "Release");
            SkipJsonValidation = context.Argument("skipJsonValidation", false);
            ModInfo modInfo = context.DeserializeJsonFromFile<ModInfo>($"../{ProjectName}/modinfo.json");
            Version = modInfo.Version;
            Name = modInfo.ModID;
        }
    }

    [TaskName("ValidateJson")]
    public sealed class ValidateJsonTask : FrostingTask<BuildContext>
    {
        public override void Run(BuildContext context)
        {
            if (context.SkipJsonValidation)
            {
                return;
            }
            FilePathCollection jsonFiles = context.GetFiles($"../{BuildContext.ProjectName}/assets/**/*.json");
            foreach (FilePath file in jsonFiles)
            {
                try
                {
                    string json = File.ReadAllText(file.FullPath);
                    JToken.Parse(json);
                }
                catch (JsonException ex)
                {
                    throw new Exception($"Validation failed for JSON file: {file.FullPath}{Environment.NewLine}{ex.Message}", ex);
                }
            }
        }
    }

    [TaskName("Build")]
    [IsDependentOn(typeof(ValidateJsonTask))]
    public sealed class BuildTask : FrostingTask<BuildContext>
    {
        public override void Run(BuildContext context)
        {
            context.DotNetClean($"../{BuildContext.ProjectName}/{BuildContext.ProjectName}.csproj",
                new DotNetCleanSettings
                {
                    Configuration = context.BuildConfiguration
                });


            context.DotNetPublish($"../{BuildContext.ProjectName}/{BuildContext.ProjectName}.csproj",
                new DotNetPublishSettings
                {
                    Configuration = context.BuildConfiguration,
                    OutputDirectory = new DirectoryPath($"../{BuildContext.ProjectName}/bin/{context.BuildConfiguration}/publish")
                });
        }
    }

    [TaskName("Package")]
    [IsDependentOn(typeof(BuildTask))]
    public sealed class PackageTask : FrostingTask<BuildContext>
    {
        public override void Run(BuildContext context)
        {
            string releases = Path.GetFullPath("../Releases");
            string published = $"../{BuildContext.ProjectName}/bin/{context.BuildConfiguration}/publish";
            Directory.CreateDirectory(releases);
            string destination = Path.Combine(releases, $"{context.Name}_{context.Version}.zip");
            string temporary = Path.Combine(releases, $".{Guid.NewGuid():N}.zip");
            try
            {
                using (ZipArchive archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(Path.Combine(published, "RequirementLib.dll"), "RequirementLib.dll");
                    archive.CreateEntryFromFile(Path.Combine(published, "modinfo.json"), "modinfo.json");
                    string icon = Path.Combine(published, "modicon.png");
                    if (File.Exists(icon))
                    {
                        archive.CreateEntryFromFile(icon, "modicon.png");
                    }

                    string assets = Path.Combine(published, "assets");
                    if (Directory.Exists(assets))
                    {
                        foreach (string asset in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories))
                        {
                            archive.CreateEntryFromFile(asset, Path.GetRelativePath(published, asset).Replace(Path.DirectorySeparatorChar, '/'));
                        }
                    }
                }

                File.Move(temporary, destination, overwrite: true);
                context.Log.Information($"Packaged {destination}");
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }
    }

    [TaskName("PackageStarter")]
    [IsDependentOn(typeof(BuildTask))]
    public sealed class PackageStarterTask : FrostingTask<BuildContext>
    {
        private const string StarterProject = "../RequirementLib.Starter";
        private const string ArchiveRoot = "RequirementLib-Starter";
        private const string ModInfo = "modinfo.json";

        public override void Run(BuildContext context)
        {
            string modInfoPath = Path.Combine(StarterProject, ModInfo);
            JObject starterMetadata = JObject.Parse(File.ReadAllText(modInfoPath));
            if (starterMetadata["dependencies"] is not JObject dependencies)
            {
                throw new InvalidDataException($"{modInfoPath} is missing its dependencies object.");
            }

            dependencies["requirementlib"] = context.Version;
            string builtLibrary = $"../{BuildContext.ProjectName}/bin/{context.BuildConfiguration}/publish/RequirementLib.dll";
            string releases = Path.GetFullPath("../Releases");
            Directory.CreateDirectory(releases);
            string destination = Path.Combine(releases, ArchiveRoot + ".zip");
            string temporary = Path.Combine(releases, $".{Guid.NewGuid():N}.zip");
            try
            {
                using (ZipArchive archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
                {
                    foreach (string file in Directory.EnumerateFiles(StarterProject))
                    {
                        if (Path.GetFileName(file) != ModInfo)
                        {
                            AddSource(archive, file);
                        }
                    }

                    foreach (string folder in new[] { "assets", "Properties", ".template.config" })
                    {
                        foreach (string file in Directory.EnumerateFiles(Path.Combine(StarterProject, folder), "*", SearchOption.AllDirectories))
                        {
                            AddSource(archive, file);
                        }
                    }

                    archive.CreateEntryFromFile(builtLibrary, $"{ArchiveRoot}/references/RequirementLib.dll");
                    using (StreamWriter writer = new(archive.CreateEntry($"{ArchiveRoot}/{ModInfo}").Open()))
                    {
                        writer.WriteLine(starterMetadata.ToString(Formatting.Indented));
                    }
                }

                File.Move(temporary, destination, overwrite: true);
                context.Log.Information($"Packaged {destination}");
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }

        private static void AddSource(ZipArchive archive, string file)
        {
            string relative = Path.GetRelativePath(StarterProject, file).Replace(Path.DirectorySeparatorChar, '/');
            archive.CreateEntryFromFile(file, $"{ArchiveRoot}/{relative}");
        }
    }

    [TaskName("Default")]
    [IsDependentOn(typeof(PackageTask))]
    [IsDependentOn(typeof(PackageStarterTask))]
    public class DefaultTask : FrostingTask
    {
    }
}
