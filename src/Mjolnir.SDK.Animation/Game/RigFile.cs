using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Mjolnir.SDK.Animation;

/// <summary>What a skeleton written for the Mjolnir kit is in the game: the group the kit lays it out in.</summary>
internal enum RigKind
{
    /// <summary>A body the player plays.</summary>
    Character,
    /// <summary>A villager's body.</summary>
    Villager,
    /// <summary>A beast of the world: critters, deer, wolves, bears, pets.</summary>
    Animal,
    /// <summary>What fights the settlement: the undead and the hostile folk.</summary>
    Enemy,
}

/// <summary>
/// The file one skeleton is written to for the Mjolnir kit (<c>Mjolnir/ModKit/rigs/&lt;rig&gt;.rig</c>): plain text, a line per
/// bone with its path from the model's root and its pose, plus comment lines saying what the skeleton is (<c>kind</c>) and which
/// of the game's characters or creatures stand on it (<c>covers</c>). Only names and poses: no mesh or texture of the game is in
/// it. Comment lines are skipped by a reader that does not know them, so a file stays readable by an older kit.
/// </summary>
internal static class RigFile
{
    /// <summary>A bone as it is written: its path from the model's root and its pose there.</summary>
    public readonly record struct Bone(string Path, Vector3 Position, Quaternion Rotation);

    /// <summary>The text of one skeleton's file.</summary>
    public static string Text(string rig, RigKind kind, string? avatar, string rootMotion, IEnumerable<string> covers,
                              IReadOnlyList<Bone> bones, string source)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture,
            $"# Mjolnir rig {rig} (avatar {avatar}, root motion from '{rootMotion}'): the game's skeleton, written by Mjolnir.SDK.Animation for the Mjolnir kit\n");
        text.Append(CultureInfo.InvariantCulture, $"# kind: {kind.ToString().ToLowerInvariant()}\n");
        text.Append(CultureInfo.InvariantCulture, $"# covers: {string.Join(", ", covers)}\n");
        text.Append(CultureInfo.InvariantCulture,
            $"# path from the model's root | local position | local rotation (x y z w) | where the pose comes from: {source}\n");
        foreach (var (path, position, rotation) in bones)
            text.Append(CultureInfo.InvariantCulture,
                $"{path}|{position.x:R} {position.y:R} {position.z:R}|{rotation.x:R} {rotation.y:R} {rotation.z:R} {rotation.w:R}|{source}\n");
        return text.ToString();
    }

    /// <summary>Writes a skeleton's file only when it changed; true when it wrote it.</summary>
    public static bool WriteIfChanged(string folder, string rig, string text)
    {
        string path = System.IO.Path.Combine(folder, rig + ".rig");
        if (File.Exists(path) && File.ReadAllText(path) == text) return false;
        File.WriteAllText(path, text);
        return true;
    }

    /// <summary>
    /// The bone the model's skeleton hangs from, as the avatar names it (<c>master</c> on the people and most beasts,
    /// <c>RigRoot</c> on the deer and the dogs); null when the avatar names none or the model has no such child.
    /// </summary>
    public static Transform? SkeletonRoot(Animator animator, Transform root)
    {
        string name;
        try
        {
            name = animator.avatar != null ? animator.avatar.humanDescription.m_RootMotionBoneName ?? "" : "";
        }
        catch (Exception)
        {
            name = "";
        }
        if (name.Length == 0) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == name)
                return t;
        return null;
    }

    /// <summary>
    /// Every bone of the skeleton under <paramref name="skeleton"/>, by its path from <paramref name="root"/> (the model's root,
    /// what a clip names from), a parent before its children, a path taken twice kept once: the first of them, as Unity finds a
    /// child by its name.
    /// </summary>
    public static List<Bone> Bones(Transform root, Transform skeleton)
    {
        var bones = new List<Bone>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in skeleton.GetComponentsInChildren<Transform>(true))
        {
            string path = KitFiles.PathOf(root, t);
            if (taken.Add(path)) bones.Add(new Bone(path, t.localPosition, t.localRotation));
        }
        return bones;
    }

    /// <summary>Whether two skeletons are one: the same bones, each in the same pose.</summary>
    public static bool Same(IReadOnlyList<Bone> a, IReadOnlyList<Bone> b)
    {
        const float samePosition = 0.00001f; // 0.01 mm
        const float sameAngle = 0.01f;       // degrees
        if (a.Count != b.Count) return false;
        var bones = b.ToDictionary(x => x.Path, StringComparer.Ordinal);
        return a.All(x => bones.TryGetValue(x.Path, out var y)
                          && Vector3.Distance(x.Position, y.Position) <= samePosition
                          && Quaternion.Angle(x.Rotation, y.Rotation) <= sameAngle);
    }
}
