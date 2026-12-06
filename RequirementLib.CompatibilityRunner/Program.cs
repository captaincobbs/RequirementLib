using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

using RequirementLib.Compatibility;

namespace RequirementLib.CompatibilityRunner
{
    internal static class Program
    {
        private const string ProbeAssemblyName = "RequirementLib.CompatibilityProbe.dll";
        private const string ProbeModInfo = """
        {
          "type": "code",
          "modid": "requirementlibcompatibilityprobe",
          "name": "RequirementLib Compatibility Probe",
          "version": "0.1.0",
          "side": "server",
          "requiredOnClient": false,
          "dependencies": { "game": "1.22.0" }
        }
        """;

        public static async Task<int> Main(string[] arguments)
        {
            if (arguments is ["--help"] or ["-h"])
            {
                Console.WriteLine("Usage: CompatibilityRunner <compatibility.json>");
                return 0;
            }

            if (arguments.Length != 1)
            {
                Console.Error.WriteLine("Usage: CompatibilityRunner <compatibility.json>");
                return 2;
            }

            using CancellationTokenSource interruption = new();
            Console.CancelKeyPress += (_, eventArguments) =>
            {
                eventArguments.Cancel = true;
                interruption.Cancel();
            };

            try
            {
                return await RunSuiteAsync(Path.GetFullPath(arguments[0]), interruption.Token);
            }
            catch (OperationCanceledException) when (interruption.IsCancellationRequested)
            {
                Console.Error.WriteLine("Compatibility run cancelled.");
                return 130;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
                or ArgumentException or InvalidDataException or System.ComponentModel.Win32Exception or SocketException)
            {
                Console.Error.WriteLine(exception.Message);
                return 2;
            }
        }

        private static async Task<int> RunSuiteAsync(string manifestPath, CancellationToken cancellationToken)
        {
            string gameDirectory = Environment.GetEnvironmentVariable("VINTAGE_STORY")
                ?? throw new InvalidDataException("Set VINTAGE_STORY to the Vintage Story installation directory.");
            gameDirectory = Path.GetFullPath(gameDirectory);
            if (!File.Exists(Path.Combine(gameDirectory, "VintagestoryServer.dll")))
            {
                throw new InvalidDataException($"VintagestoryServer.dll is missing in '{gameDirectory}'.");
            }

            string probeAssembly = Path.Combine(AppContext.BaseDirectory, ProbeAssemblyName);
            if (!File.Exists(probeAssembly))
            {
                throw new InvalidDataException($"The compatibility probe DLL is missing at '{probeAssembly}'. Rebuild the runner.");
            }

            Manifest manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(manifestPath, cancellationToken), Protocol.Json)
                ?? throw new InvalidDataException("The compatibility manifest is empty.");
            string manifestDirectory = Path.GetDirectoryName(manifestPath) ?? Directory.GetCurrentDirectory();
            if (manifest.TimeoutSeconds <= 0)
            {
                throw new InvalidDataException("timeoutSeconds must be positive.");
            }

            Check[] baselineChecks = PrepareChecks(manifest.Checks, manifest.BaselineChecks);
            Check[] combinedChecks = PrepareChecks(manifest.Checks, manifest.CombinedChecks);
            Package primary = ReadPackage(manifestDirectory, manifest.Mod);
            Package candidate = ReadPackage(manifestDirectory, manifest.With);
            Package[] support = [.. (manifest.Support ?? []).Select(path => ReadPackage(manifestDirectory, path))];
            Package[] allPackages = [primary, .. support, candidate];
            if (allPackages.Select(package => package.ModId).Distinct(StringComparer.Ordinal).Count() != allPackages.Length)
            {
                throw new InvalidDataException("Each configured ZIP must have a different mod ID.");
            }

            string outputDirectory = Path.Combine(manifestDirectory, "compatibility-results", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(outputDirectory);
            Console.WriteLine($"Results directory: {outputDirectory}");
            TimeSpan timeout = TimeSpan.FromSeconds(manifest.TimeoutSeconds);
            ScenarioResult baseline = await RunScenarioAsync("baseline", [primary, .. support], baselineChecks, outputDirectory, gameDirectory, probeAssembly, timeout, cancellationToken);
            ScenarioResult combined = await RunScenarioAsync("combined", allPackages, combinedChecks, outputDirectory, gameDirectory, probeAssembly, timeout, cancellationToken);
            string summaryPath = Path.Combine(outputDirectory, "summary.json");
            await WriteJsonAsync(summaryPath, new[] { baseline, combined }, cancellationToken);
            return baseline.Passed && combined.Passed ? 0 : 1;
        }

        private static Check[] PrepareChecks(Check[]? shared, Check[]? specific)
        {
            Check[] checks = [.. shared ?? [], .. specific ?? []];
            foreach (Check check in checks)
            {
                if (check is null || string.IsNullOrWhiteSpace(check.Target)
                    || !check.Target.Contains(':', StringComparison.Ordinal))
                {
                    throw new InvalidDataException("Every check requires a domain-qualified target, such as 'mymod:config/example.json'.");
                }

                if (check.Kind is not ("asset" or "item" or "block"))
                {
                    throw new InvalidDataException($"Unknown check kind '{check.Kind}' for '{check.Target}'.");
                }

                bool hasValue = check.ExpectedValue.ValueKind != JsonValueKind.Undefined;
                if ((hasValue && check.Exists is not null)
                    || (check.Kind != "asset" && (check.Path is not null || hasValue))
                    || (check.Path is not null && string.IsNullOrWhiteSpace(check.Path)))
                {
                    throw new InvalidDataException($"Invalid path, equals, or exists combination for '{check.Target}'.");
                }
            }

            return checks;
        }

        private static Package ReadPackage(string directory, string? configuredPath)
        {
            if (string.IsNullOrWhiteSpace(configuredPath))
            {
                throw new InvalidDataException("mod, with, and support entries must name local Vintage Story mod ZIPs.");
            }

            string path = Path.GetFullPath(configuredPath, directory);
            if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Expected a mod ZIP at '{path}'.");
            }

            using ZipArchive archive = ZipFile.OpenRead(path);
            ZipArchiveEntry entry = archive.GetEntry("modinfo.json")
                ?? throw new InvalidDataException($"'{path}' has no modinfo.json at the root.");
            using Stream reader = entry.Open();
            using JsonDocument metadata = JsonDocument.Parse(reader, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            if (metadata.RootElement.ValueKind != JsonValueKind.Object
                || !metadata.RootElement.TryGetProperty("modid", out JsonElement idProperty)
                || idProperty.ValueKind != JsonValueKind.String
                || idProperty.GetString() is not { Length: > 0 } modId
                || !modId.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
                || modId is "game" or "survival" or "creative" or Protocol.ProbeModId)
            {
                throw new InvalidDataException($"'{path}' must declare a valid, non-reserved lowercase mod ID.");
            }

            return new Package(path, modId);
        }

        private static async Task<ScenarioResult> RunScenarioAsync(string name, Package[] packages, Check[] checks, string outputDirectory,
            string gameDirectory, string probeAssembly, TimeSpan timeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string scenarioDirectory = Path.Combine(outputDirectory, name);
            string modsDirectory = Path.Combine(scenarioDirectory, "Mods");
            string probeDirectory = Path.Combine(modsDirectory, Protocol.ProbeModId);
            Directory.CreateDirectory(probeDirectory);
            File.Copy(probeAssembly, Path.Combine(probeDirectory, ProbeAssemblyName));
            await File.WriteAllTextAsync(Path.Combine(probeDirectory, "modinfo.json"), ProbeModInfo, cancellationToken);
            foreach (Package package in packages)
            {
                File.Copy(package.Path, Path.Combine(modsDirectory, package.ModId + ".zip"));
            }

            string requestPath = Path.Combine(scenarioDirectory, "request.json");
            string resultPath = Path.Combine(scenarioDirectory, "probe-result.json");
            await WriteJsonAsync(requestPath, new ProbeRequest([.. packages.Select(package => package.ModId)], checks), cancellationToken);

            int port;
            using (TcpListener portFinder = new(IPAddress.Loopback, 0))
            {
                portFinder.Start();
                port = ((IPEndPoint)portFinder.LocalEndpoint).Port;
            }

            ProcessStartInfo start = new(ServerExecutable(gameDirectory))
            {
                WorkingDirectory = gameDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true
            };
            foreach (string argument in new[] { "--dataPath", scenarioDirectory, "--ip", "127.0.0.1", "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture), "--reducedthreads" })
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment[Protocol.RequestVariable] = requestPath;
            start.Environment[Protocol.ResultVariable] = resultPath;
            Console.WriteLine($"Running {name} with {string.Join(", ", packages.Select(package => package.ModId))}.");
            await using FileStream output = new(Path.Combine(scenarioDirectory, "server.stdout.log"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            await using FileStream errors = new(Path.Combine(scenarioDirectory, "server.stderr.log"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using Process process = Process.Start(start) ?? throw new InvalidDataException("The Vintage Story server could not be started.");
            Task outputCopy = process.StandardOutput.BaseStream.CopyToAsync(output, cancellationToken);
            Task errorCopy = process.StandardError.BaseStream.CopyToAsync(errors, cancellationToken);

            try
            {
                Stopwatch timer = Stopwatch.StartNew();
                while (!File.Exists(resultPath) && !process.HasExited && timer.Elapsed < timeout)
                {
                    await Task.Delay(200, cancellationToken);
                }

                if (!File.Exists(resultPath))
                {
                    string failure = process.HasExited
                        ? $"Server exited with code {process.ExitCode} before the compatibility probe completed."
                        : $"Compatibility probe did not complete within {timeout.TotalSeconds} seconds.";
                    Console.WriteLine($"FAIL {name}. {failure} See {scenarioDirectory}.");
                    return new ScenarioResult(name, false, failure, null);
                }

                ProbeResult result = JsonSerializer.Deserialize<ProbeResult>(await File.ReadAllTextAsync(resultPath, cancellationToken), Protocol.Json)
                    ?? throw new InvalidDataException("The compatibility probe returned an empty result.");
                foreach (CheckResult check in result.Checks)
                {
                    Console.WriteLine($"  {(check.Passed ? "PASS" : "FAIL")} {check.Description}. {check.Detail}");
                }

                return new ScenarioResult(name, result.Checks.Length > 0 && result.Checks.All(check => check.Passed), null, result);
            }
            finally
            {
                await StopServerAsync(process);
                await Task.WhenAll(outputCopy, errorCopy);
            }
        }

        private static string ServerExecutable(string gameDirectory)
        {
            string executable = Path.Combine(gameDirectory, OperatingSystem.IsWindows() ? "VintagestoryServer.exe" : "VintagestoryServer");
            return File.Exists(executable) ? executable
                : throw new InvalidDataException($"Vintage Story server launcher not found at '{executable}'.");
        }

        private static async Task StopServerAsync(Process process)
        {
            if (process.HasExited)
            {
                return;
            }

            using CancellationTokenSource gracefulShutdown = new(TimeSpan.FromSeconds(4));
            try
            {
                await process.StandardInput.WriteLineAsync("/stop".AsMemory(), gracefulShutdown.Token);
                await process.StandardInput.FlushAsync(gracefulShutdown.Token);
                await process.WaitForExitAsync(gracefulShutdown.Token);
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (InvalidOperationException) when (process.HasExited)
                    {
                    }
                }

                await process.WaitForExitAsync();
            }
        }

        private static Task WriteJsonAsync<T>(string path, T value, CancellationToken cancellationToken) => File.WriteAllTextAsync(path, JsonSerializer.Serialize(value, Protocol.Json), cancellationToken);

        private sealed record Manifest
        {
            public required string Mod { get; init; }
            public required string With { get; init; }
            public string[]? Support { get; init; }
            public Check[]? Checks { get; init; }
            public Check[]? BaselineChecks { get; init; }
            public Check[]? CombinedChecks { get; init; }
            public int TimeoutSeconds { get; init; } = 120;
        }

        private sealed record Package(string Path, string ModId);
        private sealed record ScenarioResult(string Scenario, bool Passed, string? Failure, ProbeResult? Result);
    }
}
