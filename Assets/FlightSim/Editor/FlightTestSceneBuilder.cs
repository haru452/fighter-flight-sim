using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FlightSim.EditorTools
{
    /// <summary>
    /// Builds Assets/Scenes/FlightTest.unity (manual) and Assets/Scenes/AutopilotTest.unity (autopilot): the aircraft (Raptor3D FA_N26 model, or a primitive placeholder when the
    /// model is not in the project), chase and cockpit cameras, ground with distance markers, and the FlightSim object
    /// (runner, input, overlay). Run from the menu or in batch mode:
    /// Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod FlightSim.EditorTools.FlightTestSceneBuilder.Build
    /// </summary>
    public static class FlightTestSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/FlightTest.unity";
        private const string MaterialDir = "Assets/FlightSim/Materials";
        public const string ConfigPath = "Assets/FlightSim/Config/F16.asset";
        private const string ActionsPath = "Assets/FlightSim/Input/FlightControls.inputactions";
        private const float FarClip = 40000f;
        private const string ModelPrefabPath = "Assets/Raptor3D/FA_N26/0_Prefabs/FA_N26_Color_0_Prefab.prefab";
        private const float PlaceholderLength = 15f;
        private static readonly Vector3 PlaceholderEye = new Vector3(0f, 1.0f, 3.6f);
        /// <summary>FA_N26 needs no rotation (see BuildModel).</summary>
        private static readonly Quaternion ModelRotation = Quaternion.identity;
        /// <summary>
        /// Pilot's eye in the unrotated, unscaled prefab, about 0.5 m above the canopy top (y 2.45 at z 5.5-6.5). Inside
        /// the low canopy the nose falls away more steeply than the line of sight and is culled, so nothing of the
        /// aircraft is visible; from here the nose is in view as an attitude reference.
        /// </summary>
        private static readonly Vector3 ModelEyeNative = new Vector3(0f, 2.93f, 5.6f);

        public const string AutopilotScenePath = "Assets/Scenes/AutopilotTest.unity";

        [MenuItem("FlightSim/Build FlightTest Scene")]
        public static void Build()
        {
            BuildScene(ScenePath, (sim, actions) =>
            {
                var pilot = sim.AddComponent<PilotInput>();
                Set(pilot, "actions", actions);
                var runner = sim.AddComponent<FlightSimRunner>();
                Set(runner, "pilot", pilot);
                return runner;
            }, AddWeaponsRange);
        }

        /// <summary>Manual scene only: the target aircraft (same model) and the weapons range display.</summary>
        private static void AddWeaponsRange(GameObject sim, FlightRunnerBase runner, Dictionary<string, Material> mats)
        {
            Transform target = BuildAircraft(mats, out _, out _);
            target.name = "Target";
            target.position = new Vector3(0f, 3000f, 1500f);
            var view = sim.AddComponent<WeaponsRangeView>();
            Set(view, "runner", runner);
            Set(view, "target", target);
        }

        /// <summary>Builds Assets/Scenes/AutopilotTest.unity: the same aircraft, ground and cameras, flown by the autopilot.</summary>
        [MenuItem("FlightSim/Build AutopilotTest Scene")]
        public static void BuildAutopilot()
        {
            BuildScene(AutopilotScenePath, (sim, actions) =>
            {
                var input = sim.AddComponent<AutopilotInput>();
                Set(input, "actions", actions);
                var runner = sim.AddComponent<AutopilotRunner>();
                Set(runner, "input", input);
                return runner;
            });
        }

        private static void BuildScene(string scenePath,
                                       System.Func<GameObject, InputActionAsset, FlightRunnerBase> addRunner,
                                       System.Action<GameObject, FlightRunnerBase, Dictionary<string, Material>>
                                           addExtras = null)
        {
            // Load assets after NewScene: opening a new single scene unloads unused assets loaded before it.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            if (actions == null) throw new System.InvalidOperationException("missing " + ActionsPath);

            var mats = new Dictionary<string, Material>
            {
                { "Body", Mat("AircraftBody", new Color(0.55f, 0.58f, 0.62f)) },
                { "Fin", Mat("AircraftFin", new Color(0.25f, 0.27f, 0.32f)) },
                { "Canopy", Mat("AircraftCanopy", new Color(0.15f, 0.35f, 0.55f)) },
                { "Left", Mat("NavLeftRed", Color.red) },
                { "Right", Mat("NavRightGreen", Color.green) },
                { "Ground", Mat("Ground", new Color(0.28f, 0.42f, 0.22f)) },
                { "Marker", Mat("Marker", new Color(0.9f, 0.55f, 0.15f)) },
            };

            Transform aircraft = BuildAircraft(mats, out float length, out Vector3 eye);
            BuildGround(mats);

            Light sun = Object.FindFirstObjectByType<Light>();
            if (sun != null) sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            Camera chase = Camera.main;
            chase.name = "ChaseCamera";
            chase.farClipPlane = FarClip;
            chase.nearClipPlane = 0.5f;
            var chaseCam = chase.gameObject.AddComponent<ChaseCamera>();
            chaseCam.Target = aircraft;
            // Distance behind and height above grow with the aircraft (4 m up, 22 m back for a 15 m aircraft).
            SetVector(chaseCam, "offset", new Vector3(0f, 4f, -22f) * (length / PlaceholderLength));

            var cockpitGo = new GameObject("CockpitCamera");
            Camera cockpit = cockpitGo.AddComponent<Camera>();
            cockpit.farClipPlane = FarClip;
            cockpit.nearClipPlane = 0.1f;
            cockpit.fieldOfView = 70f;
            cockpit.enabled = false;
            var cockpitCam = cockpitGo.AddComponent<CockpitCamera>();
            cockpitCam.Target = aircraft;
            SetVector(cockpitCam, "eyeOffset", eye);

            var sim = new GameObject("FlightSim");
            FlightRunnerBase runner = addRunner(sim, actions);
            Set(runner, "config", LoadOrCreateConfig());
            Set(runner, "aircraft", aircraft);
            Set(runner, "chaseCamera", chase);
            Set(runner, "cockpitCamera", cockpit);
            var overlay = sim.AddComponent<DebugOverlay>();
            Set(overlay, "runner", runner);
            if (addExtras != null) addExtras(sim, runner, mats);

            // Start pose so the scene looks right before Play (the runner overwrites it on Start).
            aircraft.position = new Vector3(0f, 3000f, 0f);

            EditorSceneManager.SaveScene(scene, scenePath);
            AddToBuildSettings(scenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("FlightTestSceneBuilder: wrote " + scenePath);
        }

        private static Transform BuildAircraft(Dictionary<string, Material> m, out float length, out Vector3 eye)
        {
            var root = new GameObject("F16").transform;
            Transform placeholder = BuildPlaceholder(root, m);
            Transform model = BuildModel(root, out length, out eye);
            if (model == null)
            {
                Debug.LogWarning("FlightTestSceneBuilder: " + ModelPrefabPath + " not found, using the primitive placeholder");
                length = PlaceholderLength;
                eye = PlaceholderEye;
                return root;
            }
            // The scene keeps both: at run time the placeholder shows only if the model's meshes are missing
            // (the Raptor3D asset is not in the repository, so a fresh clone has the scene but not the meshes).
            placeholder.gameObject.SetActive(false);
            var fallback = root.gameObject.AddComponent<AircraftVisualFallback>();
            Set(fallback, "model", model.gameObject);
            Set(fallback, "placeholder", placeholder.gameObject);
            return root;
        }

        /// <summary>
        /// FA_N26 as an unpacked child of the root. Measured in batch mode (Unity 6000.6): the prefab's renderer bounds
        /// are 14.08 m (x, span) by 4.74 m (y) by 20.76 m (z, length), centre (0, 2.43, 1.12); the nose is the narrow end
        /// at +z and the fins are at +y, so the model already has nose = +z, up = +y, right wing = +x and needs no
        /// rotation. 20.76 m is a plausible length, so native scale is kept; outside 10-25 m it is scaled to 15 m.
        /// </summary>
        private static Transform BuildModel(Transform root, out float length, out Vector3 eye)
        {
            length = 0f;
            eye = Vector3.zero;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPrefabPath);
            if (prefab == null) return null;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "FA_N26";
            // The flight core does the physics: no colliders or rigid bodies on the visual.
            foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            go.transform.SetPositionAndRotation(Vector3.zero, ModelRotation);
            go.transform.localScale = Vector3.one;
            Bounds b = RendererBounds(go);
            float native = b.size.z;
            float scale = native >= 10f && native <= 25f ? 1f : PlaceholderLength / native;
            Debug.Log("FlightTestSceneBuilder: FA_N26 bounds size " + b.size.ToString("F2") + " centre "
                      + b.center.ToString("F2") + ", scale " + scale);

            // Centre the model's bounds on the root (the root is the flight core's reference point).
            go.transform.SetParent(root, false);
            go.transform.localRotation = ModelRotation;
            go.transform.localScale = Vector3.one * scale;
            go.transform.localPosition = -b.center * scale;
            length = native * scale;
            eye = (ModelEyeNative - b.center) * scale;
            return go.transform;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) throw new System.InvalidOperationException("FA_N26 prefab has no renderers");
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static Transform BuildPlaceholder(Transform root, Dictionary<string, Material> m)
        {
            var placeholder = new GameObject("Placeholder").transform;
            placeholder.SetParent(root, false);
            // Unity local axes: x = right wing, y = up, z = nose. About 15 m long, 9.5 m span.
            Part(placeholder, PrimitiveType.Capsule, "Fuselage", new Vector3(0f, 0f, 0f), new Vector3(90f, 0f, 0f),
                 new Vector3(1.3f, 7.5f, 1.3f), m["Body"]);
            Part(placeholder, PrimitiveType.Sphere, "Canopy", new Vector3(0f, 0.65f, 3.6f), Vector3.zero,
                 new Vector3(0.8f, 0.7f, 2.4f), m["Canopy"]);
            Part(placeholder, PrimitiveType.Cube, "Wing", new Vector3(0f, -0.1f, -1.0f), Vector3.zero,
                 new Vector3(9.5f, 0.15f, 3.2f), m["Body"]);
            Part(placeholder, PrimitiveType.Cube, "WingTipLeft", new Vector3(-4.75f, -0.1f, -1.0f), Vector3.zero,
                 new Vector3(0.3f, 0.3f, 1.5f), m["Left"]);
            Part(placeholder, PrimitiveType.Cube, "WingTipRight", new Vector3(4.75f, -0.1f, -1.0f), Vector3.zero,
                 new Vector3(0.3f, 0.3f, 1.5f), m["Right"]);
            Part(placeholder, PrimitiveType.Cube, "HorizontalTail", new Vector3(0f, 0f, -6.2f), Vector3.zero,
                 new Vector3(5.5f, 0.1f, 1.6f), m["Body"]);
            Part(placeholder, PrimitiveType.Cube, "VerticalFin", new Vector3(0f, 1.9f, -5.8f), Vector3.zero,
                 new Vector3(0.15f, 3.0f, 2.2f), m["Fin"]);
            return placeholder;
        }

        private static void BuildGround(Dictionary<string, Material> m)
        {
            var world = new GameObject("World").transform;
            // Plane is 10 m per unit scale: 4000 -> 40 km square centred on the start point.
            Part(world, PrimitiveType.Plane, "Ground", Vector3.zero, Vector3.zero, new Vector3(4000f, 1f, 4000f), m["Ground"]);
            // Towers every 2 km (made at run time by GroundMarkers, so the scene file stays small).
            var markers = new GameObject("GroundMarkers").AddComponent<GroundMarkers>();
            markers.transform.SetParent(world, false);
            Set(markers, "material", m["Marker"]);
        }

        private static void Part(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 euler,
                                 Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Material Mat(string name, Color color)
        {
            if (!AssetDatabase.IsValidFolder(MaterialDir)) AssetDatabase.CreateFolder("Assets/FlightSim", "Materials");
            string path = MaterialDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) throw new System.InvalidOperationException("URP Lit shader not found");
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>The shared aircraft settings asset; created with the defaults (xcg 0.30, 150 m/s, 3000 m) if missing.</summary>
        public static AircraftConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<AircraftConfig>(ConfigPath);
            if (config != null) return config;
            if (!AssetDatabase.IsValidFolder("Assets/FlightSim/Config")) AssetDatabase.CreateFolder("Assets/FlightSim", "Config");
            config = ScriptableObject.CreateInstance<AircraftConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            AssetDatabase.SaveAssets();
            return config;
        }

        private static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) throw new System.InvalidOperationException(target.GetType().Name + " has no field " + field);
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (p.objectReferenceValue == null)
                throw new System.InvalidOperationException("could not assign " + field + " on " + target.GetType().Name);
        }

        private static void SetVector(Object target, string field, Vector3 value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) throw new System.InvalidOperationException(target.GetType().Name + " has no field " + field);
            p.vector3Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == scenePath);
            // The manual scene stays first (the one a build starts with); the autopilot scene goes after it.
            if (scenePath == ScenePath) scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            else scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
