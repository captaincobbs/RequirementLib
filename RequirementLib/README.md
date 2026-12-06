# RequirementLib

RequirementLib adds mod-presence conditions to Vintage Story JSON assets and exposes compatibility metadata for other mods. This release targets Vintage Story 1.22 and .NET 10.

## Conditional JSON assets

Add RequirementLib to your mod's existing `dependencies` in `modinfo.json`.

```json
{
  "dependencies": {
    "game": "1.22.0",
    "requirementlib": "0.1.0"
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

### JSON patches

Put `requiresMods` on individual patch operations in the usual patch array. RequirementLib filters those operations before the vanilla patch loader runs. For other assets, RequirementLib filters the final document after the vanilla patches run. This preserves original array indexes during patching and lets patch values introduce conditional objects. Patches that target a file later removed by a root condition can still run against that file before it is removed.

RequirementLib uses the enabled mods on the current side. It filters language files when the translation loader reads them from their asset origins. In a language file, put the condition on the root object. Restart the game or server to reevaluate changed conditions. Code that reads JSON directly from disk, world configuration files, and consumers that load assets before RequirementLib's asset phase can call `ModRequirements.FilterAsset` themselves.

## Compatibility metadata

Add these fields at the top level of an ordinary folder or ZIP mod's `modinfo.json`.

```json
{
  "incompatibilities": ["legacytools"],
  "optionalDependencies": ["metalworking", "woodworking"]
}
```

These fields take arrays of mod IDs. `discretionaryDependencies` is accepted as an alias and merged with `optionalDependencies`. RequirementLib logs a warning when two mods involved in a declared incompatibility are enabled. Optional dependencies declare available integrations. Both fields are advisory. Vanilla still controls mandatory dependencies and load order through its regular mod metadata and API.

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

## Build

Set `VINTAGE_STORY` to the Vintage Story installation directory and run `dotnet build -c Release`. To package the result, place `RequirementLib.dll` and `modinfo.json` at the root of the mod ZIP. The game provides the other referenced assemblies.
