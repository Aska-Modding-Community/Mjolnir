using System;
using System.Collections.Generic;
using System.Linq;
using Mjolnir.SDK;
using Mjolnir.SDK.Animation;
using Mjolnir.SDK.Camera;
using Mjolnir.SDK.Player;
using SandSailorStudio;
using SandSailorStudio.UI;
using SSSGame;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mjolnir.UiLab;

/// <summary>
/// The "skins" scenario (autopilot.once containing "skins"): a mod's skinned meshes made in Blender on the game's Dog skeleton
/// (the dog armour) worn by the settlement's dog through <see cref="Skins"/>. It needs UiLab's bundles <c>t1_chest</c>,
/// <c>t1_hood</c>, <c>t1_legguards</c>, <c>t1_shoulders</c> (not in the repository: the armour is a mod of its own): build
/// the kit's bundles with the armour's files in <c>Assets/Mods/Mjolnir.DogArmor</c> and copy
/// <c>Build/Bundles/Mjolnir.DogArmor/*</c> into the game's <c>Mods/Mjolnir.UiLab/bundles/</c> after deploying UiLab.
/// In the world (the save, hosted): the dog found by its avatar, the player put beside it, each piece worn and measured
/// against the dog's own body (how far its vertices lie from the body's, standing and while the dog moves), hidden, shown,
/// taken off, and refused on the player (another skeleton); screenshots from a camera of its own.
/// </summary>
internal static partial class Autopilot
{
    public static readonly List<ModSkin> DogArmourSkins = [];

    private static IEnumerator<float> SkinsScenario()
    {
        foreach (float wait in WaitFor("main menu", () => MainMenuReady, 300)) yield return wait;
        yield return 2f;
        foreach (float wait in LoadSave(Menu.GetInstance<MainMenu>())) yield return wait;
        yield return 8f;
        KeepDaytime();
        yield return 2f;

        var dogs = Object.FindObjectsByType<Animator>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                         .Where(a => a.avatar != null && a.avatar.name.StartsWith("dog", StringComparison.OrdinalIgnoreCase)).ToList();
        var player = LocalPlayer.Combatant.Position;
        Log($"Skins: {DogArmourSkins.Count} skins added; {dogs.Count} dog(s): {string.Join("; ", dogs.Select(d => $"{d.name} at {Vector3.Distance(d.transform.position, player):0} m"))}");
        var dog = dogs.OrderBy(d => Vector3.Distance(d.transform.position, player)).FirstOrDefault();
        if (dog == null)
        {
            Log($"Autopilot done; {CursorProbe.Describe()}");
            if (QuitWhenDone) Application.Quit();
            yield break;
        }
        LocalPlayer.Teleport(dog.transform.position + dog.transform.right * 4f);
        yield return 3f;
        var character = dog.transform;
        var body = character.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy)
                            .OrderByDescending(r => r.sharedMesh != null ? r.sharedMesh.vertexCount : 0).FirstOrDefault();
        Log($"Skins: the dog {character.name}, its body {body?.name} ({body?.sharedMesh?.vertexCount} vertices), root bone {RigRootOf(character)?.name}");

        var worn = new List<WornSkin>();
        foreach (var skin in DogArmourSkins)
        {
            var piece = skin.Wear(character);
            Log($"Skins: {skin} worn: {piece != null}");
            if (piece != null) worn.Add(piece);
        }
        yield return 0.5f;
        Diagnose(character, body);
        var camera = GameCamera.Take(100);
        // The dog runs about: the camera follows it every frame, and the shot is taken while it does.
        for (int view = 0; view < 3; view++)
        {
            foreach (float wait in Follow(camera, character, body, view, 1.2f)) yield return wait;
            Measure(character, body, $"view {view}");
            Shot($"skins-dog-{view}");
            foreach (float wait in Follow(camera, character, body, view, 0.3f)) yield return wait;
        }
        // The dog goes on with its life meanwhile: measured again as it moves.
        for (int i = 0; i < 4; i++)
        {
            foreach (float wait in Follow(camera, character, body, 0, 2f)) yield return wait;
            Measure(character, body, $"after {2 * (i + 1)} s, the dog {Vector3.Distance(character.position, LocalPlayer.Combatant.Position):0.0} m from the player");
        }
        Shot("skins-dog-later");
        foreach (float wait in Follow(camera, character, body, 1, 0.3f)) yield return wait;

        if (worn.Count > 0)
        {
            worn[0].IsVisible = false;
            yield return 0.3f;
            Log($"Skins: {worn[0]} hidden: visible {worn[0].IsVisible}, worn {worn[0].IsWorn}, its renderers drawn {Drawn(character)}");
            worn[0].IsVisible = true;
            yield return 0.3f;
            Log($"Skins: {worn[0]} shown: visible {worn[0].IsVisible}, renderers drawn {Drawn(character)}");
        }
        var onPlayer = DogArmourSkins.FirstOrDefault()?.Wear(GameManagersPlayer()!);
        Log($"Skins: worn on the player (another skeleton): {onPlayer != null} (false expected)");
        foreach (var piece in worn) piece.Dispose();
        yield return 0.5f;
        Log($"Skins: taken off: worn {string.Join(", ", worn.Select(w => w.IsWorn))}; objects left under the dog {Drawn(character)}");
        camera.Dispose();
        Log($"Autopilot done; {CursorProbe.Describe()}");
        if (QuitWhenDone) Application.Quit();
    }

    // Where everything stands: every RigRoot under the dog, the bones its body is drawn with, and each worn piece's.
    private static void Diagnose(Transform character, SkinnedMeshRenderer? body)
    {
        string Path(Transform? t)
        {
            if (t == null) return "null";
            string p = t.name;
            for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
            return p;
        }
        string At(Transform? t) => t == null ? "-" : $"{t.position} scale {t.lossyScale}";
        Log($"Skins: the dog {Path(character)} at {At(character)}, active {character.gameObject.activeInHierarchy}");
        foreach (var t in character.GetComponentsInChildren<Transform>(true).Where(t => t.name == "RigRoot"))
            Log($"Skins:   RigRoot {Path(t)} at {At(t)}");
        foreach (var r in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var bones = r.bones;
            Log($"Skins:   renderer {Path(r.transform)} at {At(r.transform)}, enabled {r.enabled}, visible {r.isVisible}, bounds {r.bounds.center} size {r.bounds.size}, " +
                $"root bone {Path(r.rootBone)} at {At(r.rootBone)}, {bones.Length} bones, the first {Path(bones.Length > 0 ? bones[0] : null)} at {At(bones.Length > 0 ? bones[0] : null)}");
        }
        var animator = character.GetComponent<Animator>();
        Log($"Skins:   animator culling {animator?.cullingMode}, root position {animator?.rootPosition}");
    }

    private static Transform? GameManagersPlayer() =>
        GameManagers.Get<PlayerManager>()?.LocalPlayer?.playerCharacter?.transform;

    private static Transform? RigRootOf(Transform character) =>
        character.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "RigRoot");

    private static string Drawn(Transform character) =>
        string.Join(", ", character.GetComponentsInChildren<SkinnedMeshRenderer>(false).Where(r => r.transform.parent?.name.StartsWith("Mjolnir_Skin_", StringComparison.Ordinal) == true)
                                    .Select(r => r.name));

    private static IEnumerable<float> Follow(ModCamera camera, Transform dog, SkinnedMeshRenderer? body, int view, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        do
        {
            Frame(camera, dog, body, view);
            yield return 0f;
        } while (Time.realtimeSinceStartup < until);
        Frame(camera, dog, body, view);
    }

    // From the dog's side (0), its front (1) and above (2), 2.2 m away, looking at its chest.
    private static void Frame(ModCamera camera, Transform dog, SkinnedMeshRenderer? body, int view)
    {
        var target = body != null ? body.bounds.center : dog.position + Vector3.up * 0.55f;
        var away = view switch
        {
            1 => dog.forward * 2.0f + dog.right * 0.8f + Vector3.up * 0.4f,
            2 => -dog.forward * 0.6f + dog.right * 0.8f + Vector3.up * 2.0f,
            _ => dog.right * 2.2f + dog.forward * 0.4f + Vector3.up * 0.5f,
        };
        camera.Position = target + away;
        camera.Rotation = Quaternion.LookRotation(target - camera.Position, Vector3.up);
    }

    // Each worn piece's vertices against the dog's body as both stand now: the nearest body vertex to each piece vertex.
    private static void Measure(Transform character, SkinnedMeshRenderer? body, string when)
    {
        if (body == null) return;
        var bodyPoints = Baked(body);
        foreach (var piece in character.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                                       .Where(r => r.transform.parent?.name.StartsWith("Mjolnir_Skin_", StringComparison.Ordinal) == true))
        {
            var points = Baked(piece);
            double sum = 0;
            float max = 0;
            for (int k = 0; k < points.Length; k += 4)
            {
                var p = points[k];
                float nearest = float.MaxValue;
                foreach (var q in bodyPoints) nearest = Math.Min(nearest, (p - q).sqrMagnitude);
                nearest = Mathf.Sqrt(nearest);
                sum += nearest;
                max = Math.Max(max, nearest);
            }
            Log($"Skins: {when}: {piece.name}, {points.Length} vertices, from the dog's body {sum / Math.Max(1, (points.Length + 3) / 4) * 1000:0.0} mm on average, {max * 1000:0.0} mm at most");
        }
    }

    private static Vector3[] Baked(SkinnedMeshRenderer renderer)
    {
        var mesh = new Mesh();
        renderer.BakeMesh(mesh, false); // the shape in the renderer's place without its scale, as TRS(position, rotation, one) reads it
        var place = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);
        var vertices = mesh.vertices;
        var points = new Vector3[vertices.Length];
        for (int i = 0; i < points.Length; i++) points[i] = place.MultiplyPoint3x4(vertices[i]);
        Object.Destroy(mesh);
        return points;
    }
}
