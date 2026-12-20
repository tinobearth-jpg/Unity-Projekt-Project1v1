using System.Collections.Generic;
using Project1v1.Player;
using UnityEngine;

namespace Project1v1.Weapons
{
    /// <summary>
    /// Einfache Schuss-Effekte aus Blöcken: Mündungsfeuer (mit kurzem Licht), Leuchtspur, Einschusslöcher.
    /// Alles nur Optik, ohne Collider.
    /// </summary>
    public static class WeaponEffects
    {
        private const int MaxImpacts = 40;
        private static readonly Queue<GameObject> s_Impacts = new Queue<GameObject>();
        private static Texture2D s_ScopeMask;

        public static void Shot(Vector3 muzzle, Vector3 end, WeaponKind kind)
        {
            if (kind == WeaponKind.Knife) return; // Messer: kein Mündungsfeuer, keine Leuchtspur

            // Mündungsfeuer
            float flashSize = kind == WeaponKind.Sniper ? 0.16f : 0.1f;
            var flash = BlockModel.Box(null, "Muendungsfeuer", muzzle, Vector3.one * flashSize, new Color(1f, 0.8f, 0.3f),
                                       new Vector3(Random.Range(0f, 90f), Random.Range(0f, 90f), Random.Range(0f, 90f)));
            DisableShadows(flash);
            var light = flash.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.75f, 0.4f);
            light.range = 5f;
            light.intensity = 4f;
            Object.Destroy(flash.gameObject, 0.05f);

            // Leuchtspur
            Vector3 d = end - muzzle;
            float len = d.magnitude;
            if (len > 0.5f)
            {
                var tracer = BlockModel.Box(null, "Leuchtspur", muzzle + d * 0.5f,
                    new Vector3(0.015f, 0.015f, len), new Color(1f, 0.92f, 0.6f));
                tracer.rotation = Quaternion.LookRotation(d / len);
                DisableShadows(tracer);
                Object.Destroy(tracer.gameObject, kind == WeaponKind.Sniper ? 0.12f : 0.05f);
            }
        }

        public static void Impact(Vector3 point, Vector3 normal)
        {
            var mark = BlockModel.Box(null, "Einschuss", point + normal * 0.005f, new Vector3(0.07f, 0.07f, 0.01f),
                new Color(0.05f, 0.05f, 0.05f));
            mark.rotation = Quaternion.LookRotation(-normal);
            DisableShadows(mark);
            s_Impacts.Enqueue(mark.gameObject);
            while (s_Impacts.Count > MaxImpacts)
            {
                var old = s_Impacts.Dequeue();
                if (old != null) Object.Destroy(old);
            }
            Object.Destroy(mark.gameObject, 15f);

            // Ein paar Staubkrümel
            for (int i = 0; i < 4; i++)
            {
                var bit = BlockModel.Box(null, "Staub", point + normal * 0.05f + Random.insideUnitSphere * 0.05f,
                    Vector3.one * 0.025f, new Color(0.6f, 0.55f, 0.45f));
                DisableShadows(bit);
                Object.Destroy(bit.gameObject, 0.15f);
            }
        }

        /// <summary>Schwarze Maske mit rundem Loch für das Zielfernrohr.</summary>
        public static Texture2D ScopeMask
        {
            get
            {
                if (s_ScopeMask != null) return s_ScopeMask;
                const int size = 256;
                s_ScopeMask = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                float r = size * 0.5f;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    // Weicher Rand, außen schwarz
                    float a = Mathf.Clamp01((dist - (r - 6f)) / 6f);
                    pixels[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
                s_ScopeMask.SetPixels32(pixels);
                s_ScopeMask.Apply();
                return s_ScopeMask;
            }
        }

        private static void DisableShadows(Transform t)
        {
            if (t.TryGetComponent<Renderer>(out var r))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
