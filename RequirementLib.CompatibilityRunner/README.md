# RequirementLib Compatibility Runner

Run a Vintage Story mod on a fresh dedicated server twice. The baseline includes your mod and any shared dependencies. The combined run adds the suspected conflicting mod. The runner verifies the enabled mod set and checks the outcome you declare in JSON.

## Run

Point `VINTAGE_STORY` at your Vintage Story installation. From the solution folder, build and run with the .NET 10 SDK or newer:

```shell
dotnet run --project RequirementLib.CompatibilityRunner -- path/to/compatibility.json
```

Copy `compatibility.example.json` to start a manifest. Edit the two ZIP paths and replace the sample targets with your own. Paths are relative to the manifest and can also be absolute. Use `support` for shared mod dependencies, including RequirementLib if your mod uses it. The runner works with locally available ZIPs and standalone Vintage Story installations. Windows has been verified on Vintage Story 1.22.7.

## Write checks

| Check | Manifest fields |
| --- | --- |
| A JSON asset is loaded | `target` with a domain-qualified asset path |
| A JSON asset or property is absent | `target`, `exists: false`, and an optional JSONPath `path` |
| A JSON value matches | `target`, `equals`, and an optional JSONPath `path` |
| An item or block is registered | `kind` set to `item` or `block`, and `target` with a domain-qualified registry code. Add `exists: false` to check absence. |

The default `kind` is `asset` and the default `exists` value is `true`. Use `equals: null` to assert an explicit JSON null. Use a JSONPath that selects a single token, such as `$.output.code` or `$.variants[0]`. A check against a recipe JSON file compares its effective asset after patches. Item and block checks query the live registries.

`checks` applies to both scenarios. Use `baselineChecks` or `combinedChecks` for assertions specific to one scenario. For example, an optional integration might require a gated item to be absent in the baseline and registered in the combined run. Leaving all check arrays empty runs the startup and enabled-mod checks alone. `timeoutSeconds` defaults to 120 and applies per scenario.

## Results

Each invocation creates a fresh directory under `compatibility-results` beside the manifest. `summary.json` contains the results of both scenarios. The scenario directories contain the probe reports and server logs. Each scenario uses a new save and binds its server to loopback.

Exit code 0 means both scenarios passed. Exit code 1 means a scenario failed or startup timed out. Exit code 2 means the runner could not set up or execute the suite. Exit code 130 means the run was cancelled.

A run tests the supplied mod versions, startup, and the assertions you wrote. Client rendering, player interactions, and other gameplay that needs a client or later server ticks still need their own tests. Use `incompatibilities` for conflicts you have confirmed and keep a manifest that reproduces the relevant behavior.
