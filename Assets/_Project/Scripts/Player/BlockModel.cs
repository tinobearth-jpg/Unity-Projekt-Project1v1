using System.Collections.Generic;
using UnityEngine;

namespace Project1v1.Player
{
    /// <summary>Oberfläche eines Teils: bestimmt Glanz, Metall-Look und feine Struktur.</summary>
    public enum Surface
    {
        /// <summary>Stumpf (Standard).</summary>
        Matte,
        /// <summary>Stoff mit feinem Gewebe (Uniform, Weste).</summary>
        Cloth,
        /// <summary>Gummi / Polymer, fast ohne Glanz (Griffe, Stiefel, Handschuhe).</summary>
        Rubber,
        /// <summary>Kunststoff mit leichtem Glanz (Gehäuse, Helm).</summary>
        Plastic,
        /// <summary>Brüniertes Metall (Lauf, Verschluss).</summary>
        Metal,
        /// <summary>Blankes, poliertes Metall (Klingen, Schlitten).</summary>
        Polished,
        /// <summary>Lackiertes Holz mit Maserung.</summary>
        Wood,
        /// <summary>Haut, weich und leicht glänzend.</summary>
        Skin,
        /// <summary>Glas / Linse, sehr glatt.</summary>
        Glass,
        /// <summary>Leuchtet selbst (Railgun-Spulen).</summary>
        Glow,
    }

    /// <summary>
    /// Helfer, um Modelle aus einfachen Grundkörpern zu bauen (keine Assets nötig).
    /// Jede Oberfläche bekommt ein eigenes PBR-Material (Metallic/Smoothness) und eine feine,
    /// im Code erzeugte Struktur (Gewebe, Maserung, gebürstetes Metall ...).
    /// Alle Teile sind nur Optik: ihre Collider werden entfernt.
    /// </summary>
    public static class BlockModel
    {
        private static readonly Dictionary<(Color, Surface), Material> s_Materials = new Dictionary<(Color, Surface), Material>();
        private static readonly Dictionary<Surface, Texture2D> s_Detail = new Dictionary<Surface, Texture2D>();
        private static Material s_BaseMaterial;

        /// <summary>Stumpfes Material in einer Farbe.</summary>
        public static Material GetMaterial(Color color) => GetMaterial(color, Surface.Matte);

        /// <summary>Material in Farbe und Oberfläche (wird pro Kombination nur einmal erzeugt).</summary>
        public static Material GetMaterial(Color color, Surface surface)
        {
            var key = (color, surface);
            if (s_Materials.TryGetValue(key, out var mat) && mat != null) return mat;
            if (s_BaseMaterial == null)
            {
                // Das Standardmaterial der Grundkörper nehmen (passt automatisch zu URP).
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                s_BaseMaterial = probe.GetComponent<Renderer>().sharedMaterial;
                Object.DestroyImmediate(probe);
            }
            mat = new Material(s_BaseMaterial) { color = color, name = $"Block_{surface}_{ColorUtility.ToHtmlStringRGB(color)}" };

            float metallic, smoothness;
            switch (surface)
            {
                case Surface.Cloth: metallic = 0f; smoothness = 0.08f; break;
                case Surface.Rubber: metallic = 0f; smoothness = 0.22f; break;
                case Surface.Plastic: metallic = 0f; smoothness = 0.42f; break;
                case Surface.Metal: metallic = 0.85f; smoothness = 0.55f; break;
                case Surface.Polished: metallic = 1f; smoothness = 0.82f; break;
                case Surface.Wood: metallic = 0f; smoothness = 0.45f; break;
                case Surface.Skin: metallic = 0f; smoothness = 0.35f; break;
                case Surface.Glass: metallic = 0.2f; smoothness = 0.95f; break;
                case Surface.Glow: metallic = 0f; smoothness = 0.6f; break;
                default: metallic = 0f; smoothness = 0.25f; break;
            }
            SetFloat(mat, "_Metallic", metallic);
            SetFloat(mat, "_Smoothness", smoothness); // URP
            SetFloat(mat, "_Glossiness", smoothness); // Built-in

            var detail = DetailTexture(surface);
            if (detail != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", detail);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", detail);
            }

            if (surface == Surface.Glow && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                mat.SetColor("_EmissionColor", color * 2.5f);
            }

            s_Materials[key] = mat;
            return mat;
        }

        private static void SetFloat(Material mat, string name, float value)
        {
            if (mat.HasProperty(name)) mat.SetFloat(name, value);
        }

        /// <summary>
        /// Feine Graustufen-Struktur (64x64, kachelbar), die mit der Farbe multipliziert wird.
        /// Macht die Flächen weniger "plastikartig".
        /// </summary>
        private static Texture2D DetailTexture(Surface surface)
        {
            if (surface == Surface.Glass || surface == Surface.Glow) return null;
            if (s_Detail.TryGetValue(surface, out var tex) && tex != null) return tex;

            const int size = 64;
            tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "Detail_" + surface,
            };
            var rng = new System.Random(1000 + (int)surface);
            var grid = new float[8, 8];
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                grid[x, y] = (float)rng.NextDouble();

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float coarse = ValueNoise(grid, x / 8f, y / 8f);
                float fine = (float)rng.NextDouble();
                float v;
                switch (surface)
                {
                    case Surface.Cloth:
                        // Gewebe: abwechselnde Fäden
                        float weave = ((x + (y / 2) % 2) % 2 == 0) ? 1f : 0.86f;
                        v = 0.84f + 0.1f * weave + 0.05f * coarse + 0.03f * fine - 0.07f;
                        break;
                    case Surface.Wood:
                        // Maserung entlang der Höhe des Bildes
                        float ring = Mathf.Sin((x + coarse * 14f) * 0.55f) * 0.5f + 0.5f;
                        v = 0.78f + 0.16f * ring + 0.04f * fine;
                        break;
                    case Surface.Metal:
                    case Surface.Polished:
                        // Gebürstet: feine Streifen
                        float brush = ValueNoise(grid, x / 8f, y / 64f);
                        v = 0.9f + 0.07f * brush + 0.03f * fine;
                        break;
                    case Surface.Rubber:
                        // Körnung / Griffstruktur
                        v = 0.86f + 0.06f * coarse + (fine > 0.75f ? 0.07f : 0f);
                        break;
                    case Surface.Skin:
                        v = 0.94f + 0.05f * coarse + 0.01f * fine;
                        break;
                    default:
                        v = 0.88f + 0.08f * coarse + 0.04f * fine;
                        break;
                }
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                pixels[y * size + x] = new Color32(b, b, b, 255);
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            s_Detail[surface] = tex;
            return tex;
        }

        /// <summary>Weiches, kachelbares Rauschen aus einem 8x8-Gitter.</summary>
        private static float ValueNoise(float[,] grid, float x, float y)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = grid[((x0 % 8) + 8) % 8, ((y0 % 8) + 8) % 8];
            float b = grid[((x0 + 1) % 8 + 8) % 8, ((y0 % 8) + 8) % 8];
            float c = grid[((x0 % 8) + 8) % 8, ((y0 + 1) % 8 + 8) % 8];
            float d = grid[((x0 + 1) % 8 + 8) % 8, ((y0 + 1) % 8 + 8) % 8];
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Ein Block mit Mittelpunkt, Größe, Farbe und optionaler Drehung (lokal zu parent).</summary>
        public static Transform Box(Transform parent, string name, Vector3 center, Vector3 size, Color color,
                                    Vector3? euler = null)
            => Shape(PrimitiveType.Cube, parent, name, center, size, color, Surface.Matte, euler);

        /// <summary>Ein Block mit eigener Oberfläche.</summary>
        public static Transform Box(Transform parent, string name, Vector3 center, Vector3 size, Color color,
                                    Surface surface, Vector3? euler = null)
            => Shape(PrimitiveType.Cube, parent, name, center, size, color, surface, euler);

        /// <summary>
        /// Ein Zylinder entlang der lokalen Z-Achse (z. B. Lauf, Zielfernrohr).
        /// diameter = Dicke, length = Länge.
        /// </summary>
        public static Transform Cylinder(Transform parent, string name, Vector3 center, float diameter, float length,
                                         Color color, Surface surface, Vector3? euler = null)
            => Cylinder(parent, name, center, new Vector2(diameter, diameter), length, color, surface, euler);

        /// <summary>Zylinder mit ovalem Querschnitt (size.x = Breite, size.y = Höhe).</summary>
        public static Transform Cylinder(Transform parent, string name, Vector3 center, Vector2 size, float length,
                                         Color color, Surface surface, Vector3? euler = null)
        {
            // Unitys Zylinder steht auf der Y-Achse und ist 2 Einheiten hoch: drehen und halbe Länge skalieren.
            var holder = new GameObject(name).transform;
            holder.SetParent(parent, false);
            holder.localPosition = center;
            holder.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            Shape(PrimitiveType.Cylinder, holder, name + "_Form", Vector3.zero,
                            new Vector3(size.x, length * 0.5f, size.y), color, surface, new Vector3(90f, 0f, 0f));
            return holder;
        }

        /// <summary>Eine Kugel bzw. ein Ellipsoid (z. B. Helm, Schultern).</summary>
        public static Transform Sphere(Transform parent, string name, Vector3 center, Vector3 size, Color color,
                                       Surface surface, Vector3? euler = null)
            => Shape(PrimitiveType.Sphere, parent, name, center, size, color, surface, euler);

        private static Transform Shape(PrimitiveType type, Transform parent, string name, Vector3 center, Vector3 size,
                                       Color color, Surface surface, Vector3? euler)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            RemoveCollider(go);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = center;
            t.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            t.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = GetMaterial(color, surface);
            return t;
        }

        /// <summary>Ein länglicher Block von Punkt a nach Punkt b (z. B. Arme).</summary>
        public static Transform Limb(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Color color)
        {
            Vector3 dir = b - a;
            var t = Box(parent, name, (a + b) * 0.5f, new Vector3(thickness, thickness, dir.magnitude), color);
            t.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            return t;
        }

        /// <summary>Ein runder Körperteil (Kapsel) von a nach b, z. B. Ober- und Unterarme.</summary>
        public static Transform RoundLimb(Transform parent, string name, Vector3 a, Vector3 b, float thickness,
                                          Color color, Surface surface)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude + thickness * 0.6f;
            var t = Shape(PrimitiveType.Capsule, parent, name, (a + b) * 0.5f,
                          new Vector3(thickness, len * 0.5f, thickness), color, surface, null);
            // Kapsel steht auf Y: Y-Achse in Richtung a -> b drehen.
            t.localRotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
            return t;
        }

        public static void RemoveCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            col.enabled = false;
            if (Application.isPlaying) Object.Destroy(col);
            else Object.DestroyImmediate(col);
        }

        /// <summary>Färbt alle Teile, deren Name mit "Team_" beginnt (z. B. die Weste), als Stoff.</summary>
        public static void ApplyTeamColor(Transform root, Color color)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r.name.StartsWith("Team_"))
                    r.sharedMaterial = GetMaterial(color, Surface.Cloth);
        }
    }
}
