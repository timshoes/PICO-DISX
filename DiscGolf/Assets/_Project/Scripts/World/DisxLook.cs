using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// The visual-quality settings added in the 30 Dec pass, one part per area, each in its own file
    /// (DisxLook.Lighting.cs, .Foliage.cs, .Water.cs, .Feel.cs). Each part clamps its own recipe
    /// fields (in WorldRecipe.&lt;Area&gt;.cs) and sets its own shader globals. WorldLight calls Apply
    /// whenever it sets up the sky. A part that does not exist yet simply does nothing.
    /// </summary>
    public static partial class DisxLook
    {
        public static void Apply(WorldRecipe r)
        {
            if (r == null) return;
            Lighting(r);
            Foliage(r);
            Water(r);
            Feel(r);
        }

        static partial void Lighting(WorldRecipe r);
        static partial void Foliage(WorldRecipe r);
        static partial void Water(WorldRecipe r);
        static partial void Feel(WorldRecipe r);
    }
}
