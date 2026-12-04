using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mjolnir.SDK.Threading;
using UnityEngine;

namespace Mjolnir.SDK.Animation;

/// <summary>
/// Skinned meshes of a mod's own made on a skeleton of the game (armour, clothes, a harness), worn by a character so that
/// they bend with it: the Mjolnir kit builds each skinned mesh of a model file (an FBX from Blender skinned to a skeleton the
/// kit exported) into the mod's bundle as an asset named after the mesh's object, with its bind poses taken from the game's
/// skeleton at rest. Added in <see cref="Mod.OnLoad"/>; its bundle is loaded when it is first worn.
/// </summary>
/// <remarks>
/// A worn skin is shown on this machine only: a mod that dresses a character does so on every machine that runs it, as it
/// decides there (what the character wears is the mod's to keep and to send).
/// </remarks>
/// <example><code>
/// var chest = Skins.Add("chest", "bundles/t1_chest", "SM_DogArmor_T1_Chest");
/// // later, with the character's object (its skeleton under it):
/// WornSkin? worn = chest.Wear(dog.transform);
/// worn?.Dispose(); // takes it off
/// </code></example>
public static class Skins
{
    /// <summary>
    /// Adds a skin of the calling mod: the asset <paramref name="asset"/> (the skinned mesh's object name in the model file) in
    /// the AssetBundle <paramref name="bundle"/>, a file relative to the mod's folder, built by the Mjolnir kit.
    /// <paramref name="name"/> is letters, digits and underscores, unique among the mod's skins; its full name is
    /// <c>&lt;mod id&gt;.&lt;name&gt;</c> (<see cref="Find"/>). Adding the same name again gives the skin already added.
    /// </summary>
    /// <exception cref="ArgumentException">The name is not letters, digits and underscores, or it is taken by another asset.</exception>
    /// <exception cref="InvalidOperationException">The caller is not a mod.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static ModSkin Add(string name, string bundle, string asset) =>
        ModSkins.Shared.Add(CallingMod.Of(Assembly.GetCallingAssembly()), name, bundle, asset);

    /// <summary>A skin by its full name (<c>&lt;mod id&gt;.&lt;name&gt;</c>), null for none.</summary>
    public static ModSkin? Find(string fullName)
    {
        ArgumentNullException.ThrowIfNull(fullName);
        return ModSkins.Shared.Find(fullName);
    }

    /// <summary>The game's side, set by the module's start; null in tests.</summary>
    internal static ISkinSource? Game { get; set; }
}

/// <summary>A skin of a mod, added with <see cref="Skins.Add"/>: put it on a character with <see cref="Wear"/>.</summary>
public sealed class ModSkin
{
    internal ModSkin(string modId, string name, string bundlePath, string asset)
    {
        ModId = modId;
        Name = name;
        BundlePath = bundlePath;
        Asset = asset;
    }

    /// <summary>Its name among the mod's skins.</summary>
    public string Name { get; }

    /// <summary>The mod that added it.</summary>
    public string ModId { get; }

    /// <summary><c>&lt;mod id&gt;.&lt;name&gt;</c>.</summary>
    public string FullName => $"{ModId}.{Name}";

    /// <summary>The AssetBundle it is in (full path).</summary>
    public string BundlePath { get; }

    /// <summary>The skinned mesh's asset name in the bundle.</summary>
    public string Asset { get; }

    /// <summary>
    /// Puts the skin on a character: <paramref name="character"/> is the character's object or any object above its skeleton
    /// (the creature's, the player's), and the skin's bones are found under it by their paths from the skeleton's root bone
    /// (<c>RigRoot/RigPelvis/…</c>, <c>master/Bip001/…</c>), the one nearest to <paramref name="character"/> when several
    /// carry that name. The skin hangs under the character, so it goes with it; take it off with <see cref="WornSkin.Dispose"/>.
    /// Null when it cannot be worn, which is logged: off the main thread, the bundle or the asset missing, or the character
    /// without one of the skin's bones (another skeleton). Main thread.
    /// </summary>
    public WornSkin? Wear(Transform character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (!Dispatcher.IsMainThread)
        {
            SdkLog.Warn(ModSkins.Source, $"Skins: {FullName} is worn on the main thread only");
            return null;
        }
        if (Skins.Game is not { } game) return null;
        try
        {
            var worn = game.Wear(this, character, out string? why);
            if (worn == null) SdkLog.Warn(ModSkins.Source, $"Skins: {FullName} cannot be worn by {character.name}: {why}");
            return worn == null ? null : new WornSkin(this, worn);
        }
        catch (Exception e)
        {
            SdkLog.Error(ModSkins.Source, $"Skins: wearing {FullName} on {character.name} failed: {e}");
            return null;
        }
    }

    public override string ToString() => FullName;
}

/// <summary>A skin a character wears (<see cref="ModSkin.Wear"/>); disposing it takes it off.</summary>
public sealed class WornSkin : IDisposable
{
    private readonly IWornObject _worn;
    private bool _removed;

    internal WornSkin(ModSkin skin, IWornObject worn)
    {
        Skin = skin;
        _worn = worn;
    }

    /// <summary>The skin worn.</summary>
    public ModSkin Skin { get; }

    /// <summary>Whether it is still on: not taken off, and its character still in the world.</summary>
    public bool IsWorn => !_removed && _worn.IsAlive;

    /// <summary>Whether it is shown; it stays on while hidden. False once it is no longer worn. Main thread.</summary>
    public bool IsVisible
    {
        get => IsWorn && _worn.IsVisible;
        set
        {
            if (IsWorn) _worn.IsVisible = value;
        }
    }

    /// <summary>Takes the skin off; nothing when it is off already. Main thread.</summary>
    public void Dispose()
    {
        if (_removed) return;
        _removed = true;
        if (_worn.IsAlive) _worn.Destroy();
    }

    public override string ToString() => $"{Skin} worn";
}

/// <summary>The game's side of skins: one put on a character.</summary>
internal interface ISkinSource
{
    /// <summary>The skin put on the character, or null and why not. Main thread.</summary>
    IWornObject? Wear(ModSkin skin, Transform character, out string? why);
}

/// <summary>A skin on a character, as the game has it.</summary>
internal interface IWornObject
{
    bool IsAlive { get; }

    bool IsVisible { get; set; }

    void Destroy();
}

/// <summary>What mods added (no Unity: unit-tested), found by the calling assembly as a mod's content is.</summary>
internal sealed class ModSkins(Func<Assembly, (string Id, string? Folder)?> owner)
{
    public const string Source = "SDK.Animation";

    private readonly object _lock = new();
    private readonly Dictionary<string, ModSkin> _skins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The registry the public API fills.</summary>
    public static ModSkins Shared { get; } = new(ModAnimations.OwnerOf);

    public ModSkin Add(Assembly caller, string name, string bundle, string asset)
    {
        if (string.IsNullOrEmpty(name) || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new ArgumentException($"'{name}' is not a name of letters, digits and underscores", nameof(name));
        ArgumentException.ThrowIfNullOrWhiteSpace(bundle);
        ArgumentException.ThrowIfNullOrWhiteSpace(asset);
        var (modId, folder) = owner(caller) ?? throw new InvalidOperationException($"{caller.GetName().Name} is not a mod: only a mod adds skins");
        string path = folder == null ? bundle : Path.GetFullPath(Path.Combine(folder, bundle));
        lock (_lock)
        {
            string key = $"{modId}.{name}";
            if (_skins.TryGetValue(key, out var known))
            {
                if (string.Equals(known.BundlePath, path, StringComparison.OrdinalIgnoreCase) && known.Asset == asset) return known;
                throw new ArgumentException($"{key} is the asset '{known.Asset}' of {known.BundlePath} already", nameof(name));
            }
            var skin = new ModSkin(modId, name, path, asset);
            _skins[key] = skin;
            return skin;
        }
    }

    public ModSkin? Find(string fullName)
    {
        lock (_lock) return _skins.GetValueOrDefault(fullName);
    }
}

/// <summary>How a skin's bones are found on a character (no Unity: unit-tested).</summary>
internal static class SkinBones
{
    /// <summary>
    /// For each of the skin's bones (paths from its prefab's root, the first part the skeleton's root bone: <c>RigRoot/…</c>),
    /// the index among <paramref name="character"/>'s paths (from above the character, its own name first) of the bone at the
    /// same path under the character's shallowest object named as that root bone, -1 for none; and that root's index, -1
    /// when the character has none.
    /// </summary>
    public static (int Root, int[] Bones) Map(IReadOnlyList<string> skin, IReadOnlyList<string> character)
    {
        var bones = Enumerable.Repeat(-1, skin.Count).ToArray();
        if (skin.Count == 0) return (-1, bones);
        string rootName = skin[0].Split('/')[0];
        int root = -1, depth = int.MaxValue;
        for (int i = 0; i < character.Count; i++)
        {
            string path = character[i];
            int slash = path.LastIndexOf('/');
            if (path.AsSpan(slash + 1).SequenceEqual(rootName) && Depth(path) < depth)
            {
                root = i;
                depth = Depth(path);
            }
        }
        if (root < 0) return (-1, bones);
        var byPath = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < character.Count; i++) byPath.TryAdd(character[i], i);
        string prefix = character[root];
        for (int i = 0; i < skin.Count; i++)
        {
            int slash = skin[i].IndexOf('/');
            string under = slash < 0 ? prefix : prefix + skin[i].Substring(slash);
            if (skin[i].Split('/')[0] == rootName && byPath.TryGetValue(under, out int found)) bones[i] = found;
        }
        return (root, bones);
    }

    private static int Depth(string path) => path.Count(c => c == '/');
}
