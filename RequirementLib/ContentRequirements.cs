using System;
using System.Linq;

using Vintagestory.API.Common;

namespace RequirementLib
{
    /// <summary>Checks content on the current side after the caller's required assets or registries have loaded.</summary>
    public sealed class ContentRequirements
    {
        private readonly ICoreAPI _api;

        internal ContentRequirements(ICoreAPI api)
        {
            ArgumentNullException.ThrowIfNull(api);
            _api = api;
        }

        public bool HasAsset(AssetLocation location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return _api.Assets.TryGet(location, loadAsset: false) is not null;
        }

        public bool HasItem(AssetLocation code)
        {
            ArgumentNullException.ThrowIfNull(code);
            return _api.World.GetItem(code) is not null;
        }

        public bool HasBlock(AssetLocation code)
        {
            ArgumentNullException.ThrowIfNull(code);
            return _api.World.GetBlock(code) is not null;
        }

        public bool HasGridRecipe(AssetLocation name)
        {
            ArgumentNullException.ThrowIfNull(name);
            return _api.World.GridRecipes?.Any(recipe => name.Equals(recipe.Name)) == true;
        }
    }
}
