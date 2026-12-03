using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Mjolnir.ModKit
{
    /// <summary>
    /// Animations made in another program (Blender, Maya, 3ds Max, Cascadeur) on a skeleton the kit exported (Export Rigs as
    /// FBX), fitted to the game's skeleton as they are imported, for every model file under <c>Assets/Mods</c>:
    /// <list type="bullet">
    /// <item>the model is a generic one (a humanoid file is left alone: Bake Humanoid Clips to Rig takes it);</item>
    /// <item>a clip's paths start at the game's <c>master</c>: what the program puts above it goes (Blender writes the file's
    /// root as an empty, <c>ragnar/master/…</c>), and a path without it gets it (exporting only the armature makes
    /// <c>master</c> the file's root, <c>Bip001/…</c>);</item>
    /// <item>what moves <c>master</c> itself (in Blender the armature object) is the clip's root motion, on the clip's root
    /// as the game takes it;</item>
    /// <item>the clip is named after its action (Blender's <c>master|Raise</c> becomes <c>Raise</c>): the name a mod loads it
    /// by;</item>
    /// <item>a bone's position, rotation or scale that stays at the file's rest pose all through goes, left to the game's own
    /// animation (Blender writes every bone, those not animated at rest); Mjolnir → Animation → Keep Every Bone keeps them.</item>
    /// </list>
    /// Checked with Blender 5.2: a skeleton exported by the kit, a bone turned and the armature moved in Blender, the file
    /// written with Blender's own defaults and with the armature alone; both came back with every bone at the game's rest pose
    /// on the first frame (0°, 0 mm).
    /// <para>
    /// A file on a beast's skeleton whose bones are not the people's Biped (the deer's and the dogs' hang from <c>RigRoot</c>:
    /// <c>RigPelvis</c>, <c>RigSpine1</c>…; the crawlers' from <c>master</c> without <c>Bip001</c>) is known by its bones'
    /// names against every imported skeleton (<see cref="SkeletonOf"/>), and its paths start at that skeleton's root bone.
    /// </para>
    /// </summary>
    public sealed class AnimationImport : AssetPostprocessor
    {
        private const string Master = "master";

        private bool Applies => assetPath.StartsWith(BundleBuilder.ModsFolder + "/", StringComparison.Ordinal)
                                && assetImporter is ModelImporter model && model.animationType != ModelImporterAnimationType.Human;

        private void OnPreprocessModel()
        {
            if (!Applies || !assetImporter.importSettingsMissing) return;
            // A new file: a generic model, without materials of its own (an animation's file carries none the game wants).
            var model = (ModelImporter)assetImporter;
            model.animationType = ModelImporterAnimationType.Generic;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        /// <summary>
        /// Marks a file the kit made humanoid itself (once: a file set back to generic by hand stays so). Such a file is a
        /// source for Bake Humanoid Clips to Rig and stays out of bundles. A marked file found on a skeleton of the game after
        /// all (one imported since) goes back to a generic model and loses the mark.
        /// </summary>
        public const string HumanoidSourceSetting = "mjolnir:humanoid-source";

        // A file under Assets/Mods with a skeleton of another program's (Mixamo's mixamorig:Hips…, motion capture): it cannot
        // play on the game's bones as it is, so it becomes humanoid, ready to be baked onto a skeleton of the game. The switch
        // is a second import, which only OnPostprocessAllAssets may start.
        private static readonly List<string> s_toHumanoid = new List<string>();

        // A file the kit made humanoid although its skeleton is the game's (a kit that knew only the people's skeletons, or one
        // that had imported none yet): it goes back to a generic model.
        private static readonly List<string> s_toGeneric = new List<string>();

        private void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(BundleBuilder.ModsFolder + "/", StringComparison.Ordinal) || assetImporter is not ModelImporter model) return;
            if ((model.userData ?? "").Contains(HumanoidSourceSetting))
            {
                if (HasGameSkeleton(root)) s_toGeneric.Add(assetPath);
                return;
            }
            if (model.animationType != ModelImporterAnimationType.Generic) return;
            if (HasGameSkeleton(root) || !HasBody(root)) return;
            s_toHumanoid.Add(assetPath);
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (s_toHumanoid.Count == 0 && s_toGeneric.Count == 0) return;
            var paths = s_toHumanoid.Distinct().ToList();
            var generic = s_toGeneric.Distinct().ToList();
            s_toHumanoid.Clear();
            s_toGeneric.Clear();
            foreach (string path in paths)
            {
                if (AssetImporter.GetAtPath(path) is not ModelImporter importer) continue;
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.userData = Marked(importer.userData, HumanoidSourceSetting, true);
                importer.SaveAndReimport();
                Debug.Log($"Mjolnir kit: {path} has a skeleton of its own, not the game's: it is humanoid now, a source to bake " +
                          "onto a skeleton of the game (Mjolnir > Animation > Bake Humanoid Clips to Rig), and stays out of the bundle");
            }
            foreach (string path in generic) BackToGeneric(path);
        }

        private static void BackToGeneric(string path)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer) return;
            string data = importer.userData ?? "";
            importer.animationType = ModelImporterAnimationType.Generic;
            // The clip settings the kit gave a humanoid source (the turn and height baked into the pose) are no generic clip's.
            if (data.Contains(ClipSettingsSetting)) importer.clipAnimations = new ModelImporterClipAnimation[0];
            importer.userData = Marked(Marked(data, HumanoidSourceSetting, false), ClipSettingsSetting, false);
            importer.SaveAndReimport();
            Debug.Log($"Mjolnir kit: {path} is on a skeleton of the game after all ({SkeletonName(path)}): it is a generic model again, " +
                      "not a humanoid source");
        }

        private static string SkeletonName(string path)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return root == null ? "?" : HasPeopleSkeleton(root) ? "the people's" : SkeletonOf(root)?.Rig ?? "?";
        }

        /// <summary>
        /// Forgets the skeletons' bones the kit knew and looks again at every file it made humanoid: one on a skeleton imported
        /// since goes back to a generic model. Import Rigs calls it.
        /// </summary>
        public static void SkeletonsChanged()
        {
            s_rigs = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { BundleBuilder.ModsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not ModelImporter importer || !(importer.userData ?? "").Contains(HumanoidSourceSetting)) continue;
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (root != null && HasGameSkeleton(root)) BackToGeneric(path);
            }
        }

        /// <summary>Marks a humanoid source whose clips the kit set up once (the modder may change them after).</summary>
        public const string ClipSettingsSetting = "mjolnir:clip-settings";

        // A humanoid source's clips keep the body's turn and height in the pose ("Bake Into Pose", based on the original
        // orientation and on the feet), and only the movement over the ground as root motion: the game moves a character by a
        // clip only when asked (RootMotion), and without it a turn or a crouch put into root motion was lost (a Mixamo attack
        // baked onto the game's skeleton stood 58° off and with its hips at standing height, its feet lifted 0.3 m).
        private void OnPreprocessAnimation()
        {
            if (assetImporter is not ModelImporter model || model.animationType != ModelImporterAnimationType.Human) return;
            string data = model.userData ?? "";
            if (!data.Contains(HumanoidSourceSetting) || data.Contains(ClipSettingsSetting)) return;
            var clips = model.clipAnimations.Length > 0 ? model.clipAnimations : model.defaultClipAnimations;
            if (clips.Length == 0) return;
            foreach (var clip in clips)
            {
                InPose(clip);
                if (PlainNames.Contains(clip.name, StringComparer.OrdinalIgnoreCase) && clips.Length == 1)
                    clip.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            }
            model.clipAnimations = clips;
            model.userData = Marked(data, ClipSettingsSetting, true);
        }

        /// <summary>A humanoid clip's settings for the game: the turn and height in the pose, the movement over the ground as root motion.</summary>
        public static void InPose(ModelImporterClipAnimation clip)
        {
            clip.lockRootRotation = true;
            clip.keepOriginalOrientation = true;
            clip.lockRootHeightY = true;
            clip.heightFromFeet = true;
            clip.keepOriginalPositionY = false;
            clip.lockRootPositionXZ = false;
            clip.keepOriginalPositionXZ = true;
        }

        /// <summary>Whether a humanoid clip of a file keeps the turn and height in the pose; true when it is not in a file.</summary>
        public static bool KeepsTurnAndHeightInPose(AnimationClip clip, out string file)
        {
            file = AssetDatabase.GetAssetPath(clip);
            if (AssetImporter.GetAtPath(file) is not ModelImporter model) return true;
            var all = model.clipAnimations.Length > 0 ? model.clipAnimations : model.defaultClipAnimations;
            var settings = all.FirstOrDefault(c => c.name == clip.name) ?? (all.Length == 1 ? all[0] : null);
            return settings == null || (settings.lockRootRotation && settings.lockRootHeightY);
        }

        /// <summary>Whether a model file is on a skeleton of the game: the people's, or any other the kit imported.</summary>
        public static bool HasGameSkeleton(GameObject root) => HasPeopleSkeleton(root) || SkeletonOf(root) != null;

        // The people's skeleton and every beast's on the same Biped (master, Bip001 …): their clips are fitted by GamePath(path).
        private static bool HasPeopleSkeleton(GameObject root) =>
            root.GetComponentsInChildren<Transform>(true).Any(t => t.name == Master || t.name.StartsWith("Bip001", StringComparison.Ordinal));

        /// <summary>A skeleton of the game a model file is on: the imported rig, the bone it hangs from and the bones right under it.</summary>
        public sealed class GameSkeleton
        {
            public string Rig, RootBone;
            public HashSet<string> Bones, UnderRoot;
        }

        // The least of a file's bones that must be a skeleton's for the file to be on it, beside half of them.
        private const int MinimumBones = 4;

        private static List<GameSkeleton> s_rigs;

        // Every imported skeleton's bones by name, read once (SkeletonsChanged forgets them when Import Rigs runs).
        private static List<GameSkeleton> Rigs()
        {
            if (s_rigs != null) return s_rigs;
            var rigs = new List<GameSkeleton>();
            foreach (string rig in RigImporter.Imported().OrderBy(r => r, StringComparer.Ordinal))
            {
                string rootBone = KitCommon.RootBoneOf(rig);
                var paths = RigImporter.Paths(rig).ToList();
                if (paths.Count == 0) continue;
                rigs.Add(new GameSkeleton
                {
                    Rig = rig,
                    RootBone = rootBone,
                    Bones = new HashSet<string>(paths.Select(p => p.Substring(p.LastIndexOf('/') + 1)), StringComparer.Ordinal),
                    UnderRoot = new HashSet<string>(paths.Select(p => p.Split('/')).Where(p => p.Length == 2).Select(p => p[1]), StringComparer.Ordinal),
                });
            }
            return s_rigs = rigs;
        }

        /// <summary>
        /// The imported skeleton of the game whose bones a model file's nodes are, null for none: the one that names the most of
        /// them, the smaller on a tie (a deer's bones are all a dog's too). At least <see cref="MinimumBones"/> and half the
        /// file's nodes (its renderers' own left out) must be its bones: a file from Blender may lack the skeleton's root
        /// (exported as the armature alone) or have a node above it (the file's own), and a mesh on it a node of its own.
        /// </summary>
        public static GameSkeleton SkeletonOf(GameObject root) => SkeletonsOf(root).FirstOrDefault();

        /// <summary>
        /// Every imported skeleton of the game whose bones a model file's nodes are, the likeliest first (as
        /// <see cref="SkeletonOf"/> chooses): the people's files fit several (the player's two bodies, the villagers', the
        /// beasts on the same Biped), and only the bones' places tell them apart.
        /// </summary>
        public static IEnumerable<GameSkeleton> SkeletonsOf(GameObject root)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != root.transform && t.GetComponent<Renderer>() == null) names.Add(t.name);
            return Rigs().Select(rig => (Rig: rig, Count: names.Count(rig.Bones.Contains)))
                         .Where(m => m.Count >= MinimumBones && m.Count * 2 >= names.Count)
                         .OrderByDescending(m => m.Count).ThenBy(m => m.Rig.Bones.Count).ThenBy(m => m.Rig.Rig, StringComparer.Ordinal)
                         .Select(m => m.Rig).ToList();
        }

        /// <summary>
        /// A node's path in a model file as the path of a bone of the game's skeleton from its rig's root (<c>RigRoot/RigPelvis</c>,
        /// <c>master/Bip001/…</c>), the skeleton's root bone included; null for a node that is no bone of it.
        /// </summary>
        public static string RigPath(string path, GameSkeleton skeleton)
        {
            if (path.Length == 0) return null;
            string fitted = (skeleton.RootBone == Master ? GamePath(path) : null) ?? GamePath(path, skeleton);
            return fitted == null ? null : fitted.Length == 0 ? skeleton.RootBone : fitted;
        }

        private static bool HasBody(GameObject root) =>
            root.GetComponentsInChildren<Transform>(true).Any(t => t.name.EndsWith("Hips", StringComparison.OrdinalIgnoreCase) || t.name.EndsWith("Pelvis", StringComparison.OrdinalIgnoreCase));

        // Names programs give every clip alike (Mixamo's mixamo.com in every file): the file's name says which clip it is.
        private static readonly string[] PlainNames = { "mixamo.com", "Take 001", "Take 01", "Scene", "Default Take", "Animation" };

        private void OnPostprocessAnimation(GameObject root, AnimationClip clip)
        {
            if (assetPath.StartsWith(BundleBuilder.ModsFolder + "/", StringComparison.Ordinal) && PlainNames.Contains(clip.name, StringComparer.OrdinalIgnoreCase))
                clip.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            if (!Applies) return;
            // The people's paths as ever; another skeleton of the game's by its own root bone; another skeleton's clip is a
            // humanoid source, fitted by baking.
            var skeleton = HasPeopleSkeleton(root) ? null : SkeletonOf(root);
            if (skeleton == null && !HasPeopleSkeleton(root)) return;
            Func<string, string> gamePath = skeleton == null ? (Func<string, string>)GamePath : p => GamePath(p, skeleton);
            int bar = clip.name.LastIndexOf('|');
            if (bar >= 0 && bar < clip.name.Length - 1) clip.name = clip.name.Substring(bar + 1);
            if (!KeepsEveryBone(assetImporter)) LeaveRestToTheGame(root, clip);
            int moved = 0;
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                string path = gamePath(binding.path);
                if (path == binding.path) continue;
                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                AnimationUtility.SetEditorCurve(clip, binding, null);
                if (path == null) continue; // above master: the program's own nodes, nothing of the character
                var fitted = binding;
                fitted.path = path;
                AnimationUtility.SetEditorCurve(clip, fitted, curve);
                moved++;
            }
            foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
            {
                string path = gamePath(binding.path);
                if (path == binding.path) continue;
                var keys =AnimationUtility.GetObjectReferenceCurve(clip, binding);
                AnimationUtility.SetObjectReferenceCurve(clip, binding, null);
                if (path == null) continue;
                var fitted = binding;
                fitted.path = path;
                AnimationUtility.SetObjectReferenceCurve(clip, fitted, keys);
            }
            if (moved > 0)
                Debug.Log($"Mjolnir kit: {assetPath}: the clip {clip.name} fitted to the game's skeleton{(skeleton != null ? " " + skeleton.Rig : "")} ({moved} curve(s) moved to the game's paths)");
        }

        // A bone's position, rotation or scale that stands at the file's rest pose all through the clip comes out of the clip,
        // so the game's own animation keeps it (seen in game: a bone a clip has no curves for walks and breathes as ever, one
        // held at rest stands still). Blender writes every bone, the ones not animated at rest: without this, a clip that
        // raises an arm stood the whole body in the skeleton's rest pose (a T-pose for the player).
        private void LeaveRestToTheGame(GameObject root, AnimationClip clip)
        {
            int left = 0, kept = 0;
            var bones = new List<string>();
            foreach (var group in AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).GroupBy(b => (b.path, Part(b.propertyName))))
            {
                if (group.Key.Item2 == null) continue;
                var bone = group.Key.path.Length == 0 ? root.transform : root.transform.Find(group.Key.path);
                if (bone == null || !AtRest(clip, group.ToList(), bone, group.Key.Item2))
                {
                    kept++;
                    continue;
                }
                foreach (var binding in group) AnimationUtility.SetEditorCurve(clip, binding, null);
                left++;
                if (group.Key.Item2 == "m_LocalRotation" && bones.Count < 200) bones.Add(group.Key.path.Split('/').Last());
            }
            if (left > 0)
                Debug.Log($"Mjolnir kit: {assetPath}: the clip {clip.name} keeps {kept} of the bones' positions, rotations and scales; " +
                          $"{left} stand at rest all through and are left to the game's own animation (rotations of {string.Join(", ", bones.Take(12))}{(bones.Count > 12 ? "…" : "")}). " +
                          "Mjolnir > Animation > Keep Every Bone keeps them in the clip.");
        }

        private static string Part(string property)
        {
            int dot = property.IndexOf('.');
            string part = dot < 0 ? property : property.Substring(0, dot);
            return part is "m_LocalRotation" or "m_LocalPosition" or "m_LocalScale" ? part : null;
        }

        private static bool AtRest(AnimationClip clip, List<EditorCurveBinding> bindings, Transform bone, string part)
        {
            // Each axis's curve once: the clip hands out a copy of a curve each time it is asked.
            var curves = new Dictionary<string, AnimationCurve>(StringComparer.Ordinal);
            foreach (var binding in bindings)
                if (binding.propertyName.StartsWith(part + ".", StringComparison.Ordinal) && !curves.ContainsKey(binding.propertyName.Substring(part.Length + 1)))
                    curves[binding.propertyName.Substring(part.Length + 1)] = AnimationUtility.GetEditorCurve(clip, binding);
            float Value(string axis, float time) => curves.TryGetValue(axis, out var curve) && curve != null ? curve.Evaluate(time) : float.NaN;
            int frames = Mathf.Max(1, Mathf.CeilToInt(clip.length * Mathf.Max(clip.frameRate, 1f)));
            for (int i = 0; i <= frames; i++)
            {
                float time = clip.length * i / frames;
                switch (part)
                {
                    case "m_LocalRotation":
                        var q = new Quaternion(Value("x", time), Value("y", time), Value("z", time), Value("w", time));
                        if (float.IsNaN(q.x + q.y + q.z + q.w) || Quaternion.Angle(q.normalized, bone.localRotation) > RestAngle) return false;
                        break;
                    case "m_LocalPosition":
                        var p = new Vector3(Value("x", time), Value("y", time), Value("z", time));
                        if (float.IsNaN(p.x + p.y + p.z) || Vector3.Distance(p, bone.localPosition) > RestDistance) return false;
                        break;
                    default:
                        var s = new Vector3(Value("x", time), Value("y", time), Value("z", time));
                        if (float.IsNaN(s.x + s.y + s.z) || Vector3.Distance(s, bone.localScale) > RestScale) return false;
                        break;
                }
            }
            return true;
        }

        private const float RestAngle = 0.01f;     // degrees
        private const float RestDistance = 0.00001f; // 0.01 mm
        private const float RestScale = 0.0001f;

        /// <summary>The import setting that keeps every bone in a file's clips, rest poses included (off by default).</summary>
        public const string KeepEveryBoneSetting = "mjolnir:keep-every-bone";

        public static bool KeepsEveryBone(AssetImporter importer) => importer.userData?.Contains(KeepEveryBoneSetting) == true;

        [MenuItem("Mjolnir/Animation/Keep Every Bone", priority = 61)]
        [MenuItem("Assets/Mjolnir/Keep Every Bone")]
        private static void ToggleKeepEveryBone()
        {
            foreach (string path in SelectedModelFiles())
            {
                var importer = AssetImporter.GetAtPath(path);
                bool keep = !KeepsEveryBone(importer);
                importer.userData = Marked(importer.userData, KeepEveryBoneSetting, keep);
                importer.SaveAndReimport();
                Debug.Log($"Mjolnir kit: {path}: {(keep ? "its clips keep every bone, those at rest too" : "its clips leave the bones at rest to the game")}");
            }
        }

        [MenuItem("Mjolnir/Animation/Keep Every Bone", true)]
        [MenuItem("Assets/Mjolnir/Keep Every Bone", true)]
        private static bool CanToggleKeepEveryBone()
        {
            var files = SelectedModelFiles();
            bool keeps = files.Count > 0 && files.All(f => KeepsEveryBone(AssetImporter.GetAtPath(f)));
            Menu.SetChecked("Mjolnir/Animation/Keep Every Bone", keeps);
            Menu.SetChecked("Assets/Mjolnir/Keep Every Bone", keeps);
            return files.Count > 0;
        }

        // An importer's user data with a marker of the kit's on or off, the other words in it (other markers) kept.
        private static string Marked(string data, string marker, bool on)
        {
            var words = (data ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != marker).ToList();
            if (on) words.Add(marker);
            return string.Join(" ", words);
        }

        private static List<string> SelectedModelFiles() =>
            Selection.objects.Select(AssetDatabase.GetAssetPath)
                     .Where(p => p.StartsWith(BundleBuilder.ModsFolder + "/", StringComparison.Ordinal) && AssetImporter.GetAtPath(p) is ModelImporter)
                     .Distinct().ToList();

        /// <summary>
        /// A path of the file as the game's skeleton names it: from <c>master</c> on, <c>master</c> itself the clip's root
        /// (root motion), a skeleton without it put under it; null for the program's own nodes above it; others as they are.
        /// </summary>
        public static string GamePath(string path)
        {
            if (path.Length == 0) return path;
            string[] parts = path.Split('/');
            int master = Array.IndexOf(parts, Master);
            if (master >= 0)
                return master == parts.Length - 1 ? "" : string.Join("/", parts.Skip(master + 1).Prepend(Master));
            if (parts[0].StartsWith("Bip001", StringComparison.Ordinal) || parts[0].StartsWith("Bone ", StringComparison.Ordinal))
                return Master + "/" + path;
            return parts.Any(p => p.StartsWith("Bip001", StringComparison.Ordinal)) ? path : null;
        }

        /// <summary>
        /// A path of the file as a skeleton of the game that is not the people's names it: from its root bone on (the deer's and
        /// the dogs' <c>RigRoot</c>), the root bone itself the clip's root (root motion), a path that starts below it (the
        /// armature exported alone: <c>RigPelvis/…</c>) put under it; null for the program's own nodes above it.
        /// </summary>
        public static string GamePath(string path, GameSkeleton skeleton)
        {
            if (path.Length == 0) return path;
            string[] parts = path.Split('/');
            int at = Array.IndexOf(parts, skeleton.RootBone);
            if (at >= 0)
                return at == parts.Length - 1 ? "" : string.Join("/", parts.Skip(at + 1).Prepend(skeleton.RootBone));
            for (int i = 0; i < parts.Length; i++)
                if (skeleton.UnderRoot.Contains(parts[i]))
                    return string.Join("/", parts.Skip(i).Prepend(skeleton.RootBone));
            return null;
        }
    }
}
