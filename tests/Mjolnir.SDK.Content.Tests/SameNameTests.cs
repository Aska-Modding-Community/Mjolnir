using Xunit;

namespace Mjolnir.SDK.Content.Tests;

/// <summary>
/// A name the game gives both a recipe and the item it makes (<c>Item_Materials_LinenThread</c>): asked for as an item
/// (a recipe's part, an item to give, a base item) it is the item, whichever stands first; asked for as a recipe it is
/// the recipe.
/// </summary>
public sealed class SameNameTests
{
    private sealed record Entry(string Kind, bool IsRecipe);

    private static readonly Entry Recipe = new("recipe", true);
    private static readonly Entry Thread = new("thread", false);
    private static readonly Entry Other = new("other", false);

    [Fact]
    public void TheItemIsTakenOverTheRecipeBeforeIt() =>
        Assert.Same(Thread, SameName.Item([Recipe, Thread], e => e.IsRecipe));

    [Fact]
    public void TheFirstItemIsTaken() =>
        Assert.Same(Thread, SameName.Item([Thread, Recipe, Other], e => e.IsRecipe));

    [Fact]
    public void ANameOnlyARecipeHasIsTheRecipe() =>
        Assert.Same(Recipe, SameName.Item([Recipe], e => e.IsRecipe));

    [Fact]
    public void NoEntryIsNull() =>
        Assert.Null(SameName.Item(System.Array.Empty<Entry>(), e => e.IsRecipe));

    [Fact]
    public void TheRecipeIsFoundByItsType() =>
        Assert.Same(Recipe, SameName.First([Thread, Recipe], e => e.IsRecipe ? e : null));

    [Fact]
    public void NoEntryOfTheTypeIsNull() =>
        Assert.Null(SameName.First([Thread, Other], e => e.IsRecipe ? e : null));
}
