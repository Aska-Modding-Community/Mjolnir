using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mjolnir.ModKit
{
    /// <summary>
    /// A mod's skinned mesh made on a skeleton of the game (armour, clothes, a harness from Blender) as the game wears it: one
    /// prefab per skinned mesh of a model file, named after the mesh's node, which the mod puts on a character with
    /// <c>Skins.Add(name, bundle, asset).Wear(character)</c> (Mjolnir.SDK.Animation). The bundle build makes them
    /// (<see cref="BundleBuilder.Assets"/>) into <see cref="Folder"/>, and the model file itself stays out.
    /// <list type="bullet">
    /// <item>the skeleton is the imported one whose bones the file's are (<see cref="AnimationImport.SkeletonsOf"/>), and only
    /// when the file's bones stand where its bones do at rest (within <see cref="Tolerance"/>): the mesh was skinned in that
    /// pose;</item>
    /// <item>the bind poses are made again from that skeleton at rest, <c>bone.worldToLocal × the mesh's place</c>, as the
    /// kit does for the game's own models: a program's bones carry its own scale (Blender's 0.01, its centimetres), and the
    /// file's bind poses put on the game's bones throw the mesh metres away;</item>
    /// <item>the prefab carries a bare copy of the skeleton (names and rest poses, nothing else of the game) for its renderer's
    /// bones: a bundle cannot hold a script, so the bones' names are the hierarchy itself, and the SDK binds them to the
    /// character's own bones by their paths;</item>
    /// <item>its materials are the mod's own, by the file's slot names (<see cref="UseModMaterials"/>).</item>
    /// </list>
    /// </summary>
    public static class SkinBuilder
    {
        /// <summary>Where the prefabs and their meshes wait for a build (made again by each build, not in git).</summary>
        public const string Folder = "Assets/Mjolnir/Skins";

        /// <summary>How far a file's bone may stand from the game's at rest (1 mm).</summary>
        public const float Tolerance = 0.001f;

        /// <summary>
        /// The prefabs made of a model file's skinned meshes for the bundle <paramref name="bundle"/> of the mod
        /// <paramref name="mod"/>; null when the file has no skinned mesh on a skeleton of the game (it then goes in as it is).
        /// A mesh that cannot be made is left out, with a warning.
        /// </summary>
        public static List<string> Make(string mod, string bundle, string file)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            if (model == null) return null;
            var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null).ToList();
            if (renderers.Count == 0) return null;
            var candidates = AnimationImport.SkeletonsOf(model).ToList();
            if (candidates.Count == 0) return null;
            if (UseModMaterials(mod, file)) model = AssetDatabase.LoadAssetAtPath<GameObject>(file);

            var made = new List<string>();
            var instance = (GameObject)Object.Instantiate(model);
            instance.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.transform.localScale = Vector3.one;
                foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null))
                {
                    string why = null;
                    foreach (var skeleton in candidates)
                    {
                        why = MakeOne(mod, bundle, file, instance.transform, renderer, skeleton, out string prefab);
                        if (why != null) continue;
                        made.Add(prefab);
                        break;
                    }
                    if (why != null)
                        Debug.LogWarning($"Mjolnir kit: {file}: the skinned mesh {renderer.name} is left out of the bundle: {why}");
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
            return made;
        }

        /// <summary>
        /// Puts the file's material slots on the mod's own materials of the same names (a slot <c>MAT_Chest_Leather</c> on
        /// <c>MAT_Chest_Leather.mat</c> anywhere in the mod's folder, the file's own folder first). The kit imports a new model
        /// file without materials (an animation's file carries none the game wants), so a skin's file has them turned on here,
        /// kept in the file (no material files written). A slot without a material of its name keeps the file's own, with a
        /// warning: it has no textures. True when the file was imported again.
        /// </summary>
        public static bool UseModMaterials(string mod, string file)
        {
            if (!(AssetImporter.GetAtPath(file) is ModelImporter importer)) return false;
            bool reimported = false;
            if (importer.materialImportMode == ModelImporterMaterialImportMode.None)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.SaveAndReimport();
                reimported = true;
            }
            string own = Path.GetDirectoryName(file)?.Replace('\\', '/') + "/";
            var materials = AssetDatabase.FindAssets("t:Material", new[] { $"{BundleBuilder.ModsFolder}/{mod}" })
                                         .Select(AssetDatabase.GUIDToAssetPath)
                                         .Where(p => p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                                         .OrderBy(p => p.StartsWith(own, StringComparison.Ordinal) ? 0 : 1)
                                         .GroupBy(p => Path.GetFileNameWithoutExtension(p))
                                         .ToDictionary(g => g.Key, g => AssetDatabase.LoadAssetAtPath<Material>(g.First()));
            var map = importer.GetExternalObjectMap();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            var slots = model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null)
                             .Select(m => m.name).Distinct().ToList();
            bool remapped = false;
            foreach (string slot in slots)
            {
                if (!materials.TryGetValue(slot, out var material) || material == null)
                {
                    Debug.LogWarning($"Mjolnir kit: {file}: the material slot {slot} has no material of that name in {BundleBuilder.ModsFolder}/{mod}; it keeps the file's own, without textures (name a .mat after the slot)");
                    continue;
                }
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slot);
                if (map.TryGetValue(id, out var known) && known == material) continue;
                importer.AddRemap(id, material);
                remapped = true;
            }
            if (remapped)
            {
                importer.SaveAndReimport();
                reimported = true;
            }
            return reimported;
        }

        // One skinned mesh on one skeleton: null and the prefab's path, or why it cannot be.
        private static string MakeOne(string mod, string bundle, string file, Transform fileRoot, SkinnedMeshRenderer renderer,
                                      AnimationImport.GameSkeleton skeleton, out string prefabPath)
        {
            prefabPath = null;
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{RigImporter.RigsFolder}/{skeleton.Rig}.prefab");
            if (rigPrefab == null) return $"the skeleton {skeleton.Rig} is not imported";
            var rig = (GameObject)Object.Instantiate(rigPrefab);
            rig.hideFlags = HideFlags.HideAndDontSave;
            GameObject built = null;
            try
            {
                rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                rig.transform.localScale = Vector3.one;

                // Each bone of the mesh as the game's skeleton names it, and where the file's stands against the game's.
                var bones = renderer.bones;
                var rigBones = new Transform[bones.Length];
                float worst = 0;
                string worstBone = null;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) return $"its bone {i} is missing in the file";
                    string path = AnimationImport.RigPath(AnimationUtility.CalculateTransformPath(bones[i], fileRoot), skeleton);
                    var bone = path == null ? null : rig.transform.Find(path);
                    if (bone == null) return $"{skeleton.Rig} has no bone {bones[i].name}";
                    rigBones[i] = bone;
                    float distance = Vector3.Distance(bones[i].position, bone.position);
                    if (distance > worst)
                    {
                        worst = distance;
                        worstBone = bones[i].name;
                    }
                }
                if (worst > Tolerance)
                    return $"its skeleton does not stand as {skeleton.Rig}'s at rest ({worstBone} {worst * 1000:0.#} mm away; a mesh is skinned on the skeleton the kit exported, in its rest pose)";
                var rootBone = renderer.rootBone != null
                    ? rig.transform.Find(AnimationImport.RigPath(AnimationUtility.CalculateTransformPath(renderer.rootBone, fileRoot), skeleton) ?? "")
                    : null;
                rootBone ??= rigBones[0];

                // The mesh with its bind poses from the game's skeleton at rest, and its bounds round the root bone.
                var place = renderer.transform.localToWorldMatrix;
                var mesh = Object.Instantiate(renderer.sharedMesh);
                mesh.bindposes = rigBones.Select(b => b.worldToLocalMatrix * place).ToArray();
                var toRoot = rootBone.worldToLocalMatrix * place;
                var vertices = mesh.vertices;
                var bounds = new Bounds(toRoot.MultiplyPoint3x4(vertices.Length > 0 ? vertices[0] : Vector3.zero), Vector3.zero);
                foreach (var v in vertices) bounds.Encapsulate(toRoot.MultiplyPoint3x4(v));
                bounds.Expand(bounds.size.magnitude * 0.1f); // room for the animation's bends

                string folder = $"{Folder}/{mod}/{bundle}";
                Directory.CreateDirectory(folder);
                string name = renderer.name;
                string meshPath = $"{folder}/{name}_Mesh.asset";
                prefabPath = $"{folder}/{name}.prefab";
                mesh.name = name;
                AssetDatabase.DeleteAsset(meshPath); // made new: a copy over the old one keeps the old weights
                AssetDatabase.CreateAsset(mesh, meshPath);

                // The prefab: the rig's root at its origin, a bare copy of the skeleton, the renderer bound to the copy.
                built = new GameObject(name);
                var copies = new Dictionary<Transform, Transform> { [rig.transform] = built.transform };
                var skeletonRoot = rig.transform.Find(skeleton.RootBone);
                foreach (var source in skeletonRoot.GetComponentsInChildren<Transform>(true))
                {
                    var copy = new GameObject(source.name).transform;
                    copy.SetParent(copies[source.parent], false);
                    copy.localPosition = source.localPosition;
                    copy.localRotation = source.localRotation;
                    copy.localScale = source.localScale;
                    copies[source] = copy;
                }
                var holder = new GameObject(name + "_Skin");
                holder.transform.SetParent(built.transform, false);
                var skin = holder.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.bones = rigBones.Select(b => copies[b]).ToArray();
                skin.rootBone = copies[rootBone];
                skin.localBounds = bounds;
                skin.sharedMaterials = renderer.sharedMaterials;
                skin.quality = renderer.quality;
                skin.shadowCastingMode = renderer.shadowCastingMode;
                PrefabUtility.SaveAsPrefabAsset(built, prefabPath);
                Debug.Log($"Mjolnir kit: {file}: the skinned mesh {name} on the skeleton {skeleton.Rig} ({bones.Length} bones, " +
                          $"standing within {worst * 1000:0.###} mm of the game's) is the bundle's asset {name}");
                return null;
            }
            finally
            {
                Object.DestroyImmediate(rig);
                if (built != null) Object.DestroyImmediate(built);
            }
        }
    }
}
