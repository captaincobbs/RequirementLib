using RequirementLib;

using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace RequirementLibStarter
{
    public sealed class StarterModSystem : ModSystem
    {
        public override void StartServerSide(ICoreServerAPI api)
        {
            // Get the requirement mod library
            RequirementLibModSystem requirementLibrary = api.ModLoader.GetModSystem<RequirementLibModSystem>();
            api.Logger.Notification($"{Mod.Info.Name}: RequirementLib startup example loaded.");

            // Check if a mod is available
            requirementLibrary.Integrations.WhenAvailable(this, "example", () =>
            {
                // What should happen if the mod you want is available
                api.Logger.Notification($"{Mod.Info.Name}: example integration is available.");
            });
        }
    }
}
