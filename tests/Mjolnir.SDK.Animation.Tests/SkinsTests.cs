using System;
using System.Reflection;
using Xunit;

namespace Mjolnir.SDK.Animation.Tests;

/// <summary>Mods' skins: one object per name, names checked, non-mods refused, paths from the mod's folder.</summary>
public class ModSkinsTests
{
    private static readonly Assembly ModAssembly = typeof(ModSkinsTests).Assembly;

    private static ModSkins Registry(string? folder = @"C:\Game\Mjolnir\Mods\My") =>
        new(assembly => assembly == ModAssembly ? ("my.mod", folder) : null);

    [Fact]
    public void ASkinIsOneObjectPerNameWithItsFullNameAndPath()
    {
        var registry = Registry();
        var chest = registry.Add(ModAssembly, "chest", "bundles/t1_chest", "SM_Chest");
        Assert.Same(chest, registry.Add(ModAssembly, "chest", "bundles/t1_chest", "SM_Chest"));
        Assert.Same(chest, registry.Find("MY.MOD.CHEST"));
        Assert.Equal("my.mod.chest", chest.FullName);
        Assert.Equal("my.mod", chest.ModId);
        Assert.Equal("SM_Chest", chest.Asset);
        Assert.Equal(System.IO.Path.GetFullPath(@"C:\Game\Mjolnir\Mods\My\bundles\t1_chest"), chest.BundlePath);
        Assert.Throws<ArgumentException>(() => registry.Add(ModAssembly, "chest", "bundles/t1_chest", "SM_Other"));
        Assert.Null(registry.Find("my.mod.hood"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("chest guard")]
    [InlineData("chest.guard")]
    public void ANameIsLettersDigitsAndUnderscores(string name) =>
        Assert.Throws<ArgumentException>(() => Registry().Add(ModAssembly, name, "bundles/b", "A"));

    [Fact]
    public void OnlyAModAddsSkins() =>
        Assert.Throws<InvalidOperationException>(() => Registry().Add(typeof(object).Assembly, "chest", "bundles/b", "A"));
}

/// <summary>A worn skin: on until it is taken off or its character goes, shown or hidden only while on.</summary>
public class WornSkinTests
{
    private sealed class FakeWorn : IWornObject
    {
        public bool IsAlive { get; set; } = true;
        public bool IsVisible { get; set; } = true;
        public int Destroyed { get; private set; }

        public void Destroy()
        {
            Destroyed++;
            IsAlive = false;
        }
    }

    private static readonly ModSkin Skin = new("my.mod", "chest", @"C:\b", "A");

    [Fact]
    public void DisposingTakesItOffOnce()
    {
        var game = new FakeWorn();
        var worn = new WornSkin(Skin, game);
        Assert.True(worn.IsWorn);
        worn.Dispose();
        worn.Dispose();
        Assert.False(worn.IsWorn);
        Assert.Equal(1, game.Destroyed);
    }

    [Fact]
    public void ItIsOffWhenItsCharacterGoes()
    {
        var game = new FakeWorn();
        var worn = new WornSkin(Skin, game) { IsVisible = false };
        Assert.False(game.IsVisible);
        game.IsAlive = false; // the character was destroyed, and the skin with it
        Assert.False(worn.IsWorn);
        Assert.False(worn.IsVisible);
        worn.IsVisible = true;
        Assert.False(game.IsVisible);
        worn.Dispose();
        Assert.Equal(0, game.Destroyed);
    }
}

/// <summary>A skin's bones found on a character by their paths from the skeleton's root bone.</summary>
public class SkinBonesTests
{
    private static readonly string[] Dog =
    [
        "Dog", "Dog/Model", "Dog/Model/RigRoot", "Dog/Model/RigRoot/RigPelvis", "Dog/Model/RigRoot/RigPelvis/RigSpine1",
        "Dog/Model/RigRoot/RigPelvis/RigLBLeg1", "Dog/Model/Body",
    ];

    [Fact]
    public void BonesAreFoundUnderTheCharactersRootBone()
    {
        var (root, bones) = SkinBones.Map(["RigRoot/RigPelvis/RigSpine1", "RigRoot/RigPelvis/RigLBLeg1", "RigRoot/RigPelvis"], Dog);
        Assert.Equal(2, root);
        Assert.Equal([4, 5, 3], bones);
    }

    [Fact]
    public void TheShallowestRootBoneIsTheCharactersOwn()
    {
        // A copy of the skeleton deeper down (what equipment carries) is not the character's.
        string[] character = ["P", "P/Gear/master", "P/Gear/master/Bip001", "P/master", "P/master/Bip001"];
        var (root, bones) = SkinBones.Map(["master/Bip001"], character);
        Assert.Equal(3, root);
        Assert.Equal([4], bones);
    }

    [Fact]
    public void AnotherSkeletonHasNoneOrMissingBones()
    {
        Assert.Equal(-1, SkinBones.Map(["master/Bip001"], Dog).Root);
        var (root, bones) = SkinBones.Map(["RigRoot/RigPelvis/RigTail1"], Dog);
        Assert.Equal(2, root);
        Assert.Equal([-1], bones);
    }

    [Fact]
    public void TheCharacterMayBeItsRootBone()
    {
        string[] character = ["RigRoot", "RigRoot/RigPelvis"];
        Assert.Equal([1], SkinBones.Map(["RigRoot/RigPelvis"], character).Bones);
    }
}
