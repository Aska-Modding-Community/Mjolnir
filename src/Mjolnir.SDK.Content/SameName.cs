using System;
using System.Collections.Generic;

namespace Mjolnir.SDK.Content;

/// <summary>
/// Which of the game's entries an asset name means when several share it. The game names some recipes exactly as the
/// item they make (<c>Item_Materials_LinenThread</c> is both the thread and the recipe for it), and its own recipes and
/// inventories hold the item; so a name asked for as an item is the first entry of it that is not a recipe, and only a
/// name nothing else has is the recipe.
/// </summary>
internal static class SameName
{
    /// <summary>The item <paramref name="entries"/> (all of one name, in the database's order) mean; null when empty.</summary>
    public static T? Item<T>(IReadOnlyList<T> entries, Func<T, bool> isRecipe) where T : class
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (!isRecipe(entries[i])) return entries[i];
        }
        return entries.Count > 0 ? entries[0] : null;
    }

    /// <summary>The first of <paramref name="entries"/> that is what <paramref name="cast"/> asks for; null when none is.</summary>
    public static TOut? First<T, TOut>(IReadOnlyList<T> entries, Func<T, TOut?> cast) where TOut : class
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (cast(entries[i]) is { } found) return found;
        }
        return null;
    }
}
