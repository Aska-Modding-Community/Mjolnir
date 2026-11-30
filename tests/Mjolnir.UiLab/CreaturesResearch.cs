using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SandSailorStudio;
using SandSailorStudio.Inventory;
using SSSGame;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mjolnir.UiLab;

/// <summary>
/// The "creatures" research (autopilot.once containing "creatures"): the game's animals and enemies, for the Mjolnir kit's
/// skeletons and models. In the main menu it looks for every creature the game knows and writes shots/creatures.txt: the
/// creature data sheets with their faction and team, the item database's entries whose spawned object is a creature, the
/// population and den configurations, and every creature prefab already in memory. For each prefab it reports its component
/// (Creature, Monster, Pet, Den), its animator and avatar, how many transforms stand under the avatar's root and what their
/// names start with, and its skinned meshes with whether they can be read. Every prefab's whole transform tree with each
/// bone's local pose goes to shots/creature-rig-&lt;prefab&gt;.txt, so the kit's skeleton files can be made for them.
/// Nothing in the game is changed and no save is loaded.
/// </summary>
internal static partial class Autopilot
{
    private static IEnumerator<float> CreaturesResearch()
    {
        foreach (float wait in WaitFor("main menu", () => MainMenuReady, 300)) yield return wait;
        yield return 3f;
        var text = new StringBuilder();

        // 1. The designed roster: every creature data sheet in memory.
        var sheets = Loaded<CreatureDataSheet>();
        text.Append($"== creature data sheets: {sheets.Count}\n");
        text.Append("# name | type | faction | team | vitality | localized name key | target radius\n");
        foreach (var sheet in sheets.OrderBy(s => s.name, StringComparer.Ordinal))
            text.Append($"{sheet.name} | {sheet.GetIl2CppType().Name} | {sheet.faction} | {Safe(() => sheet.teamId?.Value.ToString() ?? "-")} | " +
                        $"{Safe(() => sheet.Vitality.ToString("0.#"))} | {sheet.localizedName} | {sheet.targetRadius:0.##}\n");

        // 2. The item database: an entry whose spawned object carries a creature is an animal or a monster.
        var prefabs = new Dictionary<IntPtr, (string From, GameObject Prefab)>();
        var db = GameManagers.Get<ItemDatabaseManager>()?.Database;
        if (db == null) text.Append("\n== no item database in the main menu\n");
        else
        {
            var infos = Items(db).ToList();
            var creatureInfos = new List<(ItemInfo Info, GameObject Prefab, Creature Creature)>();
            foreach (var info in infos)
            {
                var prefab = info.spawnObject;
                if (prefab == null) continue;
                var creature = prefab.GetComponent<Creature>();
                if (creature == null) continue;
                creatureInfos.Add((info, prefab, creature));
                prefabs.TryAdd(prefab.Pointer, ($"item {info.name}", prefab));
            }
            text.Append($"\n== item database '{db.CompleteItemInfoList.name}': {infos.Count} items, {creatureInfos.Count} of them spawn a creature\n");
            text.Append("# item | id | info type | prefab | creature component | data sheet | faction\n");
            foreach (var (info, prefab, creature) in creatureInfos.OrderBy(c => c.Info.name, StringComparer.Ordinal))
                text.Append($"{info.name} | {info.id} | {info.GetIl2CppType().Name} | {prefab.name} | {creature.GetIl2CppType().Name} | " +
                            $"{creature.dataSheet?.name} | {creature.dataSheet?.faction}\n");
        }

        // 3. The population configurations: what the world spawns, with the prefab each one points at.
        var populations = Loaded<CreaturePopulationConfiguration>();
        text.Append($"\n== creature population configurations: {populations.Count}\n");
        text.Append("# name | type | population info | prefab | creature component | data sheet | faction | size | spawn interval\n");
        foreach (var population in populations.OrderBy(p => p.name, StringComparer.Ordinal))
        {
            var prefab = population.populationInfo?.spawnObject;
            var creature = prefab != null ? prefab.GetComponent<Creature>() : null;
            if (prefab != null && creature != null) prefabs.TryAdd(prefab.Pointer, ($"population {population.name}", prefab));
            text.Append($"{population.name} | {population.GetIl2CppType().Name} | {population.populationInfo?.name} | {prefab?.name} | " +
                        $"{creature?.GetIl2CppType().Name} | {creature?.dataSheet?.name} | {creature?.dataSheet?.faction} | " +
                        $"{population.minPopulationSize}..{population.maxPopulationSize} | {population.spawnInterval:0.#}\n");
        }

        foreach (var hostile in Loaded<HostileCreaturesConfiguration>())
            text.Append($"\n== hostile creatures '{hostile.name}': " +
                        $"{Safe(() => string.Join(", ", Range(hostile.hostileCreatures?.Count ?? 0).Select(i => $"{hostile.hostileCreatures![i]?.name}={hostile.hostileCreatures![i]?.Value}")))}\n");
        foreach (var dens in Loaded<DensPopulationConfiguration>())
        {
            text.Append($"\n== dens '{dens.name}': {dens.denConfigRules?.Count ?? 0} rule(s)\n");
            for (int i = 0; i < (dens.denConfigRules?.Count ?? 0); i++)
            {
                var rule = dens.denConfigRules![i];
                text.Append($"{rule?.denDataSheet?.name} | faction {rule?.denDataSheet?.faction} | initial {Safe(() => rule!.InitialActiveCount.ToString())} | " +
                            $"cycle {Safe(() => rule!.CycleActivationCount.ToString())}\n");
            }
        }

        // 4. Every creature already in memory: prefabs the game loaded with its assets.
        foreach (var creature in Loaded<Creature>())
        {
            var go = creature.gameObject;
            if (go.scene.name != null) continue; // a creature in a scene, not a prefab
            prefabs.TryAdd(go.Pointer, ("in memory", go));
        }

        // 5. What each prefab is made of, and its skeleton.
        text.Append($"\n== creature prefabs found: {prefabs.Count}\n");
        text.Append("# prefab | found from | components | animator object | avatar | root motion bone | transforms under the root | name starts | skinned meshes\n");
        int rigs = 0;
        foreach (var (from, prefab) in prefabs.Values.OrderBy(p => p.Prefab.name, StringComparer.Ordinal))
        {
            var creature = prefab.GetComponent<Creature>();
            var animator = prefab.GetComponentInChildren<Animator>(true);
            var root = animator != null ? (animator.avatarRoot ?? animator.transform) : null;
            var all = root != null ? root.GetComponentsInChildren<Transform>(true) : null;
            var starts = all == null
                ? ""
                : string.Join(", ", Range(all.Length).Select(i => all[i].name).Where(n => n.Length > 0)
                                                     .Select(n => n.Split(' ')[0]).Distinct(StringComparer.Ordinal).Take(10));
            var skinned = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            string meshes = string.Join(", ", Range(skinned.Length).Take(8).Select(i =>
            {
                var mesh = skinned[i].sharedMesh;
                return $"{skinned[i].name}({mesh?.vertexCount ?? 0}v {(mesh?.isReadable == true ? "readable" : "not readable")} {skinned[i].bones?.Length ?? 0}b)";
            }));
            text.Append($"{prefab.name} | {from} | {string.Join("+", prefab.GetComponents<MonoBehaviour>().Take(8).Select(c => c.GetIl2CppType().Name))} | " +
                        $"{(animator != null ? animator.name : "-")} | {animator?.avatar?.name} | " +
                        $"{Safe(() => animator?.avatar != null ? animator.avatar.humanDescription.m_RootMotionBoneName ?? "" : "-")} | " +
                        $"{all?.Length ?? 0} | {starts} | {skinned.Length}: {meshes}\n");
            if (animator == null || root == null || all == null || all.Length < 5) continue;
            Try("rig " + prefab.name, () =>
            {
                var rig = new StringBuilder();
                rig.Append($"# creature {prefab.name} ({creature?.GetIl2CppType().Name}, sheet {creature?.dataSheet?.name}), animator on '{animator.name}', " +
                           $"avatar '{animator.avatar?.name}', root '{root.name}', {all.Length} transform(s)\n");
                rig.Append("# path from the root | local position | local rotation (x y z w) | local scale\n");
                foreach (var t in all)
                {
                    if (t == root) continue;
                    rig.Append($"{BonePath(root, t)} | {V(t.localPosition)} | {Q(t.localRotation)} | {V(t.localScale)}\n");
                }
                File.WriteAllText(Path.Combine(ShotsDir, $"creature-rig-{Clean(prefab.name)}.txt"), rig.ToString());
            });
            rigs++;
        }

        File.WriteAllText(Path.Combine(ShotsDir, "creatures.txt"), text.ToString());
        Log($"Creatures: {sheets.Count} data sheet(s), {populations.Count} population configuration(s), {prefabs.Count} prefab(s), {rigs} rig dump(s) " +
            $"to creatures.txt; factions: {string.Join(", ", sheets.GroupBy(s => s.faction.ToString()).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}");

        Log("Autopilot done");
        if (QuitWhenDone) Application.Quit();
    }

    private static List<T> Loaded<T>() where T : Object
    {
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>());
        return Range(all.Length).Select(i => all[i]?.TryCast<T>()).Where(t => t != null).Select(t => t!).ToList();
    }

    private static IEnumerable<int> Range(int count) => Enumerable.Range(0, count);

    private static string Clean(string name) =>
        new string(name.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
}
