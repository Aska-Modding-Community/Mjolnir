using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mjolnir.UiLab;

/// <summary>
/// The "creature rigs" scenario (autopilot.once containing "creature rigs"): whether the game writes the skeletons of its
/// animals and enemies for the Mjolnir kit, beside the people's. It waits in the main menu until the kit's folder holds more
/// than the people's four skeletons, then logs every file with its kind, the creatures it covers and its bone count, the models
/// written beside them with their size, and quits. Nothing in the game is changed and no save is loaded.
/// </summary>
internal static partial class Autopilot
{
    private static System.DateTime s_startedAt;

    private static IEnumerator<float> CreatureRigsScenario()
    {
        s_startedAt = System.DateTime.UtcNow;
        foreach (float wait in WaitFor("main menu", () => MainMenuReady, 300)) yield return wait;
        string kit = Path.Combine(Application.dataPath, "..", "Mjolnir", "ModKit");
        string rigs = Path.Combine(kit, "rigs");
        foreach (float wait in WaitFor("the creature skeletons", () => Directory.Exists(rigs) && Directory.GetFiles(rigs, "*.rig").Length > 4, 300))
            yield return wait;
        // The item database is loaded with the main menu, and the platform looks for the skeletons every 15 s: the creatures
        // are written at the first look that finds it, which may be a look or two after the menu is up.
        yield return 50f;
        // The game's own clips are read after the skeletons, over many frames: wait for the list the platform writes last.
        string list = Path.Combine(kit, "clips", "clips.txt");
        foreach (float wait in WaitFor("the game's clips", () => File.Exists(list) && File.GetLastWriteTimeUtc(list) > s_startedAt, 900))
            yield return wait;
        yield return 2f;

        var files = Directory.Exists(rigs) ? Directory.GetFiles(rigs, "*.rig").OrderBy(f => f).ToArray() : [];
        Log($"Creature rigs: {files.Length} skeleton file(s) in {rigs}");
        var byKind = new Dictionary<string, int>();
        foreach (string file in files)
        {
            var lines = File.ReadAllLines(file);
            string kind = lines.FirstOrDefault(l => l.StartsWith("# kind:"))?.Substring(7).Trim() ?? "none";
            string covers = lines.FirstOrDefault(l => l.StartsWith("# covers:"))?.Substring(9).Trim() ?? "";
            int bones = lines.Count(l => l.Length > 0 && l[0] != '#');
            byKind[kind] = byKind.TryGetValue(kind, out int n) ? n + 1 : 1;
            string name = Path.GetFileNameWithoutExtension(file);
            string model = Path.Combine(kit, "models", name);
            long bytes = Directory.Exists(model) ? Directory.GetFiles(model).Sum(f => new FileInfo(f).Length) : 0;
            Log($"Creature rigs:   {name} | {kind} | {bones} bones | covers {covers}" +
                (bytes > 0 ? $" | model {Directory.GetFiles(model).Length} file(s), {bytes / 1048576.0:0.0} MB" : " | no model"));
        }
        Log($"Creature rigs: by kind {string.Join(", ", byKind.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}"))}");
        string clips = Path.Combine(kit, "clips");
        if (Directory.Exists(clips))
        {
            var lines = File.ReadAllLines(Path.Combine(clips, "clips.txt")).Where(l => l.Length > 0 && l[0] != '#').ToList();
            var byRig = lines.Select(l => l.Split('|')).Where(f => f.Length > 7).GroupBy(f => f[7].Trim().Length == 0 ? "(none)" : f[7].Trim())
                             .OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}").ToList();
            Log($"Creature rigs: {lines.Count} game clip(s), " +
                $"{Directory.GetFiles(clips, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1048576.0:0.0} MB; by skeleton: {string.Join(", ", byRig)}");
        }
        string models = Path.Combine(kit, "models");
        if (Directory.Exists(models))
            Log($"Creature rigs: the models' folder holds {Directory.GetDirectories(models).Length} model(s), " +
                $"{Directory.GetFiles(models, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1048576.0:0.0} MB in all");

        Log("Autopilot done");
        if (QuitWhenDone) Application.Quit();
    }
}
