# RequirementLib

RequirementLib lets your Vintage Story mod add recipes, items, blocks, and patches when another mod is enabled. If a recipe uses an ingredient from another mod, put the condition on that recipe so players without the other mod can still use the rest of yours. JSON-only mods can do this without writing C#.

If you maintain several integrations, you can target specific versions, warn about known conflicts, and test the combinations you support on a dedicated server. C# mods can also wait for another mod to publish an API before using it.

Targets Vintage Story 1.22 and .NET 10.

## Major Features

| Goal | Where to start |
| --- | --- |
| Load a recipe, item, or part of a JSON file only with certain mods | [Conditional JSON assets](#conditional-json-assets) |
| Change another mod's content only when the right combination is enabled | [Conditional JSON patches](#json-patches) |
| Tell players which integrations are optional or which mods conflict | [Compatibility metadata](#compatibility-metadata) |
| Run C# code when an optional mod or its API is ready | [Integrations from a ModSystem](#integrations-from-a-modsystem) |
| Find out why a condition failed | [Requirement diagnostics](#explain-a-requirement) |
| Test the same mod combination again after an update | [Test a mod combination](#test-a-mod-combination) |
| Download the quick start project | [Download](https://github.com/captaincobbs/RequirementLib/archive/refs/heads/starter-project.zip) |

## Quick start guide (content mods)

1. Install RequirementLib in Vintage Story.
2. Add `"requirementlib": "0.4.0"` to the existing `dependencies` object in your mod's `modinfo.json`.
3. Add this field to the existing JSON object for the recipe you want to make optional.

```json
{
  "requiresMods": {
    "allOf": ["bricklayers"]
  }
}
```

This example shows the field to add to a recipe. Keep the rest of your recipe, including its ingredients and output. With Bricklayers enabled, the recipe can load. With Bricklayers absent or disabled, RequirementLib skips the recipe. Use the mod ID from the other mod's `modinfo.json`.

For a first check, restart Vintage Story with Bricklayers enabled and again with it disabled. Add `"traceRequiresMods": true` next to `requiresMods` to see the decision in the startup log.

## Quick guide (C# mods)

Get `RequirementLib-Starter.zip` alongside the mod ZIP for the same RequirementLib release. Extract it and open `RequirementLibStarter.csproj` in Visual Studio to get started. The ZIP includes the compile-time RequirementLib DLL, the dependency declaration, and an example `ModSystem`. Install the RequirementLib mod ZIP separately in Vintage Story to run your project.

The repository includes the [starter project](RequirementLib.Starter/) and its setup instructions. To regenerate the download after editing it, run `./build.ps1 --target=PackageStarter` in PowerShell or `bash ./build.sh --target=PackageStarter` in Bash. The regular release build also writes it to `Releases/RequirementLib-Starter.zip`. Both commands package the current DLL and set the matching dependency version automatically.

## Conditional JSON assets

Add RequirementLib to your mod's existing `dependencies` in `modinfo.json`.

```json
{
  "dependencies": {
    "game": "1.22.0",
    "requirementlib": "0.4.0"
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

Skip any group you do not need. When you include several groups, they must all pass. Empty `allOf` and `noneOf` groups pass. An empty `anyOf` group fails. Use lowercase mod IDs as they appear in `modinfo.json`.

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

Put `requiresMods` on individual patch operations in the usual patch array.

Here is a patch you could put in `assets/myclaymod/patches/bricklayers-recipe.json`. It changes the output quantity of an existing recipe when Bricklayers is enabled. Replace the asset location and JSON path with the ones you want to patch.

```json
[
  {
    "op": "replace",
    "file": "myclaymod:recipes/grid/clay-tools.json",
    "path": "/output/quantity",
    "value": 2,
    "requiresMods": {
      "allOf": ["bricklayers"]
    }
  }
]
```

With Bricklayers disabled, the patch is skipped and the recipe keeps its original quantity.

RequirementLib filters those operations before the vanilla patch loader runs. For other assets, RequirementLib filters the final document after the vanilla patches run. This preserves original array indexes during patching and lets patch values introduce conditional objects. Patches that target a file later removed by a root condition can still run against that file before it is removed.

A condition on the whole object in the `value` of an `add`, `replace`, or `addMerge` operation skips that operation when the condition fails. This preserves the old value on a skipped replacement. Conditions on nested values are applied to the resulting asset after patching.

Put a patch file under `assets/<yourmod>/patches/requirementlib-late/` when an integration needs to run after ordinary patch files. Use `requiresMods.allOf` to limit it to the relevant combination. Vintage Story applies these files in the same patch pass, so its native `dependsOn`, world conditions, and side rules still work. Operations run in file order. Late files run by asset domain, then path. Use late patches to resolve specific, known overlaps.

RequirementLib uses the enabled mods on the current side. It filters language files when the translation loader reads them from their asset origins. In a language file, put the condition on the root object. Restart the game or server to reevaluate changed conditions. Code that reads JSON directly from disk, world configuration files, and consumers that load assets before RequirementLib's asset phase can call `ModRequirements.FilterAsset` themselves.

### Custom JSON loaders

If your mod decides when a requirement should be checked, call `DeferAssetFiltering(path, domain)` during `Start`. A trailing slash matches a folder, and omitting the domain matches that path across mods. Ordinary JSON patches still run on the selected files.

In your loader, call `Requirements.Matches(entry["requiresMods"])` when you need the result. An absent condition passes. This lets you keep the condition for a later interaction or let a player setting override an optional requirement.

## Compatibility metadata

Keep mods your project needs to load under `dependencies`. Use `optionalDependencies` to document integrations and `incompatibilities` to warn about combinations you have verified.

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

## Test a mod combination

Use the [Compatibility Runner](RequirementLib.CompatibilityRunner/README.md) when you want to answer a specific question about two mods. For example, check that a recipe keeps its original output with your mod alone and produces two items when Bricklayers is enabled.

1. Copy the [example manifest](RequirementLib.CompatibilityRunner/compatibility.example.json) and point `mod` and `with` at the two local mod ZIPs. List shared dependencies in `support`, including RequirementLib if your mod depends on it.
2. Add `baselineChecks` for your mod on its own and `combinedChecks` for the two mods together. The runner can check effective JSON asset values and whether items or blocks are registered.
3. Set `VINTAGE_STORY` to your game installation, then run this from the repository root.

```sh
dotnet run --project RequirementLib.CompatibilityRunner -- path/to/compatibility.json
```

The runner starts a fresh dedicated server for each scenario and saves a summary and logs beside the manifest. Keep the manifest so you can rerun the same checks after updating either mod. Client behavior and gameplay beyond the startup checks need separate testing.

## Troubleshooting

| What you see | What to check |
| --- | --- |
| A recipe loads or disappears unexpectedly | Check the mod ID in the other mod's `modinfo.json`, confirm the mod is enabled on the relevant side, and use `traceRequiresMods` to see what matched. |
| A patch still does not apply even though its requirement passed | Check the vanilla patch log, target asset, path, and any native patch conditions. RequirementLib reports its own condition result. |
| After updating the source, C# reports that `Matches` or `DeferAssetFiltering` is missing | These APIs require 0.4.0. Verify the project or DLL reference points at a 0.4.0 build, then rebuild your solution. Install the matching mod release in the game. |

## Repository projects

- [RequirementLib](RequirementLib/) builds the mod and its `RequirementLib.dll` assembly.
- [RequirementLib.CompatibilityRunner](RequirementLib.CompatibilityRunner/) launches the compatibility scenarios.
- [RequirementLib.CompatibilityProbe](RequirementLib.CompatibilityProbe/) is the test mod the runner installs into each temporary server.
- [RequirementLib.Tests](RequirementLib.Tests/) runs the NUnit tests.

## Build and launch

Set `VINTAGE_STORY` to the game installation directory before opening Visual Studio. Set `RequirementLib` as the startup project and select **Client** or **Server**. The profiles launch the installed game with the active configuration's development mod folder.

Run `./build.ps1` in PowerShell or `bash ./build.sh` in Bash to build and package the release through Cake. The mod ZIP is written to `Releases/`. Use `--configuration=Debug` to package a debug build.

## Unit tests

From the repository root, run the NUnit project directly.

```sh
dotnet test RequirementLib.Tests/RequirementLib.Tests.csproj
```

To run the same tests in Visual Studio, add the test project to your solution and use **Run All** in Test Explorer.

These NUnit tests cover requirement evaluation, conditional JSON patch filtering, version boundaries, and integration callback behavior. They need the game API assemblies at `VINTAGE_STORY` and run entirely in process.
