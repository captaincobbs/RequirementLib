# RequirementLib

RequirementLib adds mod-presence conditions to Vintage Story JSON assets and exposes compatibility metadata for other mods. This release targets Vintage Story 1.22 and .NET 10.

## Quick download

Get `RequirementLib-Starter.zip` alongside the mod ZIP for the same RequirementLib release. Extract it and open `RequirementLibStarter.csproj` in Visual Studio to get started. The ZIP includes the compile-time RequirementLib DLL, the dependency declaration, and an example `ModSystem`. Install the RequirementLib mod ZIP separately in Vintage Story to run your project.

The [starter project](RequirementLib.Starter/) lives in this solution. To regenerate the download after editing it, run `./build.ps1 --target=PackageStarter` in PowerShell or `bash ./build.sh --target=PackageStarter` in Bash. The regular release build also writes it to `Releases/RequirementLib-Starter.zip`. Both commands package the current DLL and set the matching dependency version automatically.

## Projects

- `RequirementLib.RequirementLib` builds the mod and keeps the `RequirementLib.dll` assembly name.
- `RequirementLib.Starter` is the mod project behind the starter download.
- `RequirementLib.CompatibilityRunner` runs compatibility scenarios. See its [README](RequirementLib.CompatibilityRunner/README.md).
- `RequirementLib.CompatibilityProbe` is the test mod that the runner installs in its temporary server instances.

## Conditional JSON assets

Add RequirementLib to your mod's existing `dependencies` in `modinfo.json`.

```json
{
  "dependencies": {
    "game": "1.22.0",
    "requirementlib": "0.3.0"
  }
}
```

Put `requiresMods` on the JSON object you want to include conditionally. This works across the game's registered JSON asset categories, including other mods' custom JSON assets loaded through the game asset manager.

```json
{
  "code": "special-tool",
  "requiresMods": {
    "allOf": ["tooling"],
    "anyOf": ["metalworking", "woodworking"],
    "noneOf": ["legacytools"]
  }
}
```

| Group | Requirement |
| --- | --- |
| `allOf` | Every listed mod must be enabled. |
| `anyOf` | At least one listed mod must be enabled. |
| `noneOf` | Every listed mod must be absent or disabled. |

Omit any group you do not need. When you include several groups, they must all pass. Empty `allOf` and `noneOf` groups pass. An empty `anyOf` group fails. Use lowercase mod IDs as they appear in `modinfo.json`.

- A failed root object hides the entire file from the game's asset lookup and category scans.
- A failed array entry disappears. Remaining entries keep their relative order.
- A failed object under a named property removes that property. The containing object remains.
- A retained object loses its `requiresMods` field before consumers read it.
- Strings, numbers, booleans, and null remain valid JSON values. To gate a value, place the condition on an enclosing object.
- Malformed conditions skip the affected object and log its asset location and JSON path. A JSON document that cannot be parsed is left for the owning loader to handle, with a warning if RequirementLib tried to process it.

Existing RequirementLib prototype syntax also works. A string checks one mod, a bare array checks all listed mods, and `all`, `any`, and `none` are aliases.

### Version requirements

A group can mix bare mod IDs with selectors that specify an inclusive minimum, an exclusive maximum, or both. Version bounds use semantic versions.

```json
{
  "requiresMods": {
    "allOf": ["tooling", { "modid": "bricklayers", "minimumVersion": "3.0.0", "maximumVersionExclusive": "4.0.0" }]
  }
}
```

A selector matches when the enabled mod version falls within its bounds. In `noneOf`, a matching version excludes the content. Use a bare ID in `noneOf` to exclude every version. For the example above, `3.0.0` matches and `4.0.0` is outside the range.

### Explain a requirement

Add `"traceRequiresMods": true` alongside an asset or patch operation's `requiresMods` field to log its decision during startup. The log includes the asset and JSON path, the result of each group, and each candidate's availability or version result. This traces RequirementLib's condition only. Vanilla can still skip or reject a patch under its own rules. C# callers can use `Requirements.Explain(definition)` to get the same structured decision for an unfiltered JSON object.

### JSON patches

Put `requiresMods` on individual patch operations in the usual patch array. RequirementLib filters those operations before the vanilla patch loader runs. For other assets, RequirementLib filters the final document after the vanilla patches run. This preserves original array indexes during patching and lets patch values introduce conditional objects. Patches that target a file later removed by a root condition can still run against that file before it is removed.

A condition on the whole object in the `value` of an `add`, `replace`, or `addMerge` operation skips that operation when the condition fails. This preserves the old value on a skipped replacement. Conditions on nested values are applied to the resulting asset after patching.

Put a patch file under `assets/<yourmod>/patches/requirementlib-late/` when an integration needs to run after ordinary patch files. Use `requiresMods.allOf` to limit it to the relevant combination. Vintage Story applies these files in the same patch pass, so its native `dependsOn`, world conditions, and side rules still work. Operations run in file order. Late files run by asset domain, then path. Use late patches to resolve specific, known overlaps.

RequirementLib uses the enabled mods on the current side. It filters language files when the translation loader reads them from their asset origins. In a language file, put the condition on the root object. Restart the game or server to reevaluate changed conditions. Code that reads JSON directly from disk, world configuration files, and consumers that load assets before RequirementLib's asset phase can call `ModRequirements.FilterAsset` themselves.

## Compatibility metadata

Add these fields at the top level of an ordinary folder or ZIP mod's `modinfo.json`.

```json
{
  "incompatibilities": [
    "legacytools",
    {
      "modid": "clayoverhaul",
      "minimumVersion": "2.0.0",
      "maximumVersionExclusive": "2.5.0",
      "reason": "Both mods replace the same clay recipe output."
    }
  ],
  "optionalDependencies": ["metalworking", "woodworking"]
}
```

Optional dependencies take arrays of mod IDs. Incompatibilities accept bare IDs and objects with a mod ID, optional version bounds, and an optional reason. A versioned warning appears only when the enabled mod matches the bounds. C# mods can read `IncompatibilityDetails` for the ranges and reasons, or `Incompatibilities` for the declared IDs. `discretionaryDependencies` is accepted as an alias and merged with `optionalDependencies`. RequirementLib logs a warning when two mods involved in a declared incompatibility are enabled. Optional dependencies declare available integrations. Both fields are advisory. Vanilla still controls mandatory dependencies and load order through its regular mod metadata and API.

From a C# mod that references RequirementLib, query the metadata in `AssetsLoaded` or any later phase.

```csharp
RequirementLibModSystem requirementLibrary = api.ModLoader.GetModSystem<RequirementLibModSystem>();
ModCompatibilityMetadata metadata = requirementLibrary.GetMetadata("examplemod");

foreach (string modId in metadata.OptionalDependencies)
{
    if (requirementLibrary.Requirements.IsEnabled(modId))
    {
        api.Logger.Notification($"Optional integration available for {modId}.");
    }
}
```

The types live in the `RequirementLib` namespace. `GetMetadata` returns empty lists for unknown or disabled mods and mods without the fields. `Requirements.GetEnabledVersion` returns the enabled mod version when the evaluator is backed by the game mod loader. Compiled mods should reference the library DLL at build time and declare the mod dependency without bundling a second DLL.

## Integrations from a ModSystem

Get `RequirementLibModSystem.Integrations` in `Start()` or later. For an optional feature that needs only an enabled mod and possibly a version, call `WhenAvailable` from the lifecycle phase where your feature can safely initialize.

```csharp
public override void Start(ICoreAPI api)
{
    IntegrationRegistry integrations = api.ModLoader.GetModSystem<RequirementLibModSystem>().Integrations;
    IntegrationRegistration registration = integrations.WhenAvailable(
        this, "bricklayers", "3.0.0", () => RegisterBricklayersIntegration(api));

    if (registration.Status.State != IntegrationState.Initialized)
    {
        api.Logger.Debug(registration.Status.Message);
    }
}
```

`WhenAvailable` runs immediately when the requirements pass. `GetStatus` checks availability without running a callback. The registration's status can explain a missing mod, an insufficient or invalid version, a failed callback, or successful initialization.

When another mod owns an API that may initialize later, subscribe to it by mod ID, service name, and shared contract type. Publish the service once it is ready.

```csharp
// Consumer
_recipeIntegration = integrations.WhenServiceReady<IRecipeIntegration>(
    this, "exampleprovider", "recipes", service => service.RegisterRecipes());

// Provider, after initializing the service
integrations.PublishService<IRecipeIntegration>(this, "recipes", recipeService);
```

The callback runs once whether registration or publication comes first. It runs on the game thread at publication, or immediately if the service is already available. Both mods must use the same contract type from a shared assembly. A waiting registration can be disposed to cancel it. The client and server each have their own registry. Consumer and provider must use the same side, and the provider should publish early enough for the feature it supplies.

Keep mandatory dependencies in `modinfo.json`. A mod calling these C# APIs should declare RequirementLib itself as a dependency.

## Check content and look up services

Use `RequirementLibModSystem.Content` to query `HasAsset`, `HasItem`, `HasBlock`, or `HasGridRecipe` by `AssetLocation`. Call these after the asset or registry you need is ready on the current side. A grid recipe check uses its registered name. Server code can check all four in `StartServerSide`.

For an optional API you need on demand, use `Integrations.TryGetService<TService>(modId, serviceName, out service)`. It succeeds once the provider publishes that exact name and contract, and returns false while the service is absent. Use `GetStatusInRange` or `WhenAvailableInRange` with a `ModVersionRange` when your integration also needs an exclusive upper bound.

## Build and launch

Set `VINTAGE_STORY` to the game installation directory before opening Visual Studio. Set `RequirementLib` as the startup project and select **Client** or **Server**. The profiles launch the installed game with the active configuration's development mod folder.

Run `./build.ps1` in PowerShell or `bash ./build.sh` in Bash to build and package the release through Cake. The mod ZIP is written to `Releases/`. Use `--configuration=Debug` to package a debug build.

## Tests

Use **Test Explorer → Run All** or run:

```sh
dotnet test RequirementLib.Tests/RequirementLib.Tests.csproj
```

These NUnit tests cover requirement evaluation, conditional JSON patch filtering, version boundaries, and integration callback behavior. They need the game API assemblies at `VINTAGE_STORY` and run entirely in process.

Run the dedicated-server patch suite separately:

```sh
dotnet run --project RequirementLib.PatchTests/RequirementLib.PatchTests.csproj
```

See [the patch matrix README](RequirementLib.PatchTests/README.md) to compare versions.
