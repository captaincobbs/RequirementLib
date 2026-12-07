# RequirementLibStarter

This template targets Vintage Story 1.22 and .NET 10. The downloadable starter includes a build-time reference from the matching RequirementLib release. Install that release separately in Vintage Story's Mods folder when testing the starter.

## Create your mod

Open `RequirementLib.slnx` or `RequirementLibStarter.csproj` in Visual Studio to use the ZIP as a starting point. Give your mod a unique `modid` in `modinfo.json` and set the same ID in `<ModId>` in the project file. Rename the asset domain folder under `assets` to match, then update the name, authors, and description in `modinfo.json`.

You can also install the extracted folder as a .NET project template. Run these commands from the extracted starter folder:

```sh
dotnet new install .
dotnet new requirementlib-mod -n MyClayMod --mod-id myclaymod -o ../MyClayMod
```

This generates a new project with the assembly name, namespace, and asset domain set for your mod. Use a mod ID made of lowercase letters and digits.

## Build, debug, and package

1. Set `VINTAGE_STORY` to the installation directory containing `VintagestoryAPI.dll`.
2. Install RequirementLib in Vintage Story's Mods folder.
3. Build the project. In Visual Studio, select **Client** or **Server** to load the development build.
4. Run `dotnet build -c Release -t:PackageMod` from your mod project folder to create an installable ZIP in `Releases/`.

The starter includes a `ModSystem` that uses RequirementLib's optional integration API and a sample JSON asset gated on the placeholder mod ID `example`. Replace that ID in the asset and `StarterModSystem.cs` with the mod you want to integrate.

The reference at `references/RequirementLib.dll` stays out of your mod ZIP. When updating RequirementLib, replace the reference from the corresponding release and update the dependency version in `modinfo.json`.

## Maintain the starter branch

The starter lives on the `starter-project` branch. GitHub creates the download ZIP from that branch's committed files. When updating the starter for a new RequirementLib release, refresh `references/RequirementLib.dll` and the corresponding dependency version in `modinfo.json` together, then commit those changes on this branch.

Use the `PackageMod` command above to build an installable ZIP for your mod.
