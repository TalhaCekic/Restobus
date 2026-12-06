using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Restobus.EditorTools
{
    /// <summary>
    /// Paints tileable, low-contrast stylized surface textures (grass, concrete, terrazzo, ceiling tiles,
    /// plaster, standing-seam roof, brushed steel, plastic, soil) and puts them on the flat-colour
    /// environment materials with world-space triplanar mapping, so mesh UVs do not matter.
    /// </summary>
    public static class TerminalTexturePainter
    {
        const string TexDir = "Assets/_Project/Art/Terminal/Textures/Painted/";
        const string ToonDir = "Assets/_Project/Art/Materials/Toon/";
        const int Size = 512;

        [MenuItem("Restobus/Paint Surface Textures")]
        public static void Paint()
        {
            Directory.CreateDirectory(TexDir);

            var grass = Save("T_Grass", (u, v) =>
            {
                float patches = Fbm(u, v, 4, 5);
                float blades = Hash(Mathf.FloorToInt(u * 256), Mathf.FloorToInt(v * 256));
                var c = Color.Lerp(new Color(0.34f, 0.52f, 0.2f), new Color(0.5f, 0.66f, 0.27f), patches);
                return Color.Lerp(c, c * 1.18f, blades > 0.82f ? 1f : 0f);
            });
            var concrete = Save("T_Concrete", (u, v) =>
            {
                float m = Fbm(u, v, 6, 5) * 0.7f + Fbm(u, v, 32, 2) * 0.3f;
                float pore = Hash(Mathf.FloorToInt(u * 384), Mathf.FloorToInt(v * 384)) > 0.985f ? 0.85f : 1f;
                return Gray(0.78f + (m - 0.5f) * 0.16f) * pore;
            });
            var terrazzo = Save("T_Terrazzo", (u, v) =>
            {
                // 2 x 2 floor tiles per texture with thin grout joints, coloured stone chips.
                float joint = Mathf.Min(Frac(u * 2f), Frac(v * 2f));
                if (joint < 0.006f) return new Color(0.62f, 0.6f, 0.57f);
                var c = Gray(0.86f + (Fbm(u, v, 5, 4) - 0.5f) * 0.06f) * new Color(1f, 0.98f, 0.95f);
                int cu = Mathf.FloorToInt(u * 170), cv = Mathf.FloorToInt(v * 170);
                float chip = Hash(cu, cv);
                if (chip > 0.93f) c = Color.Lerp(c, new Color(0.55f, 0.5f, 0.46f), 0.7f);
                else if (chip > 0.9f) c = Color.Lerp(c, new Color(0.6f, 0.68f, 0.74f), 0.6f);
                return c;
            });
            var ceiling = Save("T_CeilingTile", (u, v) =>
            {
                // 2 x 2 acoustic tiles (0.6 m when tiled at 1.2 m) with recessed grid.
                float edge = Mathf.Min(Mathf.Min(Frac(u * 2f), 1f - Frac(u * 2f)), Mathf.Min(Frac(v * 2f), 1f - Frac(v * 2f)));
                if (edge < 0.01f) return new Color(0.78f, 0.77f, 0.75f);
                float dot = Hash(Mathf.FloorToInt(u * 200), Mathf.FloorToInt(v * 200)) > 0.9f ? 0.93f : 1f;
                return Gray(0.97f) * dot;
            });
            var plaster = Save("T_Plaster", (u, v) =>
            {
                float panel = Frac(v * 2f) < 0.006f ? 0.88f : 1f;
                return Gray(0.95f + (Fbm(u, v, 4, 4) - 0.5f) * 0.08f) * panel;
            });
            var roof = Save("T_MetalRoof", (u, v) =>
            {
                float seam = Frac(u * 4f);
                float s = seam < 0.04f ? 1.12f : seam < 0.08f ? 0.82f : 1f;
                return Gray(0.8f + (Fbm(u, v, 3, 3) - 0.5f) * 0.1f) * s;
            });
            var brushed = Save("T_Brushed", (u, v) => Gray(0.85f + (Fbm(0f, v, 64, 3) - 0.5f) * 0.18f + (Fbm(u, v, 4, 2) - 0.5f) * 0.06f));
            var plastic = Save("T_Plastic", (u, v) => Gray(0.96f + (Fbm(u, v, 8, 3) - 0.5f) * 0.06f));
            var soil = Save("T_Soil", (u, v) =>
            {
                float m = Fbm(u, v, 8, 5);
                return Color.Lerp(new Color(0.32f, 0.24f, 0.17f), new Color(0.46f, 0.36f, 0.25f), m);
            });
            var wood = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Terminal/Textures/roof_planks_Diffuse.jpg");

            Apply("M_Grass", grass, 6f, new Color(1f, 1f, 1f));
            Apply("M_Soil", soil, 2f, Color.white);
            Apply("M_CurbConcrete", concrete, 2f, Color.white);
            Apply("M_Curb", concrete, 2f, Color.white);
            Apply("M_ConcreteBeige", concrete, 2.5f, new Color(1f, 0.95f, 0.86f));
            Apply("M_TerrazzoFloor", terrazzo, 2f, new Color(0.74f, 0.72f, 0.68f));
            Apply("Int_Ceiling", ceiling, 1.2f, Color.white);
            Apply("M_WallInterior", plaster, 2.4f, new Color(0.9f, 0.86f, 0.79f));
            Apply("M_RoofGrey", roof, 2f, new Color(0.55f, 0.57f, 0.6f));
            Apply("M_SteelDark", brushed, 1f, new Color(0.3f, 0.32f, 0.35f));
            Apply("M_SteelBrushed", brushed, 1f, new Color(0.75f, 0.77f, 0.8f));
            Apply("M_SeatBlue", plastic, 1f, new Color(0.2f, 0.38f, 0.78f));
            Apply("M_Charcoal", brushed, 1f, new Color(0.22f, 0.23f, 0.25f));
            if (wood != null) Apply("M_WoodCounter", wood, 1.5f, new Color(0.95f, 0.82f, 0.66f));
            AssetDatabase.SaveAssets();
        }

        static void Apply(string matName, Texture2D tex, float tileMetres, Color tint)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(ToonDir + matName + ".mat");
            if (m == null || tex == null) return;
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_WorldUV", 1f);
            m.EnableKeyword("_WORLDUV");
            m.SetFloat("_WorldScale", tileMetres);
            EditorUtility.SetDirty(m);
        }

        static Texture2D Save(string name, Func<float, float, Color> paint)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGB24, true);
            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    px[y * Size + x] = paint(x / (float)Size, y / (float)Size);
            tex.SetPixels(px);
            string path = TexDir + name + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color Gray(float g) => new(g, g, g, 1f);
        static float Frac(float x) => x - Mathf.Floor(x);

        static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / (float)uint.MaxValue;
            }
        }

        /// <summary>Value noise that wraps with the given integer period, so the texture tiles seamlessly.</summary>
        static float Noise(float u, float v, int period)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            int Wrap(int a) => ((a % period) + period) % period;
            float a00 = Hash(Wrap(x0), Wrap(y0)), a10 = Hash(Wrap(x0 + 1), Wrap(y0));
            float a01 = Hash(Wrap(x0), Wrap(y0 + 1)), a11 = Hash(Wrap(x0 + 1), Wrap(y0 + 1));
            return Mathf.Lerp(Mathf.Lerp(a00, a10, fx), Mathf.Lerp(a01, a11, fx), fy);
        }

        static float Fbm(float u, float v, int basePeriod, int octaves)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            int p = Mathf.Max(1, basePeriod);
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise(u, v, p) * amp;
                norm += amp;
                amp *= 0.5f;
                p *= 2;
            }
            return sum / norm;
        }
    }
}
