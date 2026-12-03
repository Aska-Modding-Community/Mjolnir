using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mjolnir.SDK.Animation;

/// <summary>
/// The game's side of <see cref="Skins"/>: a mod's skin, a prefab the Mjolnir kit built (a skinned mesh bound to a bare copy of
/// the game's skeleton), put on a character. Its renderers' bones are found on the character by their paths from the
/// skeleton's root bone (<see cref="SkinBones"/>), the prefab is placed where the character's model root is (the skeleton
/// root's parent, as the kit's rig root), and the copied skeleton goes: the bind poses are the kit's, made from the game's
/// skeleton at rest, so the mesh follows the character's own bones wherever they are.
/// </summary>
internal sealed class GameSkins : ISkinSource
{
    public static void Connect() => Skins.Game = new GameSkins();

    public IWornObject? Wear(ModSkin skin, Transform character, out string? why)
    {
        var prefab = GameAnimations.Asset<GameObject>(skin.BundlePath, skin.Asset, $"Skins: {skin.FullName}");
        if (prefab == null)
        {
            why = $"its bundle {skin.BundlePath} has no prefab '{skin.Asset}' (built by the Mjolnir kit from a model file skinned to a skeleton of the game)";
            return null;
        }
        var renderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToArray();
        if (renderers.Length == 0)
        {
            why = $"'{skin.Asset}' has no skinned mesh";
            return null;
        }

        // The character's objects by their paths, its own name first.
        var objects = character.GetComponentsInChildren<Transform>(true).ToArray();
        var paths = objects.Select(t => t == character ? character.name : character.name + "/" + KitFiles.PathOf(character, t)).ToList();

        // Each renderer's bones and root bone on the character, found on the prefab before anything is made.
        var bound = new List<Transform[]>();
        Transform? skeletonRoot = null;
        foreach (var renderer in renderers)
        {
            var bones = renderer.bones;
            var skinPaths = new List<string>();
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null)
                {
                    why = $"its mesh {renderer.name} lacks its bone {i}";
                    return null;
                }
                skinPaths.Add(KitFiles.PathOf(prefab.transform, bones[i]));
            }
            if (renderer.rootBone != null) skinPaths.Add(KitFiles.PathOf(prefab.transform, renderer.rootBone));
            var (root, found) = SkinBones.Map(skinPaths, paths);
            if (root < 0)
            {
                why = $"it has no bone {skinPaths[0].Split('/')[0]} under it (the skin is made for another skeleton)";
                return null;
            }
            int missing = System.Array.IndexOf(found, -1);
            if (missing >= 0)
            {
                why = $"it has no bone {skinPaths[missing]} (the skin is made for another skeleton)";
                return null;
            }
            skeletonRoot ??= objects[root];
            bound.Add(found.Select(i => objects[i]).ToArray());
        }

        // The skin where the kit's rig root stood: the skeleton root's parent, the character's model.
        var holder = skeletonRoot!.parent != null ? skeletonRoot.parent : character;
        int layer = LayerOf(holder, skeletonRoot);
        var worn = Object.Instantiate(prefab, holder, false);
        worn.name = $"Mjolnir_Skin_{skin.FullName}";
        worn.transform.localPosition = Vector3.zero;
        worn.transform.localRotation = Quaternion.identity;
        worn.transform.localScale = Vector3.one;
        var wornRenderers = worn.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToArray();
        for (int r = 0; r < wornRenderers.Length && r < bound.Count; r++)
        {
            var bones = bound[r];
            var renderer = wornRenderers[r];
            int count = renderer.bones.Length;
            renderer.bones = new Il2CppReferenceArray<Transform>(bones.Take(count).ToArray());
            if (bones.Length > count) renderer.rootBone = bones[count];
            renderer.gameObject.layer = layer;
        }
        // The copied skeleton is no longer anyone's bones.
        foreach (var child in worn.GetComponentsInChildren<Transform>(true).Where(t => t.parent == worn.transform && t.name == skeletonRoot.name).ToArray())
            Object.Destroy(child.gameObject);
        why = null;
        return new Worn(worn);
    }

    // The layer the character's own meshes are drawn on (a camera's culling or a light's may leave others out).
    private static int LayerOf(Transform holder, Transform skeletonRoot)
    {
        foreach (var renderer in holder.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (!KitFiles.PathOf(holder, renderer.transform).Contains("Mjolnir_Skin_", System.StringComparison.Ordinal)) return renderer.gameObject.layer;
        return skeletonRoot.gameObject.layer;
    }

    private sealed class Worn(GameObject worn) : IWornObject
    {
        public bool IsAlive => worn != null;

        public bool IsVisible
        {
            get => worn != null && worn.activeSelf;
            set
            {
                if (worn != null) worn.SetActive(value);
            }
        }

        public void Destroy()
        {
            if (worn != null) Object.Destroy(worn);
        }
    }
}
