using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Restobus.EditorTools
{
    /// <summary>
    /// Dresses the terminal hall in Unity: ceiling, light strips, warm point lights,
    /// wainscot, departure boards, planters and a waiting crowd. Rebuilds "Interior_Dressing" each run.
    /// Unity coords: hall spans x -55..55, z -52..-30, floor y 0; facade glass at z -30.
    /// </summary>
    public static class TerminalInteriorDresser
    {
        const string ToonDir = "Assets/_Project/Art/Materials/Toon/";
        const string CharDir = "Assets/_Project/Art/Terminal/Characters/";
        const float CeilingY = 6.5f;
        const float HallMinX = -54.4f, HallMaxX = 54.4f, HallFrontZ = -30.4f, HallBackZ = -51.6f;

        static Transform root;

        [MenuItem("Restobus/Dress Interior")]
        public static void Dress()
        {
            var old = GameObject.Find("Interior_Dressing");
            if (old != null) Object.DestroyImmediate(old);
            root = new GameObject("Interior_Dressing").transform;

            var ceiling = ToonMat("Int_Ceiling", new Color(0.93f, 0.9f, 0.84f));
            var strip = EmissiveMat("Int_LightStrip", new Color(1f, 0.93f, 0.8f), 3f);
            var wood = Load("M_WoodCounter");
            var navy = Load("M_SignNavy");
            var boardBody = ToonMat("Int_BoardBody", new Color(0.08f, 0.09f, 0.12f));
            var amber = EmissiveMat("Int_BoardAmber", new Color(1f, 0.62f, 0.15f), 2.5f);
            var cyan = EmissiveMat("Int_BoardHeader", new Color(0.35f, 0.75f, 1f), 2f);
            var steel = Load("M_SteelBrushed");

            float width = HallMaxX - HallMinX, depth = HallFrontZ - HallBackZ, midZ = (HallFrontZ + HallBackZ) * 0.5f;

            // Ceiling slab (renders both ways via the default cube) with three linear light strips.
            Box("Ceiling", new Vector3(0, CeilingY + 0.05f, midZ), new Vector3(width, 0.1f, depth), ceiling, false);
            foreach (var z in new[] { -34.5f, -41f, -47.5f })
                Box("LightStrip", new Vector3(0, CeilingY - 0.03f, z), new Vector3(width - 4f, 0.05f, 0.3f), strip, false);

            // Warm fill lights (Forward+ handles the count). No shadows: interior is lit by many sources.
            for (float x = -48f; x <= 48.1f; x += 12f)
                foreach (var z in new[] { -35.5f, -46f })
                {
                    var l = new GameObject("HallLight").AddComponent<Light>();
                    l.transform.SetParent(root);
                    l.transform.position = new Vector3(x, CeilingY - 1.6f, z);
                    l.type = LightType.Point;
                    l.color = new Color(1f, 0.86f, 0.68f);
                    l.intensity = 2.5f;
                    l.range = 11f;
                    l.shadows = LightShadows.None;
                }

            // Back wall: wood wainscot and a navy band.
            Box("Wainscot", new Vector3(0, 0.65f, HallBackZ + 0.08f), new Vector3(width, 1.3f, 0.06f), wood, true);
            Box("WallBand", new Vector3(0, 3.6f, HallBackZ + 0.08f), new Vector3(width, 0.35f, 0.06f), navy, true);

            // Departure boards hanging over the hall, readable from the entrance.
            foreach (var x in new[] { -6f, 20f })
                Board(new Vector3(x, 4.4f, -41.5f), boardBody, amber, cyan, steel);

            // Ticket booth partitions read as blank white boxes from the side: clad them in wood.
            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
                if (r.name.StartsWith("Tk_Part")) r.sharedMaterial = wood;

            Planters();
            Crowd();
            SpreadPeople();
            QACameras();
            SetupTraffic();
            SetupPedestrians();
            FacadeWindows();

            var probe = new GameObject("Hall_ReflectionProbe").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(root);
            probe.transform.position = new Vector3(0, 3f, midZ);
            probe.size = new Vector3(width, CeilingY, depth);
            probe.boxProjection = true;
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;

            var wall = Load("M_WallInterior");
            if (wall != null) { wall.SetColor("_BaseColor", new Color(0.88f, 0.84f, 0.77f)); EditorUtility.SetDirty(wall); }
            var floor = Load("M_TerrazzoFloor");
            if (floor != null) { floor.SetColor("_BaseColor", new Color(0.66f, 0.64f, 0.6f)); EditorUtility.SetDirty(floor); }

            TerminalTexturePainter.Paint(); // after ToonMat/wall tints above, which it overrides
            GameObjectUtility.SetStaticEditorFlags(root.gameObject, StaticEditorFlags.BatchingStatic);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        static void Board(Vector3 c, Material body, Material rows, Material header, Material rod)
        {
            const float w = 4.2f, h = 1.7f, t = 0.14f;
            Box("Board", c, new Vector3(w, h, t), body, true);
            foreach (var side in new[] { 1f, -1f })
            {
                float fz = c.z + side * (t * 0.5f + 0.005f);
                Box("BoardHeader", new Vector3(c.x, c.y + h * 0.5f - 0.17f, fz), new Vector3(w - 0.2f, 0.2f, 0.01f), header, false);
                for (int i = 0; i < 6; i++)
                {
                    float y = c.y + h * 0.5f - 0.45f - i * 0.21f;
                    Box("BoardRowTime", new Vector3(c.x - w * 0.5f + 0.45f, y, fz), new Vector3(0.6f, 0.11f, 0.01f), rows, false);
                    // Vary row length so the board reads as text, not stripes.
                    float len = 1.6f + Mathf.PerlinNoise(c.x * 0.3f, i * 0.7f) * 1.4f;
                    Box("BoardRowCity", new Vector3(c.x - w * 0.5f + 0.95f + len * 0.5f, y, fz), new Vector3(len, 0.11f, 0.01f), rows, false);
                }
            }
            foreach (var dx in new[] { -1.6f, 1.6f })
                Box("BoardRod", new Vector3(c.x + dx, (c.y + h * 0.5f + CeilingY) * 0.5f, c.z), new Vector3(0.04f, CeilingY - c.y - h * 0.5f, 0.04f), rod, false);
        }

        /// <summary>Background buildings export with metre-scale box UVs and no texture: paint a window bay (3 m x 3.5 m).</summary>
        static void FacadeWindows()
        {
            const string texPath = "Assets/_Project/Art/Terminal/Textures/T_FacadeWindowBay.png";
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var wall = new Color(0.93f, 0.91f, 0.87f);
            var frame = new Color(0.35f, 0.37f, 0.4f);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    bool win = u > 0.14f && u < 0.86f && v > 0.22f && v < 0.82f;
                    bool rim = u > 0.12f && u < 0.88f && v > 0.2f && v < 0.84f;
                    // Glass: vertical sky gradient with a diagonal sheen; a mullion splits the pane.
                    var glass = Color.Lerp(new Color(0.32f, 0.42f, 0.52f), new Color(0.6f, 0.72f, 0.82f), v);
                    if (Mathf.Repeat(u * 2f + v, 1f) < 0.12f) glass = Color.Lerp(glass, Color.white, 0.25f);
                    bool mullion = Mathf.Abs(u - 0.5f) < 0.012f;
                    tex.SetPixel(x, y, win ? (mullion ? frame : glass) : rim ? frame : wall);
                }
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            foreach (var (name, tint) in new[] { ("M_FacadeOffice", new Color(0.9f, 0.92f, 0.95f)), ("M_FacadeResidential", new Color(0.98f, 0.88f, 0.76f)) })
            {
                var m = Load(name);
                if (m == null) continue;
                m.SetTexture("_BaseMap", t);
                m.SetTextureScale("_BaseMap", new Vector2(1f / 3f, 1f / 3.5f));
                m.SetColor("_BaseColor", tint);
                EditorUtility.SetDirty(m);
            }
        }

        /// <summary>Push placed people apart so no two stand closer than MinGap (XZ). Few iterations are enough.</summary>
        static void SpreadPeople()
        {
            const float MinGap = 0.65f;
            const int Iterations = 12;
            var people = GameObject.Find("People");
            if (people == null) return;
            var t = new Transform[people.transform.childCount];
            for (int i = 0; i < t.Length; i++) t[i] = people.transform.GetChild(i);
            // ponytail: O(n^2) per pass, fine for ~100 people; use a grid if the crowd grows to thousands.
            for (int it = 0; it < Iterations; it++)
                for (int i = 0; i < t.Length; i++)
                    for (int j = i + 1; j < t.Length; j++)
                    {
                        var d = t[j].position - t[i].position;
                        d.y = 0;
                        float m = d.magnitude;
                        if (m >= MinGap) continue;
                        var push = (m < 1e-3f ? Vector3.right : d / m) * ((MinGap - m) * 0.5f);
                        t[i].position -= push;
                        t[j].position += push;
                    }
        }

        /// <summary>Fixed review viewpoints (EditorOnly, disabled) that QA captures render from.</summary>
        [MenuItem("Restobus/Create QA Cameras")]
        public static void QACameras()
        {
            var old = GameObject.Find("QA_Cameras");
            if (old != null) Object.DestroyImmediate(old);
            var qa = new GameObject("QA_Cameras") { tag = "EditorOnly" };
            void Add(string n, Vector3 p, Vector3 target, float fov)
            {
                var g = new GameObject(n);
                g.transform.SetParent(qa.transform);
                g.transform.position = p;
                g.transform.LookAt(target);
                var c = g.AddComponent<Camera>();
                c.fieldOfView = fov;
                c.enabled = false;
                var d = g.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                d.renderPostProcessing = true;
                d.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            }
            Add("QA_Top", new Vector3(0, 90, 15), new Vector3(0, 0, -22), 60);
            Add("QA_Island", new Vector3(-4, 1.7f, -11), new Vector3(-12, 1.5f, -22), 65);
            Add("QA_Inside", new Vector3(10, 1.7f, -34), new Vector3(-15, 2f, -44), 70);
            Add("QA_Hall", new Vector3(-8, 2f, -49.5f), new Vector3(20, 2.5f, -34), 70);
            Add("QA_Coach", new Vector3(21, 2.2f, -7), new Vector3(29, 1.5f, -20), 60);
            Add("QA_Facade", new Vector3(5, 2.5f, -6), new Vector3(0, 5, -32), 65);
            Add("QA_Far", new Vector3(-70, 25, 40), new Vector3(0, 0, -25), 50);
        }

        /// <summary>Bay markers at every parked bus plus the empty sixth bay, and a BusTraffic driver.</summary>
        [MenuItem("Restobus/Setup Bus Traffic")]
        public static void SetupTraffic()
        {
            var old = GameObject.Find("Traffic");
            if (old != null) Object.DestroyImmediate(old);
            var vehicles = GameObject.Find("Vehicles");
            if (vehicles == null) return;

            var traffic = new GameObject("Traffic");
            var so = new SerializedObject(traffic.AddComponent<Restobus.Terminal.BusTraffic>());
            var busList = so.FindProperty("buses");
            var bayList = so.FindProperty("bays");
            Transform anyBus = null;
            foreach (Transform t in vehicles.transform)
            {
                if (!t.name.StartsWith("Bus_")) continue;
                anyBus = t;
                busList.InsertArrayElementAtIndex(busList.arraySize);
                busList.GetArrayElementAtIndex(busList.arraySize - 1).objectReferenceValue = t;
                AddBay(traffic.transform, bayList, t.position, t.rotation);
            }
            // Sixth bay (Blender k5) is empty in the layout: same lean, one pitch further along -X.
            const float BayPitch = 11.79f;
            if (anyBus != null)
            {
                float minX = float.MaxValue;
                foreach (Transform t in vehicles.transform) if (t.name.StartsWith("Bus_")) minX = Mathf.Min(minX, t.position.x);
                AddBay(traffic.transform, bayList, new Vector3(minX - BayPitch, anyBus.position.y, anyBus.position.z), anyBus.rotation);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Bakes a walkable NavMesh (yard asphalt and grass excluded, door leaves ignored, moving or
        /// standing actors ignored), drops points of interest and adds the wandering crowd.
        /// </summary>
        [MenuItem("Restobus/Setup Pedestrians")]
        public static void SetupPedestrians()
        {
            var old = GameObject.Find("Navigation");
            if (old != null) Object.DestroyImmediate(old);

            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
            {
                string n = r.name;
                if (n.StartsWith("Asphalt_") || n.StartsWith("Grass_") || n.StartsWith("Mark_"))
                    Modifier(r.gameObject).ignoreFromBuild = true; // a not-walkable area here would also win over coplanar floors
                else if (n.StartsWith("Bldg_DoorLeaf"))
                    Modifier(r.gameObject).ignoreFromBuild = true;
            }
            foreach (var groupName in new[] { "Vehicles", "People", "Traffic", "QA_Cameras" })
            {
                var g = GameObject.Find(groupName);
                if (g != null) Modifier(g).ignoreFromBuild = true;
            }
            var dressing = GameObject.Find("Interior_Dressing");
            if (dressing != null)
                foreach (Transform t in dressing.transform)
                    if (t.name is "Queue" or "CafeGuest" or "Traveller") Modifier(t.gameObject).ignoreFromBuild = true;

            var nav = new GameObject("Navigation");
            var surface = nav.AddComponent<Unity.AI.Navigation.NavMeshSurface>();
            surface.collectObjects = Unity.AI.Navigation.CollectObjects.All;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.RenderMeshes;
            surface.BuildNavMesh();
            const string dataPath = "Assets/_Project/Scenes/Terminal_NavMesh.asset";
            AssetDatabase.DeleteAsset(dataPath);
            AssetDatabase.CreateAsset(surface.navMeshData, dataPath);

            var pois = new GameObject("POI").transform;
            pois.SetParent(nav.transform);
            void Poi(float x, float z) { var p = new GameObject("P").transform; p.SetParent(pois); p.position = new Vector3(x, 0f, z); }
            for (float x = 12f; x <= 44.1f; x += 8f) Poi(x, -44.5f);           // ticket desks
            foreach (var x in new[] { -18f, -23f, -28f }) Poi(x, -45.5f);       // cafe counter
            foreach (var x in new[] { 6f, 28f, 42f }) Poi(x, -36.6f);           // waiting seats
            Poi(0f, -34.5f); Poi(-44f, -44f);                                   // info desk, WC
            foreach (var x in new[] { -35f, -21f, -7f, 7f, 21f, 35f }) { Poi(x, -31.6f); Poi(x, -28.4f); } // doors in/out
            for (float x = -45f; x <= 45.1f; x += 15f) Poi(x, -25f);           // canopy walkway
            var outward = new Vector3(0.53f, 0f, 0.85f);                         // island axis, same lean as the bays
            for (float x = -35.37f; x <= 35.4f; x += 11.79f)
                foreach (var d in new[] { 4f, 9f }) { var p = new Vector3(x, 0f, -20f) + outward * d; Poi(p.x, p.z); }

            var crowd = nav.AddComponent<Restobus.Terminal.PedestrianCrowd>();
            var so = new SerializedObject(crowd);
            var chars = so.FindProperty("characters");
            foreach (var kind in new[] { "CH_Business", "CH_Man", "CH_Woman", "CH_Tourist" })
            {
                // Prefer the rigged, animated version (ArtSource/Rigged/rig_<kind>.blend export) when it exists.
                var rigged = SetupRiggedCharacter(kind);
                chars.InsertArrayElementAtIndex(chars.arraySize);
                var e = chars.GetArrayElementAtIndex(chars.arraySize - 1);
                e.FindPropertyRelative("prefab").objectReferenceValue = rigged.prefab != null ? rigged.prefab : AssetDatabase.LoadAssetAtPath<GameObject>(CharDir + kind + ".fbx");
                e.FindPropertyRelative("controller").objectReferenceValue = rigged.controller;
            }
            var poiList = so.FindProperty("pointsOfInterest");
            foreach (Transform p in pois)
            {
                poiList.InsertArrayElementAtIndex(poiList.arraySize);
                poiList.GetArrayElementAtIndex(poiList.arraySize - 1).objectReferenceValue = p;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Configures Characters/Rigged/&lt;kind&gt;_Rigged.fbx (Generic rig, looping Idle/Walk, toon material remap)
        /// and builds a Speed blend-tree controller for it. Returns nulls when the rigged file is missing.
        /// </summary>
        static (GameObject prefab, RuntimeAnimatorController controller) SetupRiggedCharacter(string kind)
        {
            string path = CharDir + "Rigged/" + kind + "_Rigged.fbx";
            if (!(AssetImporter.GetAtPath(path) is ModelImporter imp)) return (null, null);

            imp.animationType = ModelImporterAnimationType.Generic;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
            var clips = imp.defaultClipAnimations;
            foreach (var c in clips) c.loopTime = true;
            imp.clipAnimations = clips;
            imp.SaveAndReimport();
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path))
                if (m is Material mat && Load(mat.name) is Material toon)
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name), toon);
            imp.SaveAndReimport();

            AnimationClip idle = null, walk = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(path))
                if (a is AnimationClip ac && !ac.name.StartsWith("__"))
                {
                    if (ac.name.Contains("Idle")) idle = ac;
                    if (ac.name.Contains("Walk")) walk = ac;
                }
            if (idle == null || walk == null) return (AssetDatabase.LoadAssetAtPath<GameObject>(path), null);

            string ctrlPath = CharDir + "Rigged/" + kind + "_Pedestrian.controller";
            AssetDatabase.DeleteAsset(ctrlPath);
            var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var state = ctrl.CreateBlendTreeInController("Locomotion", out var tree);
            tree.blendParameter = "Speed";
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 0.5f);
            ctrl.layers[0].stateMachine.defaultState = state;
            return (AssetDatabase.LoadAssetAtPath<GameObject>(path), ctrl);
        }

        static Unity.AI.Navigation.NavMeshModifier Modifier(GameObject g)
        {
            var m = g.GetComponent<Unity.AI.Navigation.NavMeshModifier>();
            if (m == null) m = g.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
            m.overrideArea = true;
            return m;
        }

        static void AddBay(Transform parent, SerializedProperty list, Vector3 pos, Quaternion rot)
        {
            var bay = new GameObject("Bay_" + list.arraySize).transform;
            bay.SetParent(parent);
            bay.SetPositionAndRotation(pos, rot);
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = bay;
        }

        static void Planters()
        {
            var shrub = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Terminal/Props/P_PlanterShrub.fbx");
            if (shrub == null) return;
            foreach (var x in new[] { -45f, -27f, -9f, 9f, 27f, 45f })
                Place(shrub, new Vector3(x, 0, -39.6f), 0f, "Planter");
        }

        static void Crowd()
        {
            string[] kinds = { "CH_Business", "CH_Man", "CH_Woman", "CH_Tourist" };
            var prefabs = new GameObject[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(CharDir + kinds[i] + ".fbx");

            var rng = new System.Random(7);
            int k = 0;
            GameObject Next() => prefabs[k++ % prefabs.Length];
            float Jitter(float a) => (float)(rng.NextDouble() * 2 - 1) * a;

            // Ticket queues: models face +z, so 180 deg turns them toward the desks.
            foreach (var deskX in new[] { 44f, 36f, 28f, 20f, 12f })
                for (int q = 0; q < 2 + rng.Next(2); q++)
                    Place(Next(), new Vector3(deskX + Jitter(0.2f), 0, -45.6f + q * 0.9f), 180f + Jitter(15f), "Queue");

            // Cafe counter customers.
            foreach (var x in new[] { -18f, -22f, -26f })
                Place(Next(), new Vector3(x + Jitter(0.4f), 0, -45.9f), 180f + Jitter(20f), "CafeGuest");

            // Loiterers in the open hall, kept clear of seats, desks and columns.
            Vector3[] spots = { new(0, 0, -33f), new(2.5f, 0, -33.6f), new(-10f, 0, -34f), new(14f, 0, -33f), new(35f, 0, -33.5f),
                                new(-38f, 0, -35f), new(-40f, 0, -40f), new(16f, 0, -40.5f), new(-3f, 0, -44f), new(3f, 0, -48f) };
            foreach (var s in spots)
                Place(Next(), s + new Vector3(Jitter(0.3f), 0, Jitter(0.3f)), (float)rng.NextDouble() * 360f, "Traveller");
        }

        static void Place(GameObject prefab, Vector3 pos, float yaw, string name)
        {
            if (prefab == null) return;
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            g.name = name;
            g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
        }

        static void Box(string name, Vector3 c, Vector3 size, Material m, bool collide)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(root);
            g.transform.position = c;
            g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
            if (!collide) Object.DestroyImmediate(g.GetComponent<Collider>());
        }

        static Material Load(string n) => AssetDatabase.LoadAssetAtPath<Material>(ToonDir + n + ".mat");

        static Material ToonMat(string n, Color c)
        {
            var m = Load(n);
            if (m == null)
            {
                m = new Material(Shader.Find("Restobus/Toon"));
                AssetDatabase.CreateAsset(m, ToonDir + n + ".mat");
            }
            m.SetColor("_BaseColor", c);
            m.SetColor("_ShadeColor", new Color(0.70f, 0.73f, 0.88f));
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material EmissiveMat(string n, Color c, float intensity)
        {
            var m = ToonMat(n, c);
            m.SetColor("_EmissionColor", c * intensity);
            m.EnableKeyword("_EMISSION");
            return m;
        }
    }
}
