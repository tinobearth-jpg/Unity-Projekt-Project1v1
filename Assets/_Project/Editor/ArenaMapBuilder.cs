using System.IO;
using System.Linq;
using Project1v1.Network;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Project1v1.EditorTools
{
    /// <summary>
    /// Baut per Klick die kompetitive 1v1-Map "Arena Duell".
    /// Menü: Project1v1 > 1v1-Arena erstellen
    ///
    /// Die Map ist punktsymmetrisch (um die Mitte um 180 Grad gedreht gleich), damit
    /// beide Seiten exakt fair sind. Süden (blau) = Host, Norden (rot) = Client.
    ///
    /// Aufbau einer Hälfte (von oben, Norden = +Z, Spieler schaut vom Spawn nach Norden):
    ///   Spawn:      Spawn-Schild vorne, Seitenwände, Ausgänge links und rechts
    ///   Links:      Wallrun-Korridor (zwei 6 m hohe Wände), Sprungschanze, Kiste an der Außenwand
    ///   Rechts:     Hochplattform (3,5 m) mit Duck-Tunnel, Treppenrampe vom Spawn, lange Slide-Rampe zur Mitte
    ///   Mitte:      Mittelblock (2,5 m) mit Rampen von beiden Spawns, Duck-Tunnel quer durch, Deckung oben
    ///   Dazwischen: Kisten, niedrige Deckungen, Säulen und freistehende Wallrun-Wände
    /// Es gibt keine durchgehende Sichtlinie von Spawn zu Spawn.
    /// </summary>
    public static class ArenaMapBuilder
    {
        private const string Root = "Assets/_Project";
        public const string ScenePath = Root + "/Scenes/Arena1v1.unity";
        private const string MaterialFolder = Root + "/Materials/Arena";

        private const float HalfX = 26f;   // Map ist 52 m breit ...
        private const float HalfZ = 44f;   // ... und 88 m lang
        private const float OuterWallHeight = 10f;

        // Materialien
        private static Material s_Floor, s_Concrete, s_ConcreteDark, s_WallrunWall, s_Ramp, s_Crate, s_Metal,
                                s_Cap, s_Neon, s_CenterLine, s_TeamBlue, s_TeamRed, s_TeamBlueGlow, s_TeamRedGlow,
                                s_TeamBlueFloor, s_TeamRedFloor;

        private static GameObject s_South, s_North, s_Center;

        [MenuItem("Project1v1/1v1-Arena erstellen")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Arena existiert schon",
                    "Die Szene Arena1v1 wird neu erstellt (Änderungen daran gehen verloren). Fortfahren?",
                    "Ja, neu erstellen", "Abbrechen"))
                return;

            Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerTestSceneBuilder.PrefabPath);
            if (playerPrefab == null) playerPrefab = MultiplayerTestSceneBuilder.BuildPlayerPrefab();

            CreateMaterials();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            SetupLightingAndCamera();

            var map = new GameObject("Arena_Duell");
            s_South = Group(map, "Sued_Blau");
            s_North = Group(map, "Nord_Rot");
            s_Center = Group(map, "Mitte");

            BuildFloorAndOuterWalls(Group(map, "Boden_und_Aussenwaende"));
            BuildSpawnArea();
            BuildLeftLane();
            BuildRightLane();
            BuildCenter();
            BuildCoverBetween();

            // Spawnpunkte: 0 = Host (Süden, blau), 1 = Client (Norden, rot)
            var spawns = Group(map, "Spawns").transform;
            var spawnA = new GameObject("Spawn_Host").transform;
            spawnA.SetParent(spawns);
            spawnA.SetPositionAndRotation(new Vector3(0f, 0.1f, -38f), Quaternion.identity);
            var spawnB = new GameObject("Spawn_Client").transform;
            spawnB.SetParent(spawns);
            spawnB.SetPositionAndRotation(new Vector3(0f, 0.1f, 38f), Quaternion.Euler(0f, 180f, 0f));

            // NetworkManager + Unity Transport (wie in den anderen Testszenen)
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
            AddToBuildSettings();

            Debug.Log("[Project1v1] 1v1-Arena erstellt: " + ScenePath + ". Play drücken und 'Host starten' klicken.");
        }

        // ---------------- Licht, Kamera, Nachbearbeitung ----------------

        private static void SetupLightingAndCamera()
        {
            var sunGo = GameObject.Find("Directional Light");
            if (sunGo != null)
            {
                var sun = sunGo.GetComponent<Light>();
                sunGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                sun.color = new Color(1f, 0.94f, 0.85f);
                sun.intensity = 1.5f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.85f;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.44f, 0.48f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.2f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.62f, 0.7f, 0.8f);
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 260f;

            // Übersichtskamera, bis der eigene Spieler erscheint. Der Spieler übernimmt später Camera.main.
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.SetPositionAndRotation(new Vector3(0f, 55f, -62f), Quaternion.Euler(42f, 0f, 0f));
                cam.farClipPlane = 400f;
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            }

            // Globale Nachbearbeitung: Bloom (leuchtende Streifen), Tonemapping, leichte Vignette.
            string profilePath = MaterialFolder + "/Arena_PostFX.asset";
            AssetDatabase.DeleteAsset(profilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.8f);
            bloom.scatter.Override(0.65f);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.3f);
            color.contrast.Override(10f);
            color.saturation.Override(12f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.4f);
            foreach (var component in profile.components)
                AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volume = new GameObject("PostFX_Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        // ---------------- Bereiche ----------------

        private static void BuildFloorAndOuterWalls(GameObject g)
        {
            // Boden als 1 m dicker Block (Oberkante y = 0), Kacheln kommen aus der Textur (4 x 4 m).
            Box(g, "Boden", new Vector3(0f, -0.5f, 0f), new Vector3(HalfX * 2f, 1f, HalfZ * 2f), s_Floor);

            float h = OuterWallHeight;
            float lenX = HalfX * 2f + 2f, lenZ = HalfZ * 2f + 2f;
            Box(g, "Aussenwand_N", new Vector3(0, h / 2, HalfZ + 0.5f), new Vector3(lenX, h, 1), s_Concrete);
            Box(g, "Aussenwand_S", new Vector3(0, h / 2, -HalfZ - 0.5f), new Vector3(lenX, h, 1), s_Concrete);
            Box(g, "Aussenwand_O", new Vector3(HalfX + 0.5f, h / 2, 0), new Vector3(1, h, lenZ), s_Concrete);
            Box(g, "Aussenwand_W", new Vector3(-HalfX - 0.5f, h / 2, 0), new Vector3(1, h, lenZ), s_Concrete);

            // Dunkler Sockel unten und Abdeckung oben (nur Optik).
            Deco(g, "Sockel_N", new Vector3(0, 0.3f, HalfZ - 0.05f), new Vector3(HalfX * 2f, 0.6f, 0.2f), s_ConcreteDark);
            Deco(g, "Sockel_S", new Vector3(0, 0.3f, -HalfZ + 0.05f), new Vector3(HalfX * 2f, 0.6f, 0.2f), s_ConcreteDark);
            Deco(g, "Sockel_O", new Vector3(HalfX - 0.05f, 0.3f, 0), new Vector3(0.2f, 0.6f, HalfZ * 2f), s_ConcreteDark);
            Deco(g, "Sockel_W", new Vector3(-HalfX + 0.05f, 0.3f, 0), new Vector3(0.2f, 0.6f, HalfZ * 2f), s_ConcreteDark);
            Deco(g, "Abdeckung_N", new Vector3(0, h + 0.1f, HalfZ + 0.5f), new Vector3(lenX + 0.4f, 0.2f, 1.6f), s_Metal);
            Deco(g, "Abdeckung_S", new Vector3(0, h + 0.1f, -HalfZ - 0.5f), new Vector3(lenX + 0.4f, 0.2f, 1.6f), s_Metal);
            Deco(g, "Abdeckung_O", new Vector3(HalfX + 0.5f, h + 0.1f, 0), new Vector3(1.6f, 0.2f, lenZ + 0.4f), s_Metal);
            Deco(g, "Abdeckung_W", new Vector3(-HalfX - 0.5f, h + 0.1f, 0), new Vector3(1.6f, 0.2f, lenZ + 0.4f), s_Metal);

            // Pfeiler an den Außenwänden alle 8 m (nur Optik, stehen kaum vor, stören den Wallrun nicht).
            for (float z = -40f; z <= 40.01f; z += 8f)
            {
                Deco(g, $"Pfeiler_W_{z:0}", new Vector3(-HalfX, h / 2, z), new Vector3(0.3f, h, 1f), s_ConcreteDark);
                Deco(g, $"Pfeiler_O_{z:0}", new Vector3(HalfX, h / 2, z), new Vector3(0.3f, h, 1f), s_ConcreteDark);
            }
            for (float x = -24f; x <= 24.01f; x += 8f)
            {
                Deco(g, $"Pfeiler_S_{x:0}", new Vector3(x, h / 2, -HalfZ), new Vector3(1f, h, 0.3f), s_ConcreteDark);
                Deco(g, $"Pfeiler_N_{x:0}", new Vector3(x, h / 2, HalfZ), new Vector3(1f, h, 0.3f), s_ConcreteDark);
            }

            // Teamfarbene Leuchtstreifen an den Außenwänden (blau im Süden, rot im Norden).
            MDeco("Leuchtstreifen_Seite_W", new Vector3(-HalfX + 0.2f, 1.2f, -HalfZ / 2f), new Vector3(0.1f, 0.15f, HalfZ), s_TeamBlueGlow, s_TeamRedGlow);
            MDeco("Leuchtstreifen_Seite_O", new Vector3(HalfX - 0.2f, 1.2f, -HalfZ / 2f), new Vector3(0.1f, 0.15f, HalfZ), s_TeamBlueGlow, s_TeamRedGlow);
            MDeco("Leuchtstreifen_Rueckwand", new Vector3(0f, 1.2f, -HalfZ + 0.2f), new Vector3(HalfX * 2f, 0.15f, 0.1f), s_TeamBlueGlow, s_TeamRedGlow);
            MDeco("Leuchtstreifen_Oben_W", new Vector3(-HalfX + 0.05f, h - 0.4f, -HalfZ / 2f), new Vector3(0.1f, 0.1f, HalfZ), s_TeamBlueGlow, s_TeamRedGlow);
            MDeco("Leuchtstreifen_Oben_O", new Vector3(HalfX - 0.05f, h - 0.4f, -HalfZ / 2f), new Vector3(0.1f, 0.1f, HalfZ), s_TeamBlueGlow, s_TeamRedGlow);

            // Mittellinie (weiß leuchtend) und teamfarbener Spawn-Bereich am Boden.
            Deco(s_Center, "Mittellinie", new Vector3(0f, 0.005f, 0f), new Vector3(HalfX * 2f, 0.01f, 0.25f), s_CenterLine);
            MDeco("Spawnzone_Boden", new Vector3(0f, 0.004f, -37f), new Vector3(17f, 0.01f, 14f), s_TeamBlueFloor, s_TeamRedFloor);
        }

        /// <summary>Spawn: Schild vorne (keine Sicht von Spawn zu Spawn), Seitenwände, Ausgänge an den Ecken.</summary>
        private static void BuildSpawnArea()
        {
            MBox("Spawn_Schild", new Vector3(0f, 2f, -30f), new Vector3(10f, 4f, 1f), s_Concrete);
            MDeco("Spawn_Schild_Streifen", new Vector3(0f, 3.6f, -30f), new Vector3(10.04f, 0.15f, 1.04f), s_TeamBlueGlow, s_TeamRedGlow);
            MBox("Spawn_Seite_L", new Vector3(-9f, 1.5f, -34f), new Vector3(0.8f, 3f, 8f), s_TeamBlue, s_TeamRed);
            MBox("Spawn_Seite_R", new Vector3(9f, 1.5f, -34f), new Vector3(0.8f, 3f, 8f), s_TeamBlue, s_TeamRed);
            Cap("Spawn_Seite_L", new Vector3(-9f, 1.5f, -34f), new Vector3(0.8f, 3f, 8f));
            Cap("Spawn_Seite_R", new Vector3(9f, 1.5f, -34f), new Vector3(0.8f, 3f, 8f));

            // Leuchtende Spawn-Plattform (nur Optik) und farbiges Licht.
            MDeco("Spawn_Pad", new Vector3(0f, 0.02f, -38f), new Vector3(3f, 0.04f, 3f), s_TeamBlueGlow, s_TeamRedGlow);
            MLight("Spawn_Licht", new Vector3(0f, 4.5f, -37f), new Color(0.3f, 0.55f, 1f), new Color(1f, 0.3f, 0.25f), 14f, 3f);
        }

        /// <summary>Linke Seite: Wallrun-Korridor, Sprungschanze, Deckung an der Außenwand.</summary>
        private static void BuildLeftLane()
        {
            // Zwei 6 m hohe Wände mit gut 5 m Abstand: an der einen Wand laufen, zur anderen springen.
            WallrunWall("Korridor_Aussen", new Vector3(-21f, 3f, -17f), new Vector3(0.8f, 6f, 18f));
            WallrunWall("Korridor_Innen", new Vector3(-15f, 3f, -17f), new Vector3(0.8f, 6f, 18f));

            // Niedrige Deckung am Korridor-Ausgang (Richtung Mitte).
            MBox("Korridor_Deckung", new Vector3(-18f, 0.75f, -4f), new Vector3(4f, 1.5f, 0.8f), s_Concrete);
            Cap("Korridor_Deckung", new Vector3(-18f, 0.75f, -4f), new Vector3(4f, 1.5f, 0.8f));

            // Sprungschanze: mit Tempo drüber, um weit zu fliegen.
            MRamp("Schanze", new Vector3(-12f, 0f, -26f), Vector3.forward, 4f, 1f, 3f);

            // Kiste an der Außenwand: bricht die lange Sniper-Linie entlang der Wand.
            MBox("Wand_Kiste", new Vector3(-24f, 1f, -2f), new Vector3(2.5f, 2f, 2.5f), s_Crate);
        }

        /// <summary>Rechte Seite: Hochplattform mit Tunnel, Treppenrampe vom Spawn, lange Slide-Rampe zur Mitte.</summary>
        private static void BuildRightLane()
        {
            const float x = 18.5f, top = 3.5f;
            // Plattform aus drei Teilen, damit quer ein Duck-Tunnel (1,4 m hoch) durchgeht.
            MBox("Hochplattform_Hinten", new Vector3(x, top / 2f, -27.25f), new Vector3(9f, top, 3.5f), s_Concrete);
            MBox("Hochplattform_Vorne", new Vector3(x, top / 2f, -20.75f), new Vector3(9f, top, 3.5f), s_Concrete);
            MBox("Hochplattform_Tunneldecke", new Vector3(x, 1.4f + (top - 1.4f) / 2f, -24f), new Vector3(9f, top - 1.4f, 3f), s_Concrete);
            MDeco("Tunnel_Licht", new Vector3(x, 1.38f, -24f), new Vector3(8.6f, 0.04f, 0.2f), s_Neon, s_Neon);
            MDeco("Hochplattform_Kante", new Vector3(x, top - 0.1f, -24f), new Vector3(9.04f, 0.15f, 10.04f), s_TeamBlueGlow, s_TeamRedGlow);

            // Hoch vom Spawn (ca. 24 Grad) und lange, flache Abfahrt Richtung Mitte (zum Sliden, ca. 12 Grad).
            MRamp("Hochplattform_Aufgang", new Vector3(x, 0f, -37f), Vector3.forward, 8f, top, 5f);
            MRamp("Slide_Rampe", new Vector3(x, 0f, -3f), Vector3.back, 16f, top, 8f);

            // Deckung oben: Geländer zur Mitte hin und eine Kiste.
            MBox("Hochplattform_Gelaender", new Vector3(14.3f, top + 0.6f, -24f), new Vector3(0.6f, 1.2f, 6f), s_Metal);
            MBox("Hochplattform_Kiste", new Vector3(21.5f, top + 0.75f, -27.5f), new Vector3(1.5f, 1.5f, 1.5f), s_Crate);
        }

        /// <summary>Mitte: Block mit Rampen von beiden Seiten, Duck-Tunnel quer durch, Deckung oben.</summary>
        private static void BuildCenter()
        {
            const float top = 2.5f;
            MBox("Mittelblock", new Vector3(0f, top / 2f, -3.25f), new Vector3(10f, top, 3.5f), s_Concrete);
            MDeco("Mittelblock_Kante", new Vector3(0f, top - 0.1f, -3.25f), new Vector3(10.04f, 0.15f, 3.54f), s_TeamBlueGlow, s_TeamRedGlow);
            Box(s_Center, "Mittelblock_Tunneldecke", new Vector3(0f, 1.4f + (top - 1.4f) / 2f, 0f), new Vector3(10f, top - 1.4f, 3f), s_Concrete);
            Deco(s_Center, "Mitte_Tunnel_Licht", new Vector3(0f, 1.38f, 0f), new Vector3(9.6f, 0.04f, 0.2f), s_Neon);

            MRamp("Mitte_Rampe", new Vector3(0f, 0f, -15f), Vector3.forward, 10f, top, 6f);

            // Oben: zwei niedrige Deckungen und eine Säule genau in der Mitte.
            MBox("Mitte_Deckung", new Vector3(-3f, top + 0.6f, -3f), new Vector3(3f, 1.2f, 0.6f), s_Metal);
            Box(s_Center, "Mitte_Saeule", new Vector3(0f, top + 1f, 0f), new Vector3(1.2f, 2f, 1.2f), s_ConcreteDark);
            Deco(s_Center, "Mitte_Saeule_Licht", new Vector3(0f, top + 1.85f, 0f), new Vector3(1.24f, 0.12f, 1.24f), s_Neon);

            var lightGo = new GameObject("Mitte_Licht");
            lightGo.transform.SetParent(s_Center.transform);
            lightGo.transform.position = new Vector3(0f, 7f, 0f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.6f, 0.95f, 1f);
            l.range = 16f;
            l.intensity = 2.5f;
        }

        /// <summary>Kisten, Säulen, niedrige Deckungen und freistehende Wände zwischen Spawn und Mitte.</summary>
        private static void BuildCoverBetween()
        {
            // Freistehende Wallrun-Wände neben der Mitte.
            WallrunWall("Freie_Wand", new Vector3(-10f, 3f, 2f), new Vector3(0.8f, 6f, 12f));

            // Säulen zum Wallrun-Springen und als Deckung.
            WallrunWall("Saeule_Links", new Vector3(-5f, 3f, -22f), new Vector3(1.5f, 6f, 1.5f));
            WallrunWall("Saeule_Rechts", new Vector3(12.5f, 3f, -14f), new Vector3(1.5f, 6f, 1.5f));

            // Kistenstapel (groß + klein, mit Crouch-Jump erreichbar).
            MBox("Kiste_Gross", new Vector3(-8f, 1f, -12f), new Vector3(2f, 2f, 2f), s_Crate);
            MBox("Kiste_Klein", new Vector3(-9.6f, 0.6f, -10.4f), new Vector3(1.2f, 1.2f, 1.2f), s_Crate);

            // Niedrige Deckungen (zum Ducken oder Drüberspringen).
            MBox("Deckung_Rechts", new Vector3(8f, 0.75f, -11f), new Vector3(3f, 1.5f, 1.5f), s_Concrete);
            Cap("Deckung_Rechts", new Vector3(8f, 0.75f, -11f), new Vector3(3f, 1.5f, 1.5f));
            MBox("Deckung_Vor_Spawn", new Vector3(4f, 0.75f, -23f), new Vector3(2.5f, 1.5f, 1.5f), s_Concrete);
            Cap("Deckung_Vor_Spawn", new Vector3(4f, 0.75f, -23f), new Vector3(2.5f, 1.5f, 1.5f));
        }

        // ---------------- Bausteine (gespiegelt) ----------------
        // Alles mit "M" wird zweimal gebaut: einmal im Süden und einmal um die Mitte gedreht im Norden.

        private static Vector3 Mirror(Vector3 p) => new Vector3(-p.x, p.y, -p.z);

        private static void MBox(string name, Vector3 center, Vector3 size, Material south, Material north = null)
        {
            Box(s_South, name + "_S", center, size, south);
            Box(s_North, name + "_N", Mirror(center), size, north ?? south);
        }

        private static void MDeco(string name, Vector3 center, Vector3 size, Material south, Material north)
        {
            Deco(s_South, name + "_S", center, size, south);
            Deco(s_North, name + "_N", Mirror(center), size, north);
        }

        private static void MRamp(string name, Vector3 lowEnd, Vector3 direction, float length, float height, float width)
        {
            Ramp(s_South, name + "_S", lowEnd, direction, length, height, width);
            Ramp(s_North, name + "_N", Mirror(lowEnd), -direction, length, height, width);
        }

        private static void MLight(string name, Vector3 pos, Color south, Color north, float range, float intensity)
        {
            foreach (var (parent, p, c, suffix) in new[] { (s_South, pos, south, "_S"), (s_North, Mirror(pos), north, "_N") })
            {
                var go = new GameObject(name + suffix);
                go.transform.SetParent(parent.transform);
                go.transform.position = p;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = c;
                l.range = range;
                l.intensity = intensity;
            }
        }

        /// <summary>Hohe Wand zum Wallrunnen, mit cyan Leuchtstreifen unten und oben als Erkennungszeichen.</summary>
        private static void WallrunWall(string name, Vector3 center, Vector3 size)
        {
            MBox(name, center, size, s_WallrunWall);
            var stripe = new Vector3(size.x + 0.04f, 0.15f, size.z + 0.04f);
            float bottom = center.y - size.y / 2f;
            MDeco(name + "_Streifen_Unten", new Vector3(center.x, bottom + 0.5f, center.z), stripe, s_Neon, s_Neon);
            MDeco(name + "_Streifen_Oben", new Vector3(center.x, bottom + size.y - 0.35f, center.z), stripe, s_Neon, s_Neon);
        }

        /// <summary>Gelbe Abdeckleiste oben auf einer niedrigen Deckung.</summary>
        private static void Cap(string name, Vector3 center, Vector3 size)
        {
            var capSize = new Vector3(size.x + 0.04f, 0.06f, size.z + 0.04f);
            var capPos = new Vector3(center.x, center.y + size.y / 2f + 0.02f, center.z);
            MDeco(name + "_Leiste", capPos, capSize, s_Cap, s_Cap);
        }

        // ---------------- Bausteine (einfach) ----------------

        private static GameObject Group(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform);
            return go;
        }

        private static GameObject Box(GameObject parent, string name, Vector3 center, Vector3 size, Material mat)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent.transform);
            box.transform.SetPositionAndRotation(center, Quaternion.identity);
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = mat;
            box.isStatic = true;
            return box;
        }

        /// <summary>Nur Optik: ohne Collider und ohne Schatten (Streifen, Leisten, Pfeiler).</summary>
        private static void Deco(GameObject parent, string name, Vector3 center, Vector3 size, Material mat)
        {
            var box = Box(parent, name, center, size, mat);
            Object.DestroyImmediate(box.GetComponent<Collider>());
            box.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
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

            // Leuchtende Kanten links und rechts, damit man Rampen sofort erkennt.
            foreach (float side in new[] { -1f, 1f })
            {
                var edge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                edge.name = name + (side < 0 ? "_Kante_L" : "_Kante_R");
                Object.DestroyImmediate(edge.GetComponent<Collider>());
                edge.transform.SetParent(ramp.transform, false);
                edge.transform.localPosition = new Vector3(side * (0.5f - 0.06f / width), 0.52f, 0f);
                edge.transform.localScale = new Vector3(0.12f / width, 0.04f / thickness, 1f);
                var r = edge.GetComponent<Renderer>();
                r.sharedMaterial = s_Cap;
                r.shadowCastingMode = ShadowCastingMode.Off;
                edge.isStatic = true;
            }
        }

        // ---------------- Materialien und Texturen ----------------

        private static void CreateMaterials()
        {
            var tiles = MakeTexture("Arena_Kacheln", 256, TilePixel);
            var concrete = MakeTexture("Arena_Beton", 256, ConcretePixel);

            s_Floor = GetMaterial("Arena_Boden", new Color(0.36f, 0.38f, 0.42f), 0.25f, tiles, new Vector2(HalfX * 2f / 4f, HalfZ * 2f / 4f));
            s_Concrete = GetMaterial("Arena_Beton", new Color(0.78f, 0.78f, 0.76f), 0.1f, concrete, Vector2.one);
            s_ConcreteDark = GetMaterial("Arena_Beton_Dunkel", new Color(0.32f, 0.33f, 0.36f), 0.15f, concrete, Vector2.one);
            s_WallrunWall = GetMaterial("Arena_Wallrun_Wand", new Color(0.42f, 0.47f, 0.56f), 0.2f, concrete, Vector2.one);
            s_Ramp = GetMaterial("Arena_Rampe", new Color(0.95f, 0.55f, 0.18f), 0.3f, concrete, Vector2.one);
            s_Crate = GetMaterial("Arena_Kiste", new Color(0.62f, 0.46f, 0.3f), 0.15f, tiles, Vector2.one);
            s_Metal = GetMaterial("Arena_Metall", new Color(0.22f, 0.24f, 0.27f), 0.7f, null, Vector2.one, metallic: 0.8f);
            s_Cap = GetMaterial("Arena_Leiste_Gelb", new Color(1f, 0.8f, 0.15f), 0.4f, null, Vector2.one, emission: new Color(1f, 0.75f, 0.1f) * 0.6f);
            s_Neon = GetMaterial("Arena_Neon_Cyan", new Color(0.3f, 0.95f, 1f), 0.5f, null, Vector2.one, emission: new Color(0.2f, 0.9f, 1f) * 3f);
            s_CenterLine = GetMaterial("Arena_Mittellinie", Color.white, 0.5f, null, Vector2.one, emission: Color.white * 1.5f);
            s_TeamBlue = GetMaterial("Arena_Team_Blau", new Color(0.22f, 0.4f, 0.85f), 0.25f, concrete, Vector2.one);
            s_TeamRed = GetMaterial("Arena_Team_Rot", new Color(0.85f, 0.25f, 0.22f), 0.25f, concrete, Vector2.one);
            s_TeamBlueGlow = GetMaterial("Arena_Team_Blau_Leuchten", new Color(0.3f, 0.55f, 1f), 0.5f, null, Vector2.one, emission: new Color(0.2f, 0.45f, 1f) * 3f);
            s_TeamRedGlow = GetMaterial("Arena_Team_Rot_Leuchten", new Color(1f, 0.35f, 0.3f), 0.5f, null, Vector2.one, emission: new Color(1f, 0.25f, 0.2f) * 3f);
            s_TeamBlueFloor = GetMaterial("Arena_Team_Blau_Boden", new Color(0.2f, 0.3f, 0.55f), 0.3f, tiles, new Vector2(17f / 4f, 14f / 4f));
            s_TeamRedFloor = GetMaterial("Arena_Team_Rot_Boden", new Color(0.55f, 0.22f, 0.2f), 0.3f, tiles, new Vector2(17f / 4f, 14f / 4f));
            AssetDatabase.SaveAssets();
        }

        private static Material GetMaterial(string name, Color color, float smoothness, Texture2D texture, Vector2 tiling,
                                            float metallic = 0f, Color? emission = null)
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
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            mat.mainTexture = texture;
            mat.mainTextureScale = tiling;
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Erzeugt eine Graustufen-Textur per Formel und speichert sie als PNG im Projekt.</summary>
        private static Texture2D MakeTexture(string name, int size, System.Func<int, int, int, float> pixel)
        {
            string path = $"{MaterialFolder}/{name}.png";
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                byte v = (byte)(Mathf.Clamp01(pixel(x, y, size)) * 255f);
                pixels[y * size + x] = new Color32(v, v, v, 255);
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Bodenkachel: hell mit feinem Korn, dunkle Fuge am Rand, leichte Kante.</summary>
        private static float TilePixel(int x, int y, int size)
        {
            int edge = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
            float grain = Hash(x, y) * 0.06f;
            if (edge < 3) return 0.5f + grain;
            if (edge < 7) return 0.97f + grain * 0.5f;
            return 0.88f + grain;
        }

        /// <summary>Beton: weiche Flecken und Korn.</summary>
        private static float ConcretePixel(int x, int y, int size)
        {
            float u = x / (float)size, v = y / (float)size;
            float n = Mathf.PerlinNoise(u * 6f + 13f, v * 6f + 7f) * 0.6f + Mathf.PerlinNoise(u * 22f + 3f, v * 22f + 29f) * 0.4f;
            return 0.82f + n * 0.14f + Hash(x, y) * 0.05f;
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / (float)uint.MaxValue;
            }
        }

        // ---------------- Build-Liste ----------------

        /// <summary>
        /// Arena in die Build-Liste. Gibt es schon eine Menü-Szene (Name enthält "Menu"/"Menü"),
        /// kommt die Arena direkt dahinter, sonst an erste Stelle.
        /// </summary>
        private static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            int menuIndex = scenes.FindIndex(s =>
            {
                string n = Path.GetFileNameWithoutExtension(s.path).ToLowerInvariant();
                return n.Contains("menu") || n.Contains("menü");
            });
            scenes.Insert(menuIndex >= 0 ? menuIndex + 1 : 0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
