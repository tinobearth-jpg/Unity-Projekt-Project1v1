using System.Collections.Generic;
using System.IO;
using System.Text;
using Project1v1.Player;
using UnityEngine;

namespace Project1v1.Weapons
{
    /// <summary>
    /// Lädt die detaillierten 3D-Waffenmodelle aus <c>Assets/_Project/Resources/WeaponModels</c>.
    /// Quelle: Poly Haven (CC0, frei nutzbar): "Service Pistol" und "Bolt Action Rifle 7.62" von Mateusz Sadek,
    /// "Antique Katana 01" von Tal Swicegood.
    ///
    /// Die Modelle liegen als kleine Binärdatei (.bytes) vor, schon gedreht und skaliert:
    /// Griff bei (0,0,0), Lauf nach +Z, oben = +Y, Maße in Metern. Jedes Modell besteht aus Teilen
    /// (z. B. "slide" bei der Pistole, "bolt" und "scope" beim Gewehr), die einzeln bewegt werden können.
    /// Fehlt eine Datei, gibt <see cref="Build"/> null zurück und es wird das Blockmodell benutzt.
    /// </summary>
    public static class ImportedWeaponModels
    {
        public const string Folder = "WeaponModels/";

        private class Part
        {
            public string name;
            public Vector3 pivot;
            public Mesh mesh;
            public string[] materials;
        }

        private static readonly Dictionary<string, List<Part>> s_Cache = new Dictionary<string, List<Part>>();
        private static readonly Dictionary<string, Material> s_Materials = new Dictionary<string, Material>();

        /// <summary>Baut das Modell <paramref name="key"/> ("pistol", "rifle", "katana") unter parent.</summary>
        public static Transform Build(string key, Transform parent, string rootName)
        {
            var parts = Load(key);
            if (parts == null) return null;

            var root = new GameObject(rootName).transform;
            root.SetParent(parent, false);
            foreach (var p in parts)
            {
                var go = new GameObject(p.name);
                go.transform.SetParent(root, false);
                go.transform.localPosition = p.pivot;
                go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
                var r = go.AddComponent<MeshRenderer>();
                var mats = new Material[p.materials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = GetMaterial(p.materials[i]);
                r.sharedMaterials = mats;
            }
            return root;
        }

        /// <summary>Gibt es das Modell (Datei vorhanden und lesbar)?</summary>
        public static bool Has(string key) => Load(key) != null;

        private static Material GetMaterial(string name)
        {
            if (s_Materials.TryGetValue(name, out var m) && m != null) return m;
            if (name == "glass")
                m = BlockModel.GetMaterial(new Color(0.12f, 0.2f, 0.25f), Surface.Glass);
            else
                m = Resources.Load<Material>(Folder + name);
            if (m == null) m = BlockModel.GetMaterial(new Color(0.3f, 0.3f, 0.32f), Surface.Metal);
            s_Materials[name] = m;
            return m;
        }

        private static List<Part> Load(string key)
        {
            if (s_Cache.TryGetValue(key, out var cached)) return cached;
            List<Part> parts = null;
            var asset = Resources.Load<TextAsset>(Folder + key);
            if (asset != null)
            {
                try { parts = Parse(asset.bytes, key); }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[Project1v1] Waffenmodell '{key}' konnte nicht gelesen werden: {e.Message}");
                    parts = null;
                }
            }
            s_Cache[key] = parts;
            return parts;
        }

        /// <summary>
        /// Format: "WPN1", Anzahl Teile; je Teil: Name, Drehpunkt, Anzahl Ecken, Positionen, Normalen, UVs,
        /// Anzahl Untermeshes; je Untermesh: Materialname, Anzahl Indizes, Indizes.
        /// </summary>
        private static List<Part> Parse(byte[] data, string key)
        {
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "WPN1") throw new IOException("falsches Format");
                int partCount = reader.ReadInt32();
                var parts = new List<Part>(partCount);
                for (int p = 0; p < partCount; p++)
                {
                    var part = new Part { name = ReadString(reader), pivot = ReadVector3(reader) };
                    int n = reader.ReadInt32();
                    var pos = new Vector3[n];
                    var nrm = new Vector3[n];
                    var uv = new Vector2[n];
                    for (int i = 0; i < n; i++) pos[i] = ReadVector3(reader);
                    for (int i = 0; i < n; i++) nrm[i] = ReadVector3(reader);
                    for (int i = 0; i < n; i++) uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());

                    var mesh = new Mesh { name = key + "_" + part.name };
                    if (n > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.vertices = pos;
                    mesh.normals = nrm;
                    mesh.uv = uv;
                    int subCount = reader.ReadInt32();
                    mesh.subMeshCount = subCount;
                    part.materials = new string[subCount];
                    for (int s = 0; s < subCount; s++)
                    {
                        part.materials[s] = ReadString(reader);
                        int count = reader.ReadInt32();
                        var idx = new int[count];
                        for (int i = 0; i < count; i++) idx[i] = reader.ReadInt32();
                        mesh.SetTriangles(idx, s);
                    }
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    part.mesh = mesh;
                    parts.Add(part);
                }
                return parts;
            }
        }

        private static string ReadString(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
        private static Vector3 ReadVector3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }
}
