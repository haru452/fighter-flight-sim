using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FlightSim.EditorTools
{
    /// <summary>
    /// Builds Assets/Scenes/FlightTest.unity: placeholder F-16 from primitives, chase and cockpit cameras, ground with
    /// distance markers, and the FlightSim object (runner, input, overlay). Run from the menu or in batch mode:
    /// Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod FlightSim.EditorTools.FlightTestSceneBuilder.Build
    /// </summary>
    public static class FlightTestSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/FlightTest.unity";
        private const string MaterialDir = "Assets/FlightSim/Materials";
        private const string ActionsPath = "Assets/FlightSim/Input/FlightControls.inputactions";
        private const float FarClip = 40000f;

        [MenuItem("FlightSim/Build FlightTest Scene")]
        public static void Build()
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

            Transform aircraft = BuildAircraft(mats);
            BuildGround(mats);

            Light sun = Object.FindFirstObjectByType<Light>();
            if (sun != null) sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            Camera chase = Camera.main;
            chase.name = "ChaseCamera";
            chase.farClipPlane = FarClip;
            chase.nearClipPlane = 0.5f;
            var chaseCam = chase.gameObject.AddComponent<ChaseCamera>();
            chaseCam.Target = aircraft;

            var cockpitGo = new GameObject("CockpitCamera");
            Camera cockpit = cockpitGo.AddComponent<Camera>();
            cockpit.farClipPlane = FarClip;
            cockpit.nearClipPlane = 0.1f;
            cockpit.fieldOfView = 70f;
            cockpit.enabled = false;
            cockpitGo.AddComponent<CockpitCamera>().Target = aircraft;

            var sim = new GameObject("FlightSim");
            var pilot = sim.AddComponent<PilotInput>();
            Set(pilot, "actions", actions);
            var runner = sim.AddComponent<FlightSimRunner>();
            Set(runner, "pilot", pilot);
            Set(runner, "aircraft", aircraft);
            Set(runner, "chaseCamera", chase);
            Set(runner, "cockpitCamera", cockpit);
            var overlay = sim.AddComponent<DebugOverlay>();
            Set(overlay, "runner", runner);

            // Start pose so the scene looks right before Play (the runner overwrites it on Start).
            aircraft.position = new Vector3(0f, 3000f, 0f);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("FlightTestSceneBuilder: wrote " + ScenePath);
        }

        private static Transform BuildAircraft(Dictionary<string, Material> m)
        {
            var root = new GameObject("F16_Placeholder").transform;
            // Unity local axes: x = right wing, y = up, z = nose. About 15 m long, 9.5 m span.
            Part(root, PrimitiveType.Capsule, "Fuselage", new Vector3(0f, 0f, 0f), new Vector3(90f, 0f, 0f),
                 new Vector3(1.3f, 7.5f, 1.3f), m["Body"]);
            Part(root, PrimitiveType.Sphere, "Canopy", new Vector3(0f, 0.65f, 3.6f), Vector3.zero,
                 new Vector3(0.8f, 0.7f, 2.4f), m["Canopy"]);
            Part(root, PrimitiveType.Cube, "Wing", new Vector3(0f, -0.1f, -1.0f), Vector3.zero,
                 new Vector3(9.5f, 0.15f, 3.2f), m["Body"]);
            Part(root, PrimitiveType.Cube, "WingTipLeft", new Vector3(-4.75f, -0.1f, -1.0f), Vector3.zero,
                 new Vector3(0.3f, 0.3f, 1.5f), m["Left"]);
            Part(root, PrimitiveType.Cube, "WingTipRight", new Vector3(4.75f, -0.1f, -1.0f), Vector3.zero,
                 new Vector3(0.3f, 0.3f, 1.5f), m["Right"]);
            Part(root, PrimitiveType.Cube, "HorizontalTail", new Vector3(0f, 0f, -6.2f), Vector3.zero,
                 new Vector3(5.5f, 0.1f, 1.6f), m["Body"]);
            Part(root, PrimitiveType.Cube, "VerticalFin", new Vector3(0f, 1.9f, -5.8f), Vector3.zero,
                 new Vector3(0.15f, 3.0f, 2.2f), m["Fin"]);
            return root;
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

        private static void AddToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
