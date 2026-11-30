using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SandSailorStudio;
using SandSailorStudio.Inventory;
using SSSGame;
using UnityEngine;

namespace Mjolnir.SDK.Animation;

/// <summary>
/// The skeletons of the game's beasts and of what fights the settlement, for the Mjolnir kit, beside the people's
/// (<see cref="Rigs"/>). The roster is the item database: every entry that spawns an object carrying a
/// <c>Creature</c> is one of them — the critters, the deer, the wolves, the bears, the tame beasts, the draugar, the
/// skeletons, the wights, the crawlers, the jotuns and the hostile folk. A den has no skeleton of its own and is left out.
/// One file per skeleton: the creatures that share one (the eight draugar, the eleven skeletons) are written once, and the
/// file names every one of them. Only names and poses: no mesh or texture of the game leaves it.
/// </summary>
internal static class CreatureRigs
{
    private const int MinimumBones = 5;

    /// <summary>A skeleton written for the kit: its name, what it is, the creatures on it and its bones.</summary>
    public sealed record Skeleton(string Name, RigKind Kind, IReadOnlyList<string> Creatures, IReadOnlyList<RigFile.Bone> Bones);

    /// <summary>The creature skeletons written, once they are.</summary>
    public static IReadOnlyList<Skeleton> Skeletons { get; private set; } = [];

    /// <summary>
    /// Writes every creature skeleton into <paramref name="folder"/> (and its model when the kit's models are asked for);
    /// false while the item database is not loaded, so the caller looks again.
    /// </summary>
    public static bool ExportAll(string folder)
    {
        var database = GameManagers.Get<ItemDatabaseManager>()?.Database;
        var list = database?.CompleteItemInfoList?.itemInfoList;
        if (list == null || list.Count == 0) return false;

        var found = new List<Creature>();
        var skipped = new List<string>();
        for (int i = 0; i < list.Count; i++)
        {
            var info = list[i];
            var prefab = info != null ? info.spawnObject : null;
            if (prefab == null) continue;
            var creature = prefab.GetComponent<SSSGame.Creature>();
            if (creature == null) continue;
            var animator = prefab.GetComponentInChildren<Animator>(true);
            var root = animator != null ? (animator.avatarRoot ?? animator.transform) : null;
            var skeleton = animator != null && root != null ? RigFile.SkeletonRoot(animator, root) : null;
            if (animator == null || root == null || skeleton == null)
            {
                skipped.Add($"{prefab.name} ({(animator == null ? "no animator" : skeleton == null ? "no skeleton root bone" : "no model root")})");
                continue;
            }
            var bones = RigFile.Bones(root, skeleton);
            if (bones.Count < MinimumBones)
            {
                skipped.Add($"{prefab.name} ({bones.Count} bone(s))");
                continue;
            }
            found.Add(new Creature(KitFiles.Safe(prefab.name), prefab.GetComponent<Monster>() != null, Team(creature),
                                   creature.dataSheet != null && creature.dataSheet.faction == SSSGame.Combat.Faction.Undead,
                                   animator, prefab, root, skeleton.name, bones, Look(root)));
        }
        if (found.Count == 0)
        {
            SdkLog.Info(GameAnimations.Source, "Animations: the item database has no creature with a skeleton for the Mjolnir kit");
            Skeletons = [];
            return true;
        }

        // What fights the settlement: the game's monsters and the undead, and any creature on a team one of them fights for
        // (the wight boss, which the game's own data leaves neutral, stands on the wights' team 6). A tame beast is on the
        // settlement's own team, so it stays a beast.
        var hostileTeams = found.Where(c => c.Monster || c.Undead).Select(c => c.Team).Where(t => t != 0).ToHashSet();

        // The creatures that share a skeleton **and look alike** are written once, under the plainest name among them, which
        // also says what the skeleton is: the dog's is a beast's, though the hostile dog shares it. The look counts because the
        // kit shows the models: the male kyckling has the female's skeleton and a model of its own, and merging by the skeleton
        // alone left it out of the kit (the user saw it, 2026-11-30).
        var rigs = new List<(Creature First, List<Creature> All)>();
        foreach (var creature in found.OrderBy(c => c.Name.Length).ThenBy(c => c.Name, StringComparer.Ordinal))
        {
            var same = rigs.FirstOrDefault(r => r.First.SkeletonRoot == creature.SkeletonRoot
                                                && string.Equals(r.First.Look, creature.Look, StringComparison.Ordinal)
                                                && RigFile.Same(r.First.Bones, creature.Bones));
            if (same.All != null) same.All.Add(creature);
            else rigs.Add((creature, [creature]));
        }

        var taken = new HashSet<string>(Rigs.Skeletons.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        var written = new List<Skeleton>();
        int files = 0;
        foreach (var (first, all) in rigs)
        {
            string name = first.Name;
            for (int n = 2; !taken.Add(name); n++) name = $"{first.Name}_{n}"; // never over a people's skeleton of the same name
            var kind = first.Monster || first.Undead || hostileTeams.Contains(first.Team) ? RigKind.Enemy : RigKind.Animal;
            var names = all.Select(c => c.Prefab.name).ToList();
            string text = RigFile.Text(name, kind, first.Animator.avatar?.name, first.SkeletonRoot, names, first.Bones,
                                       "asset (the creature's prefab)");
            if (RigFile.WriteIfChanged(folder, name, text)) files++;
            written.Add(new Skeleton(name, kind, names, first.Bones));
            if (!BodyModels.Enabled) continue;
            try
            {
                BodyModels.Write(name, first.Animator, first.Prefab, KitExport.Models!, first.SkeletonRoot, stiffParts: true);
            }
            catch (Exception e)
            {
                SdkLog.Error(GameAnimations.Source, $"Animations: writing the model {name} failed: {e}");
            }
        }
        Skeletons = written;
        SdkLog.Info(GameAnimations.Source, string.Create(CultureInfo.InvariantCulture,
            $"Animations: {written.Count} creature skeleton(s) for the Mjolnir kit from {found.Count} creature(s) of the item database, {files} written anew; " +
            $"{written.Count(s => s.Kind == RigKind.Animal)} animal(s), {written.Count(s => s.Kind == RigKind.Enemy)} enem(ies)"));
        foreach (var skeleton in written)
            SdkLog.Info(GameAnimations.Source,
                $"Animations:   {skeleton.Name} ({skeleton.Kind.ToString().ToLowerInvariant()}), {skeleton.Bones.Count} bones, of {string.Join(", ", skeleton.Creatures)}");
        if (skipped.Count > 0)
            SdkLog.Info(GameAnimations.Source, $"Animations: creatures without a skeleton for the kit: {string.Join(", ", skipped)}");
        return true;
    }

    /// <summary>Writes the creature skeletons again at the next look.</summary>
    public static void ExportAgain() => Skeletons = [];

    private sealed record Creature(string Name, bool Monster, int Team, bool Undead, Animator Animator, GameObject Prefab,
                                   Transform Root, string SkeletonRoot, List<RigFile.Bone> Bones, string Look);

    // What a creature is made of, to tell two that share a skeleton apart: each renderer by its name, its mesh and its
    // materials. Two creatures with the same line look the same and are one model in the kit.
    private static string Look(Transform root)
    {
        var parts = new List<string>();
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            var skinned = renderer.TryCast<SkinnedMeshRenderer>();
            var mesh = skinned != null ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            var materials = renderer.sharedMaterials;
            parts.Add($"{renderer.name}:{(mesh != null ? mesh.Pointer : IntPtr.Zero)}:" +
                      string.Join(",", Enumerable.Range(0, materials?.Length ?? 0)
                                                 .Select(i => materials![i] != null ? materials[i].Pointer.ToString() : "0")));
        }
        parts.Sort(StringComparer.Ordinal);
        return string.Join("|", parts);
    }

    // The team the creature fights for, 0 when its data sheet names none.
    private static int Team(SSSGame.Creature creature)
    {
        try
        {
            var team = creature.dataSheet != null ? creature.dataSheet.teamId : null;
            return team != null ? team.Value : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
