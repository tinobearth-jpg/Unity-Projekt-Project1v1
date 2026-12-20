using System.IO;
using System.Linq;
using Project1v1.Network;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Project1v1.EditorTools
{
    /// <summary>
    /// Baut per Klick ein großes Movement-Testgelände (nur Blöcke) zum Üben von
    /// Wallrun, Sliden, Bunnyhop und Crouch-Jumps.
    /// Menü: Project1v1 > Movement-Testgelände erstellen
    ///
    /// Aufbau (von oben, Norden = +Z):
    ///   Westen (blau):   Wallrun-Korridor, Zickzack-Wände, freistehende Wand
    ///   Mitte (orange):  Hügel mit langer Abfahrt zum Sliden, Rutsch-Tunnel (nur geduckt), lange Gerade
    ///   Osten (grün):    Kistenfeld (Crouch-Jumps), Treppe, Plattform mit Rampe, Säulen, Steilrampe
    ///   Rundherum: 14 m hohe Außenwände
    /// </summary>
    public static class MovementTestMapBuilder
    {
        private const string Root = "Assets/_Project";
        private const string ScenePath = Root + "/Scenes/MovementTest.unity";
        private const string MaterialFolder = Root + "/Materials";

        private const float Half = 70f;        // Gelände ist 140 x 140 m
        private const float OuterWallHeight = 14f;

        private static Material s_Wall, s_Ramp, s_Box, s_Tunnel, s_Floor;

        [MenuItem("Project1v1/Movement-Testgelände erstellen")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Testgelände existiert schon",
                    "Die Szene MovementTest wird neu erstellt (Änderungen daran gehen verloren). Fortfahren?",
                    "Ja, neu erstellen", "Abbrechen"))
                return;

            Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();

            // Spieler-Prefab wiederverwenden (oder neu bauen, falls es fehlt).
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerTestSceneBuilder.PrefabPath);
            if (playerPrefab == null) playerPrefab = MultiplayerTestSceneBuilder.BuildPlayerPrefab();

            CreateMaterials();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var cam = Camera.main;
            if (cam != null)
                cam.transform.SetPositionAndRotation(new Vector3(0f, 70f, -110f), Quaternion.Euler(35f, 0f, 0f));

            var map = new GameObject("Testgelaende");
            BuildFloorAndOuterWalls(map);
            BuildWallrunZone(Group(map, "West_Wallrun"));
            BuildSlideZone(Group(map, "Mitte_Sliden"));
            BuildParkourZone(Group(map, "Ost_Kisten_Rampen"));

            // Spawnpunkte: 0 = Host (Süden), 1 = Client (Norden)
            var spawnA = new GameObject("Spawn_Host").transform;
            spawnA.SetPositionAndRotation(new Vector3(0f, 0.1f, -64f), Quaternion.identity);
            var spawnB = new GameObject("Spawn_Client").transform;
            spawnB.SetPositionAndRotation(new Vector3(10f, 0.1f, 64f), Quaternion.Euler(0f, 180f, 0f));

            // NetworkManager + Unity Transport (wie in der Multiplayer-Testszene)
            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            var transport = nmGo.AddComponent<UnityTransport>();
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = transport;
            nm.NetworkConfig.PlayerPrefab = playerPrefab;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.NetworkConfig.TickRate = 60;
            transport.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");

            var menu = new GameObject("ConnectionMenu").AddComponent<ConnectionMenu>();
            menu.spawnPoints = new[] { spawnA, spawnB };

            EditorSceneManager.SaveScene(scene, ScenePath);

            // Testgelände als erste Szene in die Build-Liste (die alte Szene bleibt drin).
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log("[Project1v1] Movement-Testgelände erstellt: " + ScenePath + ". Play drücken und 'Host starten' klicken.");
        }

        // ---------------- Bereiche ----------------

        private static void BuildFloorAndOuterWalls(GameObject map)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Boden";
            ground.transform.SetParent(map.transform);
            ground.transform.localScale = new Vector3(Half * 2f / 10f, 1f, Half * 2f / 10f);
            ground.GetComponent<Renderer>().sharedMaterial = s_Floor;

            float h = OuterWallHeight, len = Half * 2f + 2f;
            Box(map, "Aussenwand_N", new Vector3(0, h / 2, Half + 0.5f), new Vector3(len, h, 1), s_Wall);
            Box(map, "Aussenwand_S", new Vector3(0, h / 2, -Half - 0.5f), new Vector3(len, h, 1), s_Wall);
            Box(map, "Aussenwand_O", new Vector3(Half + 0.5f, h / 2, 0), new Vector3(1, h, len), s_Wall);
            Box(map, "Aussenwand_W", new Vector3(-Half - 0.5f, h / 2, 0), new Vector3(1, h, len), s_Wall);
        }

        /// <summary>Westen: Wände zum Entlanglaufen und Hin-und-her-Springen.</summary>
        private static void BuildWallrunZone(GameObject g)
        {
            // Korridor: zwei lange, hohe Wände mit 7 m Abstand. Von Wand zu Wand springen!
            Box(g, "Korridor_Links", new Vector3(-61f, 4f, -20f), new Vector3(1, 8, 60), s_Wall);
            Box(g, "Korridor_Rechts", new Vector3(-53f, 4f, -20f), new Vector3(1, 8, 60), s_Wall);

            // Zickzack: versetzte Wände, abwechselnd links und rechts.
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -47f : -39f;
                float z = 18f + i * 12f;
                Box(g, $"Zickzack_{i + 1}", new Vector3(x, 3f, z), new Vector3(1, 6, 10), s_Wall);
            }

            // Freistehende Wand (beide Seiten nutzbar), mit Lücke in der Mitte.
            Box(g, "Freie_Wand_A", new Vector3(-30f, 2.5f, -48f), new Vector3(1, 5, 16), s_Wall);
            Box(g, "Freie_Wand_B", new Vector3(-30f, 2.5f, -26f), new Vector3(1, 5, 16), s_Wall);

            // Niedrige Wand: hier geht Wallrun nur knapp über dem Boden.
            Box(g, "Niedrige_Wand", new Vector3(-30f, 1.25f, 0f), new Vector3(1, 2.5f, 20), s_Wall);
        }

        /// <summary>Mitte: Hügel mit langer Abfahrt, Tunnel, lange Gerade.</summary>
        private static void BuildSlideZone(GameObject g)
        {
            const float width = 14f, height = 6f;
            // Hoch: 20 m Rampe auf 6 m, Plattform 8 m, runter: 40 m lange Abfahrt (zum Sliden).
            Ramp(g, "Huegel_Auffahrt", new Vector3(0f, 0f, -55f), Vector3.forward, 20f, height, width);
            Box(g, "Huegel_Plattform", new Vector3(0f, height / 2f, -31f), new Vector3(width, height, 8f), s_Box);
            Ramp(g, "Huegel_Abfahrt", new Vector3(0f, 0f, 13f), Vector3.back, 40f, height, width);

            // Rutsch-Tunnel: Decke auf 1,4 m Höhe. Stehend passt man nicht durch, geduckt/slidend schon.
            Box(g, "Tunnel_Wand_L", new Vector3(-2.5f, 0.7f, 27f), new Vector3(1f, 1.4f, 14f), s_Tunnel);
            Box(g, "Tunnel_Wand_R", new Vector3(2.5f, 0.7f, 27f), new Vector3(1f, 1.4f, 14f), s_Tunnel);
            Box(g, "Tunnel_Decke", new Vector3(0f, 1.65f, 27f), new Vector3(6f, 0.5f, 14f), s_Tunnel);

            // Kleine Hubbel auf der Geraden hinter dem Tunnel (Bunnyhop-Strecke).
            for (int i = 0; i < 4; i++)
                Ramp(g, $"Hubbel_{i + 1}", new Vector3(-12f, 0f, 38f + i * 7f), Vector3.forward, 3f, 0.6f, 6f);
        }

        /// <summary>Osten: Kisten, Treppe, Plattform mit langer Rampe, Säulen, Steilrampe.</summary>
        private static void BuildParkourZone(GameObject g)
        {
            // Kistenfeld: verschiedene Höhen. Ab ca. 1,5 m braucht man einen Crouch-Jump.
            float[] heights = { 0.5f, 1f, 1.5f, 2f, 2.5f, 3f };
            int n = 0;
            for (int ix = 0; ix < 4; ix++)
            for (int iz = 0; iz < 5; iz++)
            {
                float h = heights[(ix + iz * 2) % heights.Length];
                var pos = new Vector3(28f + ix * 6f, h / 2f, -60f + iz * 7f);
                Box(g, $"Kiste_{++n}_{h:0.0}m", pos, new Vector3(3f, h, 3f), s_Box);
            }

            // Treppe (Stufen 0,25 m) hoch auf eine 3-m-Plattform, dann 30 m Rampe wieder runter.
            for (int i = 0; i < 12; i++)
            {
                float top = 0.25f * (i + 1);
                Box(g, $"Treppe_{i + 1}", new Vector3(58f, top / 2f, -24f + i), new Vector3(6f, top, 1f), s_Box);
            }
            Box(g, "Treppe_Plattform", new Vector3(58f, 1.5f, -7f), new Vector3(6f, 3f, 10f), s_Box);
            Ramp(g, "Treppe_Abfahrt", new Vector3(58f, 0f, 28f), Vector3.back, 30f, 3f, 6f);

            // Säulen (9 m hoch): zum Wallrun-Springen zwischen den Säulen.
            for (int ix = 0; ix < 3; ix++)
            for (int iz = 0; iz < 3; iz++)
                Box(g, $"Saeule_{ix}_{iz}", new Vector3(30f + ix * 7f, 4.5f, 8f + iz * 9f), new Vector3(2f, 9f, 2f), s_Wall);

            // Steilrampe (ca. 35 Grad) auf eine 5-m-Plattform: bergauf mit Schwung.
            Ramp(g, "Steilrampe", new Vector3(26f, 0f, 50f), Vector3.right, 7f, 5f, 6f);
            Box(g, "Steilrampe_Plattform", new Vector3(36f, 2.5f, 50f), new Vector3(6f, 5f, 6f), s_Box);
            // Flache Rampe von der anderen Seite wieder runter.
            Ramp(g, "Steilrampe_Abfahrt", new Vector3(59f, 0f, 50f), Vector3.left, 20f, 5f, 6f);
        }

        // ---------------- Bausteine ----------------

        private static GameObject Group(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform);
            return go;
        }

        private static void Box(GameObject parent, string name, Vector3 center, Vector3 size, Material mat)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent.transform);
            box.transform.SetPositionAndRotation(center, Quaternion.identity);
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = mat;
            box.isStatic = true;
        }

        /// <summary>
        /// Schräge Rampe. Das untere Ende liegt bei 'lowEnd' auf dem Boden, sie steigt in Richtung
        /// 'direction' über 'length' Meter (waagrecht) auf 'height' Meter an.
        /// </summary>
        private static void Ramp(GameObject parent, string name, Vector3 lowEnd, Vector3 direction,
                                 float length, float height, float width)
        {
            const float thickness = 0.5f;
            direction.y = 0f;
            direction.Normalize();
            Vector3 slope = direction * length + Vector3.up * height;
            Quaternion rot = Quaternion.LookRotation(slope.normalized, Vector3.up);
            Vector3 normal = rot * Vector3.up;
            Vector3 topCenter = lowEnd + slope * 0.5f;

            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = name;
            ramp.transform.SetParent(parent.transform);
            ramp.transform.SetPositionAndRotation(topCenter - normal * (thickness * 0.5f), rot);
            ramp.transform.localScale = new Vector3(width, thickness, slope.magnitude);
            ramp.GetComponent<Renderer>().sharedMaterial = s_Ramp;
            ramp.isStatic = true;
        }

        private static void CreateMaterials()
        {
            s_Floor = GetMaterial("Map_Boden", new Color(0.55f, 0.55f, 0.55f));
            s_Wall = GetMaterial("Map_Wand", new Color(0.35f, 0.5f, 0.85f));
            s_Ramp = GetMaterial("Map_Rampe", new Color(0.95f, 0.6f, 0.2f));
            s_Box = GetMaterial("Map_Kiste", new Color(0.45f, 0.75f, 0.4f));
            s_Tunnel = GetMaterial("Map_Tunnel", new Color(0.85f, 0.3f, 0.3f));
        }

        private static Material GetMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
