using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Mjolnir.ModKit
{
    /// <summary>
    /// The scene the game's characters stand in, at rest, for a mod's animations to be played on them: a ground of one-metre
    /// squares (root motion shows against it), a sun from the front above, a sky lighting the shadows as a clear day's does, a
    /// fixed exposure, a camera in front, and every imported skeleton (with its model, when the game wrote one) in a line, named
    /// in the scene view. Made in code into <c>Assets/Mjolnir/Preview</c> the first time (git-ignored: made again when missing);
    /// the characters follow every Import Rigs. The animation preview plays a clip on them without changing the scene.
    /// </summary>
    [InitializeOnLoad]
    public static class PreviewStage
    {
        public const string Folder = "Assets/Mjolnir/Preview";
        public const string ScenePath = Folder + "/Mjolnir Preview.unity";
        public const string CharactersName = "Characters";
        private const float GroundSize = 200;  // metres a side
        private const float SunLux = 100000;   // direct sunlight
        private const float SkyLux = 20000;    // a clear sky's light on the ground beside it
        private const float Exposure = 14.5f;  // EV100 for them
        private const float Gap = 0.6f;        // metres between two characters' arms held out
        private const float BareSpacing = 2f;  // skeletons without a model
        private const int Columns = 6;         // how many stand in one line of a group at most
        private const float LineWidth = 26f;   // metres a line is laid out to: fewer stand in a line of large models
        private const float LineGap = 6f;      // metres between two groups
        private const float NameReach = 32f;   // metres: a skeleton's name is drawn while the eye is this near
        private const string GridKey = "Mjolnir.PreviewStage.Grid";

        // The groups, front to back: the player's bodies nearest the camera, then the villagers, the beasts and the enemies.
        private static readonly RigKind[] Groups = { RigKind.Character, RigKind.Villager, RigKind.Animal, RigKind.Enemy };

        // What each group is called where it stands.
        private static readonly Dictionary<RigKind, string> s_groupNames = new Dictionary<RigKind, string>
        {
            [RigKind.Character] = "Characters",
            [RigKind.Villager] = "Villagers",
            [RigKind.Animal] = "Animals",
            [RigKind.Enemy] = "Enemies",
        };

        // What the people's skeletons are in the game; a creature's own file says it (RigInfo.Covers).
        private static readonly Dictionary<string, string> s_roles = new Dictionary<string, string>
        {
            ["ragnar"] = "the player, male",
            ["aska"] = "the player, female",
            ["peasant_male"] = "villager, male",
            ["peasant_female"] = "villager, female",
        };

        static PreviewStage()
        {
            SceneView.duringSceneGui += DrawNames;
            EditorSceneManager.activeSceneChangedInEditMode += (_, scene) =>
            {
                if (scene.path != ScenePath) GiveGridBack();
            };
        }

        /// <summary>True while the stage is the open scene.</summary>
        public static bool IsOpen => SceneManager.GetActiveScene().path == ScenePath;

        [MenuItem("Mjolnir/Animation/Open Preview Stage", priority = 41)]
        public static void OpenFromMenu() => Open();

        /// <summary>
        /// Opens the stage (made first when missing) with its characters as the kit has them, asking to save the scene open
        /// before; false when the user kept that scene.
        /// </summary>
        public static bool Open()
        {
            if (IsOpen)
            {
                Sharpen();
                SyncCharacters();
                return true;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            else Make();
            Sharpen();
            SyncCharacters();
            Frame();
            return true;
        }

        // No motion blur on the stage: HDRP's default profile has it on, and a pose that moves between two frames of the scene
        // view (few, while the editor is in the background) left ghosts of arms beside the characters. Also for a stage made
        // before (its profile is the stage's own asset).
        private static void Sharpen()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{Folder}/Sky and Exposure.asset");
            if (profile == null || (profile.TryGet<MotionBlur>(out var existing) && existing.intensity.overrideState && existing.intensity.value == 0)) return;
            if (!profile.TryGet<MotionBlur>(out var blur))
            {
                blur = profile.Add<MotionBlur>(false);
                AssetDatabase.AddObjectToAsset(blur, profile);
            }
            blur.intensity.Override(0f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The characters standing on the open stage: each skeleton's object, none when the stage is not open.</summary>
        public static List<GameObject> Characters()
        {
            var root = IsOpen ? GameObject.Find("/" + CharactersName) : null;
            return root == null ? new List<GameObject>() : InstancesUnder(root.transform);
        }

        /// <summary>
        /// Puts every imported skeleton on the open stage, in a line, and takes away those no longer imported; the scene is
        /// saved when that changed it. Nothing when the stage is not open (it is brought up to date when it opens).
        /// </summary>
        public static void SyncCharacters()
        {
            if (!IsOpen) return;
            var root = GameObject.Find("/" + CharactersName);
            if (root == null) root = new GameObject(CharactersName);
            bool changed = Populate(root.transform, HideFlags.None);
            changed |= FitGround(root.transform);
            if (changed) EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }

        // The ground as large as what stands on it, so a stage with every beast and enemy on it never runs off its edge: a
        // plane is 10 m a side and its squares are a metre, so the texture repeats half as often as the plane is scaled.
        private static bool FitGround(Transform characters)
        {
            var ground = GameObject.Find("/Ground");
            var holders = characters.Cast<Transform>().SelectMany(g => g.Cast<Transform>()).ToList();
            if (ground == null || holders.Count == 0) return false;
            float reach = holders.Max(h => Mathf.Max(Mathf.Abs(h.position.x), Mathf.Abs(h.position.z))) + 10;
            float side = Mathf.Max(GroundSize, Mathf.Ceil(reach * 2 / 20) * 20);
            if (Mathf.Abs(ground.transform.localScale.x * 10 - side) < 0.01f) return false;
            ground.transform.localScale = Vector3.one * (side / 10);
            var material = ground.GetComponent<MeshRenderer>()?.sharedMaterial;
            if (material != null)
            {
                material.SetTextureScale("_BaseColorMap", Vector2.one * (side / 2));
                EditorUtility.SetDirty(material);
            }
            return true;
        }

        /// <summary>
        /// Every imported skeleton under <paramref name="parent"/>, laid out group by group: one object per group
        /// (Characters, Villagers, Animals, Enemies) holding its skeletons in lines, each in a holder of its own name (the
        /// skeleton at the holder's origin, so a clip's root motion moves it from there). Inside a group the largest stand in
        /// front and a line's step, across and along, is its own largest model plus a gap, so a line of wolves stands close and
        /// the raven drake has the room its wings need; every line is centred on the camera's axis and holds at most
        /// <see cref="Columns"/>, or fewer when its step is wide. The groups stand front to back: the player's bodies nearest the
        /// camera, then the villagers, the beasts and the enemies. True when it added, removed or moved one.
        /// </summary>
        public static bool Populate(Transform parent, HideFlags flags)
        {
            bool changed = false;
            var rigs = KitCommon.RigsInOrder();
            var groups = Groups.Select(k => new { Kind = k, Rigs = rigs.Where(r => KitCommon.KindOf(r) == k).ToList() })
                               .Where(g => g.Rigs.Count > 0).ToList();

            // One object per group, in order; a group with nothing in it goes.
            var names = new HashSet<string>(groups.Select(g => s_groupNames[g.Kind]));
            foreach (Transform child in parent.Cast<Transform>().ToList())
                if (!names.Contains(child.name))
                {
                    Object.DestroyImmediate(child.gameObject);
                    changed = true;
                }
            var holders = new List<Place>();
            for (int g = 0; g < groups.Count; g++)
            {
                var inGroup = groups[g].Rigs;
                string name = s_groupNames[groups[g].Kind];
                var group = parent.Find(name);
                if (group == null)
                {
                    group = new GameObject(name) { hideFlags = flags }.transform;
                    group.SetParent(parent, false);
                    group.localPosition = Vector3.zero;
                    changed = true;
                }
                group.SetSiblingIndex(g);
                foreach (Transform holder in group.Cast<Transform>().ToList())
                {
                    if (inGroup.Contains(holder.name) && Instance(holder) != null) continue;
                    Object.DestroyImmediate(holder.gameObject);
                    changed = true;
                }
                var mine = new List<Place>();
                foreach (string rig in inGroup)
                {
                    var holder = group.Find(rig);
                    if (holder == null)
                    {
                        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{RigImporter.RigsFolder}/{rig}.prefab");
                        if (prefab == null) continue;
                        holder = new GameObject(rig) { hideFlags = flags }.transform;
                        holder.SetParent(group, false);
                        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
                        instance.hideFlags = flags;
                        changed = true;
                    }
                    var size = Size(Instance(holder));
                    mine.Add(new Place { Holder = holder, Across = size.x, Along = size.y });
                }
                // The largest in front of its group, the rest in order behind it; the hierarchy keeps the group's own order.
                for (int i = 0; i < mine.Count; i++) mine[i].Holder.SetSiblingIndex(i);
                holders.Add(new Place { Group = g });  // marks where a group starts
                holders.AddRange(mine.OrderByDescending(h => h.Across).ThenBy(h => h.Holder.name, System.StringComparer.OrdinalIgnoreCase));
            }

            if (AnimationMode.InAnimationMode() && !changed) return false;
            foreach (var (holder, at) in Layout(holders))
            {
                if ((holder.localPosition - at).sqrMagnitude < 0.0001f) continue;
                holder.localPosition = at;
                changed = true;
            }
            return changed;
        }

        // Where each skeleton stands: lines of a step of their own (the line's largest model plus a gap), the widest lines
        // first, every line centred on x 0 and the lines running to -Z, a line's width left free between two groups.
        private static List<(Transform Holder, Vector3 At)> Layout(List<Place> holders)
        {
            var places = new List<(Transform, Vector3)>();
            float z = 0;
            int group = -1;
            for (int i = 0; i < holders.Count;)
            {
                if (holders[i].Holder == null)
                {
                    if (group >= 0) z -= LineGap;    // a line's width between two groups
                    group = holders[i].Group;
                    i++;
                    continue;
                }
                float step = Mathf.Max(BareSpacing, holders[i].Across + Gap);
                int columns = Mathf.Clamp((int)(LineWidth / step), 1, Columns);
                int count = 0;
                while (count < columns && i + count < holders.Count && holders[i + count].Holder != null) count++;
                float depth = BareSpacing;
                for (int c = 0; c < count; c++) depth = Mathf.Max(depth, holders[i + c].Along + Gap);
                z -= depth / 2;
                for (int c = 0; c < count; c++)
                    // The characters face +Z, so +X is the camera's left.
                    places.Add((holders[i + c].Holder, new Vector3(step * ((count - 1) / 2f - c), 0, z)));
                z -= depth / 2;
                i += count;
            }
            return places;
        }

        // Where one skeleton stands while the stage is laid out; a mark with no holder opens a group.
        private sealed class Place
        {
            public Transform Holder;
            public float Across, Along;
            public int Group;
        }

        /// <summary>The skeletons' objects under a parent made by <see cref="Populate"/> (its groups' holders).</summary>
        public static List<GameObject> InstancesUnder(Transform parent) =>
            parent.Cast<Transform>().SelectMany(group => group.Cast<Transform>()).Select(Instance).Where(i => i != null).ToList();

        /// <summary>The scene view looking at every group from the front, a little above.</summary>
        public static void Frame()
        {
            var view = SceneView.lastActiveSceneView;
            if (view == null) return;
            var characters = Characters();
            float width = 4, depth = 0;
            if (characters.Count > 0)
            {
                width = characters.Max(c => c.transform.position.x) - characters.Min(c => c.transform.position.x) + 2;
                depth = characters.Max(c => c.transform.position.z) - characters.Min(c => c.transform.position.z);
            }
            // The grid lies on the ground, flickering over its squares: off while the stage is open, given back after.
            if (!SessionState.GetBool(GridKey + ".Taken", false))
            {
                SessionState.SetBool(GridKey, view.showGrid);
                SessionState.SetBool(GridKey + ".Taken", true);
            }
            view.showGrid = false;
            // The front line stands at z 0 and the groups behind run to -Z: the eye goes to the middle of the whole block,
            // raised with it, and the view is as far back as the wider of its width and its depth needs.
            var middle = new Vector3(0, 1 + depth * 0.05f, -depth / 2);
            view.LookAt(middle, Quaternion.Euler(18, 180, 0), Mathf.Max(1.5f, Mathf.Max(width, depth) * 0.45f), false, true);
        }

        private static void GiveGridBack()
        {
            if (!SessionState.GetBool(GridKey + ".Taken", false)) return;
            SessionState.SetBool(GridKey + ".Taken", false);
            var view = SceneView.lastActiveSceneView;
            if (view != null) view.showGrid = SessionState.GetBool(GridKey, true);
        }

        private static GameObject Instance(Transform holder) => holder.childCount > 0 ? holder.GetChild(0).gameObject : null;

        /// <summary>
        /// How much room a model takes: across (the larger of its width and its height, so a clip that holds its arms out still
        /// fits) and along (the larger of its depth and its height). Zero for a skeleton without a model.
        /// </summary>
        private static Vector2 Size(GameObject rig)
        {
            if (rig == null) return Vector2.zero;
            var renderers = rig.GetComponentsInChildren<Renderer>().Where(r => r.gameObject.activeInHierarchy).ToList();
            if (renderers.Count == 0) return Vector2.zero;
            var bounds = new Bounds(rig.transform.position, Vector3.zero);
            foreach (var r in renderers) bounds.Encapsulate(Reach(r));
            return new Vector2(Mathf.Max(bounds.size.x, bounds.size.y), Mathf.Max(bounds.size.z, bounds.size.y));
        }

        // A renderer's room in the world. A skinned mesh snapped from the game (a part the game keeps unreadable) has no bones
        // to compute its bounds from until it is drawn, and reads empty in the editor: its mesh's own bounds stand in.
        private static Bounds Reach(Renderer renderer)
        {
            var bounds = renderer.bounds;
            if (bounds.size.sqrMagnitude > 0.0001f) return bounds;
            var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) return bounds;
            var scale = renderer.transform.lossyScale;
            return new Bounds(renderer.transform.position,
                              Vector3.Scale(mesh.bounds.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))));
        }

        // Each skeleton's name and what it is in the game, above its head, and each group's name over its first line, while
        // the stage is open.
        private static void DrawNames(SceneView view)
        {
            if (!IsOpen || Event.current.type != EventType.Repaint) return;
            var style = new GUIStyle(EditorStyles.whiteBoldLabel) { alignment = TextAnchor.MiddleCenter };
            var small = new GUIStyle(EditorStyles.whiteMiniLabel) { alignment = TextAnchor.MiddleCenter };
            var group = new GUIStyle(EditorStyles.whiteLargeLabel) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            // A group's name stands on the ground in front of it, always drawn; a skeleton's own name only while the eye is
            // near enough to read it, or the names of thirty-seven of them lie over one another.
            var eye = view.camera != null ? view.camera.transform.position : Vector3.zero;
            var root = GameObject.Find("/" + CharactersName);
            foreach (Transform block in root != null ? root.transform.Cast<Transform>() : Enumerable.Empty<Transform>())
            {
                var holders = block.Cast<Transform>().ToList();
                if (holders.Count == 0) continue;
                float front = holders.Max(h => h.position.z);
                var line = holders.Where(h => Mathf.Abs(h.position.z - front) < 0.01f).ToList();
                Handles.Label(new Vector3(line.Average(h => h.position.x), 0.3f, front + 2.5f), block.name, group);
            }
            foreach (var character in Characters())
            {
                if ((character.transform.position - eye).sqrMagnitude > NameReach * NameReach) continue;
                var top = character.transform.position + Vector3.up * 2.25f; // over the character as a clip moves it
                Handles.Label(top, character.name, style);
                string what = s_roles.TryGetValue(character.name, out string role) ? role : Covers(character.name);
                if (what.Length > 0) Handles.Label(top - Vector3.up * 0.13f, what, small);
            }
        }

        // The game's creatures on a skeleton, for its line in the scene view: the first few of them.
        private static string Covers(string rig)
        {
            var covers = KitCommon.Covers(rig);
            if (covers.Length == 0) return "";
            if (covers.Length <= 3) return string.Join(", ", covers);
            return string.Join(", ", covers.Take(3)) + $" +{covers.Length - 3}";
        }

        private static void Make()
        {
            Directory.CreateDirectory(Folder);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Sky and exposure: HDRP's own sky picture, as bright as a clear day's sky (a physically based sky stayed black in
            // the kit), lighting the shadows as it is (Dynamic: the default profile's Static wants a baked sky, and the
            // shadowed side of a model was black), and a fixed exposure for the sun, so a model reads the same whatever the
            // camera looks at.
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var environment = profile.Add<VisualEnvironment>(false);
            environment.skyType.Override((int)SkyType.HDRI);
            environment.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            var sky = profile.Add<HDRISky>(false);
            sky.skyIntensityMode.Override(SkyIntensityMode.Lux);
            sky.desiredLuxValue.Override(SkyLux);
            var exposure = profile.Add<UnityEngine.Rendering.HighDefinition.Exposure>(false);
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(Exposure);
            AssetDatabase.CreateAsset(profile, $"{Folder}/Sky and Exposure.asset");
            foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
            var volume = new GameObject("Sky and Exposure").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            // The sun from the front left, above: the characters face +Z, toward the camera.
            var sun = new GameObject("Sun");
            sun.transform.SetPositionAndRotation(new Vector3(0, 12, -6), Quaternion.Euler(40, 150, 0)); // its icon above the line
            var light = sun.AddComponent<Light>();
            if (sun.GetComponent<HDAdditionalLightData>() == null) sun.AddComponent<HDAdditionalLightData>();
            light.type = LightType.Directional;
            light.lightUnit = LightUnit.Lux;
            light.intensity = SunLux;
            light.useColorTemperature = true;
            light.colorTemperature = 5500;
            light.shadows = LightShadows.Soft;

            // The ground: squares a metre wide in two close tones, at y 0 where the characters' roots stand.
            var checker = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = "Ground Squares" };
            var pale = new Color(0.46f, 0.45f, 0.42f);
            var deep = new Color(0.40f, 0.39f, 0.36f);
            checker.SetPixels(new[] { pale, deep, deep, pale });
            checker.Apply();
            AssetDatabase.CreateAsset(checker, $"{Folder}/Ground Squares.asset");
            var material = new Material(Shader.Find("HDRP/Lit")) { name = "Ground" };
            material.SetTexture("_BaseColorMap", checker);
            material.SetTextureScale("_BaseColorMap", Vector2.one * (GroundSize / 2)); // a texture repeat is 2 m: two squares
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0.1f);
            HDMaterial.ValidateMaterial(material);
            AssetDatabase.CreateAsset(material, $"{Folder}/Ground.mat");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = Vector3.one * (GroundSize / 10); // a plane is 10 m a side
            ground.GetComponent<MeshRenderer>().sharedMaterial = material;

            // A camera in front, for the game view.
            var camera = new GameObject("Main Camera") { tag = "MainCamera" };
            camera.transform.SetPositionAndRotation(new Vector3(0, 1.4f, 13), Quaternion.Euler(3, 180, 0));
            camera.AddComponent<Camera>().fieldOfView = 40;
            if (camera.GetComponent<HDAdditionalCameraData>() == null) camera.AddComponent<HDAdditionalCameraData>();

            new GameObject(CharactersName);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"Mjolnir kit: the preview stage made at {ScenePath}");
        }
    }
}
