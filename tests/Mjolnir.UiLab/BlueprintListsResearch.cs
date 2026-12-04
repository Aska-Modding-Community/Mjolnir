using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SandSailorStudio.Inventory;
using UnityEngine;

namespace Mjolnir.UiLab;

/// <summary>
/// The "blueprint lists" scenario (autopilot.once containing "blueprint lists"): every recipe list the game has loaded
/// in the main menu (a crafting table's <c>localBlueprintsList</c>, the player's start list), whole, into
/// shots/blueprint-lists.txt: the list's name and count, then each recipe with what it makes. It never loads a world, so
/// the save is not touched; then the game quits.
/// </summary>
internal static partial class Autopilot
{
    private static IEnumerator<float> BlueprintListsResearch()
    {
        foreach (float wait in WaitFor("main menu", () => MainMenuReady, 120)) yield return wait;
        yield return 3f;
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<ItemInfoList>());
        var lists = Enumerable.Range(0, all.Length).Select(i => all[i]?.TryCast<ItemInfoList>()).Where(l => l != null).Select(l => l!)
            .OrderBy(l => l.name, System.StringComparer.Ordinal).ToList();
        var text = new StringBuilder();
        foreach (var list in lists)
        {
            int count = list.itemInfoList?.Count ?? 0;
            text.Append($"{list.name}\t{count}\n");
            for (int i = 0; i < count; i++)
            {
                var info = list.itemInfoList![i];
                var bp = info?.TryCast<BlueprintInfo>();
                text.Append($"\t{info?.name}\t{bp?.result?.name}\n");
            }
        }
        File.WriteAllText(Path.Combine(ShotsDir, "blueprint-lists.txt"), text.ToString());
        Log($"Blueprint lists: {lists.Count} lists written to blueprint-lists.txt");
    }
}
