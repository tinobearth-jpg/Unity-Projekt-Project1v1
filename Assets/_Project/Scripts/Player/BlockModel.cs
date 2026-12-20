using System.Collections.Generic;
using UnityEngine;

namespace Project1v1.Player
{
    /// <summary>
    /// Kleine Helfer, um Modelle aus einfachen Blöcken zu bauen (Retro-Look, keine Assets nötig).
    /// Alle Blöcke sind nur Optik: ihre Collider werden entfernt.
    /// </summary>
    public static class BlockModel
    {
        private static readonly Dictionary<Color, Material> s_Materials = new Dictionary<Color, Material>();
        private static Material s_BaseMaterial;

        /// <summary>Material in einer Farbe (wird pro Farbe nur einmal erzeugt).</summary>
        public static Material GetMaterial(Color color)
        {
            if (s_Materials.TryGetValue(color, out var mat) && mat != null) return mat;
            if (s_BaseMaterial == null)
            {
                // Das Standardmaterial der Grundkörper nehmen (passt automatisch zu URP).
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                s_BaseMaterial = probe.GetComponent<Renderer>().sharedMaterial;
                Object.DestroyImmediate(probe);
            }
            mat = new Material(s_BaseMaterial) { color = color, name = "Block_" + ColorUtility.ToHtmlStringRGB(color) };
            s_Materials[color] = mat;
            return mat;
        }

        /// <summary>Ein Block mit Mittelpunkt, Größe, Farbe und optionaler Drehung (lokal zu parent).</summary>
        public static Transform Box(Transform parent, string name, Vector3 center, Vector3 size, Color color,
                                    Vector3? euler = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            RemoveCollider(go);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = center;
            t.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            t.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = GetMaterial(color);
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

        public static void RemoveCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            col.enabled = false;
            if (Application.isPlaying) Object.Destroy(col);
            else Object.DestroyImmediate(col);
        }

        /// <summary>Färbt alle Teile, deren Name mit "Team_" beginnt (z. B. die Weste).</summary>
        public static void ApplyTeamColor(Transform root, Color color)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r.name.StartsWith("Team_"))
                    r.sharedMaterial = GetMaterial(color);
        }
    }
}
