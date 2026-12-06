using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Restobus.EditorTools
{
    /// <summary>
    /// Rebuilds the terminal scene from the Blender export:
    /// ENV_*.fbx at the origin, prefab masters placed from placement.json,
    /// all imported materials converted to the Restobus/Toon shader.
    /// </summary>
    public static class TerminalSceneBuilder
    {
        const string ArtRoot = "Assets/_Project/Art/Terminal";
        const string MatRoot = "Assets/_Project/Art/Materials/Toon";
        const string ScenePath = "Assets/_Project/Scenes/Terminal.unity";

        [System.Serializable] class Item { public string name; public string prefab; public float[] m; }
        [System.Serializable] class Placement { public Item[] items; }
        [System.Serializable] class MatInfo
        {
            public string name; public float[] color; public float emit; public float[] emitColor; public float alpha;
            public float[] scale; public float[] tint; public float value; public float sat; public bool hasMapping;
            public string baseTex; public string normalTex; public bool alphaClip;
        }

        static Texture2D LoadTex(string file, bool normal)
        {
            var path = ArtRoot + "/Textures/" + file;
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return null;
            var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (imp.textureType != want || imp.maxTextureSize > 2048)
            {
                imp.textureType = want;
                imp.maxTextureSize = 2048;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        [System.Serializable] class MatList { public MatInfo[] mats; }
        static Dictionary<string, MatInfo> matInfo;

        static Color Lin(float[] c) => new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f).gamma;

        // Blender (x, y, z) -> Unity (-x, z, -y), matching the FBX export (-Z forward, Y up, baked space transform).
        static readonly Matrix4x4 C = new Matrix4x4(
            new Vector4(-1, 0, 0, 0),
            new Vector4(0, 0, -1, 0),
            new Vector4(0, 1, 0, 0),
            new Vector4(0, 0, 0, 1));

        [MenuItem("Restobus/Build Terminal Scene")]
        public static void Build()
        {
            ConfigureModelImporters();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var env = new GameObject("Environment").transform;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ArtRoot + "/Env" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), env);
                go.isStatic = true;
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            }

            var json = File.ReadAllText(ArtRoot + "/placement.json");
            var data = JsonUtility.FromJson<Placement>(WrapMatrices(json));
            var roots = new Dictionary<string, Transform>();
            var missing = new HashSet<string>();
            foreach (var it in data.items)
            {
                var prefab = FindModel(it.prefab);
                if (prefab == null) { missing.Add(it.prefab); continue; }
                var group = GroupFor(it.prefab);
                if (!roots.TryGetValue(group, out var parent))
                {
                    parent = new GameObject(group).transform;
                    roots[group] = parent;
                }
                // Wrapper carries the Blender instance transform; the model keeps its own import transform.
                var go = new GameObject(it.name);
                go.transform.SetParent(parent, false);
                Apply(go.transform, ToUnity(it.m));
                PrefabUtility.InstantiatePrefab(prefab, go.transform);
                bool moving = group == "Vehicles" || group == "People";
                if (!moving) foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            }
            foreach (var m in missing) Debug.LogWarning($"[Restobus] No model for prefab '{m}'");

            ConvertMaterials(scene.GetRootGameObjects());
            SetupLighting();
            SetupCamera();
            PolishLook();
            TerminalInteriorDresser.Dress();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[Restobus] Terminal scene built: {data.items.Length} placements, {missing.Count} missing prefabs.");
        }

        // JsonUtility can't read float[][]; flatten "m":[[a,b,c,d],...] into "m":[a,b,...].
        static string WrapMatrices(string json)
        {
            var sb = new System.Text.StringBuilder(json.Length);
            int depth = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '[') { depth++; if (depth == 3) continue; }
                else if (c == ']') { if (depth == 3) { depth--; continue; } depth--; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        static Matrix4x4 ToUnity(float[] m)
        {
            var b = new Matrix4x4();
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) b[r, c] = m[r * 4 + c];
            return C * b * C.inverse;
        }

        static void Apply(Transform t, Matrix4x4 m)
        {
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
            float sx = x.magnitude, sy = y.magnitude, sz = z.magnitude;
            if (Vector3.Dot(Vector3.Cross(x, y), z) < 0) { sx = -sx; x = -x; }
            t.SetPositionAndRotation(m.GetColumn(3), Quaternion.LookRotation(z / sz, y / sy));
            t.localScale = new Vector3(sx, sy, sz);
        }

        static string GroupFor(string prefab) =>
            prefab.StartsWith("BUS") || prefab.StartsWith("V_") ? "Vehicles" :
            prefab.StartsWith("CH_") || prefab == "P_Luggage" ? "People" : "Props";

        static GameObject FindModel(string name)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Model", new[] { ArtRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == name) return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            return null;
        }

        static void ConfigureModelImporters()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ArtRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = (ModelImporter)AssetImporter.GetAtPath(path);
                bool dirty = false;
                if (imp.globalScale != 1f || !imp.useFileScale) { imp.globalScale = 1f; imp.useFileScale = true; dirty = true; }
                if (imp.animationType != ModelImporterAnimationType.None) { imp.animationType = ModelImporterAnimationType.None; dirty = true; }
                if (imp.importAnimation) { imp.importAnimation = false; dirty = true; }
                if (imp.materialLocation != ModelImporterMaterialLocation.InPrefab) { imp.materialLocation = ModelImporterMaterialLocation.InPrefab; dirty = true; }
                // Meshy assets are decimated scans with split, faceted normals: recompute smooth normals.
                var file = Path.GetFileNameWithoutExtension(path);
                bool scan = file.StartsWith("CH_") || file.StartsWith("BUS_City") || file == "P_PlanterShrub" || file == "P_BenchM" || file == "P_TrashM";
                var normals = scan ? ModelImporterNormals.Calculate : ModelImporterNormals.Import;
                if (imp.importNormals != normals) { imp.importNormals = normals; dirty = true; }
                if (scan && !Mathf.Approximately(imp.normalSmoothingAngle, 75f)) { imp.normalSmoothingAngle = 75f; dirty = true; }
                bool collide = path.Contains("/Env/");
                if (imp.addCollider != collide) { imp.addCollider = collide; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }
        }

        static void ConvertMaterials(GameObject[] roots)
        {
            Directory.CreateDirectory(MatRoot);
            matInfo = new Dictionary<string, MatInfo>();
            var ml = JsonUtility.FromJson<MatList>(File.ReadAllText(ArtRoot + "/materials.json"));
            foreach (var m in ml.mats) matInfo[m.name] = m;
            var toon = Shader.Find("Restobus/Toon");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var cache = new Dictionary<Material, Material>();
            var blueTex = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "/Vehicles/CityBusBlue_BaseColor.png");
            foreach (var root in roots)
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                bool blueBus = r.gameObject.name.Contains("CityBusBlue");
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    var key = src;
                    if (blueBus && blueTex != null)
                    {
                        mats[i] = GetOrCreate(src.name + "_Blue", src, toon, lit, blueTex, cache, key: null);
                        continue;
                    }
                    if (!cache.TryGetValue(key, out var dst))
                    {
                        dst = GetOrCreate(src.name, src, toon, lit, null, cache, key);
                    }
                    mats[i] = dst;
                }
                r.sharedMaterials = mats;
            }
            AssetDatabase.SaveAssets();
        }

        static Material GetOrCreate(string name, Material src, Shader toon, Shader lit, Texture2D overrideTex,
            Dictionary<Material, Material> cache, Material key)
        {
            var safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
            var path = $"{MatRoot}/{safe}.mat";
            var dst = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool glass = name.ToLower().Contains("glass") || name.ToLower().Contains("window");
            if (dst == null)
            {
                dst = new Material(glass ? lit : toon);
                AssetDatabase.CreateAsset(dst, path);
            }
            dst.shader = glass ? lit : toon;
            matInfo.TryGetValue(src.name, out var mi);
            Texture tex = overrideTex;
            if (tex == null && mi != null && !string.IsNullOrEmpty(mi.baseTex)) tex = LoadTex(mi.baseTex, false);
            if (tex == null) tex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.mainTexture;
            var col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : (src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            dst.SetTexture("_BaseMap", tex);
            dst.SetColor("_EmissionColor", Color.black);
            if (mi != null && !string.IsNullOrEmpty(mi.normalTex)) dst.SetTexture("_BumpMap", LoadTex(mi.normalTex, true));
            if (mi != null && mi.alphaClip && !glass)
            {
                dst.SetFloat("_AlphaClip", 1); dst.EnableKeyword("_ALPHATEST_ON"); dst.SetFloat("_Cull", 0);
            }
            if (mi != null)
            {
                var tint = Lin(mi.tint);
                col = (tex != null ? Color.white : Lin(mi.color)) * tint * mi.value;
                col.a = mi.alpha;
                if (mi.hasMapping) dst.SetTextureScale("_BaseMap", new Vector2(mi.scale[0], mi.scale[1]));
                if (mi.emit > 0.01f)
                {
                    dst.SetColor("_EmissionColor", Lin(mi.emitColor) * Mathf.Min(mi.emit, 8f));
                    dst.EnableKeyword("_EMISSION");
                }
            }
            dst.SetColor("_BaseColor", col);
            var lname = name.ToLower();
            if (glass)
            {
                dst.SetFloat("_Surface", 1);
                dst.SetFloat("_Blend", 0);
                dst.SetFloat("_Smoothness", 0.92f);
                dst.SetOverrideTag("RenderType", "Transparent");
                dst.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                dst.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                dst.SetInt("_ZWrite", 0);
                dst.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                dst.renderQueue = (int)RenderQueue.Transparent;
                var c = col; c.a = Mathf.Min(c.a, 0.45f); dst.SetColor("_BaseColor", c);
            }
            EditorUtility.SetDirty(dst);
            if (key != null) cache[key] = dst;
            return dst;
        }

        /// <summary>QA fixes: shadow quality, fog, roof shadows, glass, neutral asphalt, cooler grade.</summary>
        [MenuItem("Restobus/Polish Look")]
        public static void PolishLook()
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = 110f;
                urp.shadowCascadeCount = 4;
                var so = new SerializedObject(urp);
                so.FindProperty("m_MainLightShadowmapResolution").intValue = 4096;
                so.FindProperty("m_SoftShadowsSupported").boolValue = true;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(urp);
            }

            var env = GameObject.Find("Environment");
            if (env != null)
                foreach (var r in env.GetComponentsInChildren<Renderer>(true))
                    r.shadowCastingMode = ShadowCastingMode.TwoSided;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 140f;
            RenderSettings.fogEndDistance = 700f;
            RenderSettings.fogColor = new Color(0.80f, 0.84f, 0.90f);

            var sunGo = GameObject.Find("Sun");
            if (sunGo != null)
            {
                var sun = sunGo.GetComponent<Light>();
                sun.color = new Color(1f, 0.9f, 0.78f);
                sun.intensity = 1.7f;
                sun.shadowNormalBias = 0.6f;
                sunGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.75f, -0.62f, 0.25f));
            }
            RenderSettings.ambientIntensity = 1.25f;

            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MatRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                var n = Path.GetFileNameWithoutExtension(path).ToLower();
                if (m.shader.name == "Restobus/Toon")
                {
                    m.SetColor("_ShadeColor", new Color(0.70f, 0.73f, 0.88f));
                    m.SetFloat("_Saturation", 1.1f);
                    if (n.Contains("asphalt"))
                    {
                        m.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.83f));
                        // Yard is mostly in canopy shadow: lift ambient; rim lit the whole ground at grazing angles.
                        m.SetFloat("_AmbientStrength", 1.6f);
                        m.SetFloat("_RimStrength", 0.12f);
                        m.SetFloat("_SpecStrength", 0f);
                        m.SetFloat("_Saturation", 0.35f); // texture has tan patches; keep the yard grey
                    }
                    if (n.Contains("rubber")) m.SetColor("_BaseColor", new Color(0.13f, 0.13f, 0.13f));
                    if (n.Contains("curtain")) m.SetColor("_BaseColor", new Color(0.7f, 0.7f, 0.7f));
                }
                else if (n.Contains("glass") && !n.Contains("black"))
                {
                    m.SetColor("_BaseColor", new Color(0.55f, 0.66f, 0.74f, n.Contains("facade") ? 0.45f : 0.3f));
                    m.SetFloat("_Smoothness", 0.92f);
                }
                EditorUtility.SetDirty(m);
            }

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Art/Materials/PostFX_Terminal.asset");
            if (profile != null)
            {
                if (profile.TryGet<WhiteBalance>(out var wb)) wb.temperature.Override(3f);
                if (profile.TryGet<ColorAdjustments>(out var ca))
                {
                    ca.colorFilter.Override(new Color(1f, 0.98f, 0.95f));
                    ca.saturation.Override(10f);
                    ca.postExposure.Override(-0.1f);
                }
                EditorUtility.SetDirty(profile);
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        static void SetupLighting()
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.72f, 0.48f);
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;
            // Blender sun travel (-0.855,-0.302,-0.422) -> Unity (0.855,-0.422,0.302)
            sunGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.855f, -0.422f, 0.302f));
            RenderSettings.sun = sun;

            var hdr = AssetDatabase.LoadAssetAtPath<Texture>(ArtRoot + "/Env/Sky_kloofendal_puresky_2k.hdr");
            if (hdr != null)
            {
                var sky = new Material(Shader.Find("Skybox/Panoramic"));
                sky.SetTexture("_MainTex", hdr);
                sky.SetFloat("_Exposure", 1.1f);
                sky.SetColor("_Tint", new Color(0.58f, 0.6f, 0.68f));
                AssetDatabase.DeleteAsset("Assets/_Project/Art/Materials/Sky_Terminal.mat"); AssetDatabase.CreateAsset(sky, "Assets/_Project/Art/Materials/Sky_Terminal.mat");
                RenderSettings.skybox = sky;
            }
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;

            var volGo = new GameObject("PostFX");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.DeleteAsset("Assets/_Project/Art/Materials/PostFX_Terminal.asset"); AssetDatabase.CreateAsset(profile, "Assets/_Project/Art/Materials/PostFX_Terminal.asset");
            var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(-0.2f); ca.saturation.Override(18f); ca.contrast.Override(8f);
            ca.colorFilter.Override(new Color(1f, 0.96f, 0.9f));
            var bl = profile.Add<Bloom>(true); bl.intensity.Override(0.6f); bl.threshold.Override(1.1f); bl.scatter.Override(0.65f);
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(12f);
            var vg = profile.Add<Vignette>(true); vg.intensity.Override(0.18f);
            EditorUtility.SetDirty(profile);
            vol.sharedProfile = profile;
        }

        static void SetupCamera()
        {
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.fieldOfView = 58f;
            cam.farClipPlane = 600f;
            // Blender CAM_Main (-30.46,-2.60,4.0) looking (0.349,0.908,-0.231)
            camGo.transform.SetPositionAndRotation(new Vector3(30.46f, 4f, 2.6f),
                Quaternion.LookRotation(new Vector3(-0.349f, -0.231f, -0.908f)));
        }
    }
}


