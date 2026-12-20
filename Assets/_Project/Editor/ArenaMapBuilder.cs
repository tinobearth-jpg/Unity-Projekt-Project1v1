using System.Collections.Generic;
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
    ///
    /// Grafik: Texturen mit Normal Maps (Beton-Schalung, Bodenplatten, Metall, Holz, Riffelblech) werden per Code
    /// erzeugt, alle Blöcke haben Welt-UVs (nichts gestreckt). Dazu Himmel mit Sonne, Umgebungslicht vom Himmel,
    /// Reflection Probe, Wandlampen, Hochhäuser rundherum und Post-Processing.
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
                                s_TeamBlueFloor, s_TeamRedFloor, s_Skyline, s_Lamp, s_OuterGround;

        // Würfel-Meshes mit Welt-UVs (Textur wiederholt sich je Meter gleich, egal wie groß ein Block ist).
        private static readonly Dictionary<Vector3, Mesh> s_MeshCache = new Dictionary<Vector3, Mesh>();
        private static Mesh s_MeshContainer;
        private const string MeshAssetPath = MaterialFolder + "/Arena_Meshes.asset";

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
            CreateMeshContainer();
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
            BuildWallLamps(Group(map, "Wandlampen"));
            BuildSurroundings(Group(map, "Umgebung"));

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

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);

            // "Generate Lighting" ohne Lightmaps: berechnet nur Umgebungslicht vom Himmel und die Spiegelung
            // (Reflection Probe). Dauert nur ein paar Sekunden.
            if (Lightmapping.Bake())
                EditorSceneManager.SaveScene(scene, ScenePath);
            else
                Debug.LogWarning("[Project1v1] Licht konnte nicht berechnet werden. Window > Rendering > Lighting > 'Generate Lighting' klicken.");

            AddToBuildSettings();

            Debug.Log("[Project1v1] 1v1-Arena erstellt: " + ScenePath + ". Play drücken und 'Host starten' klicken.");
        }

        // ---------------- Licht, Kamera, Nachbearbeitung ----------------

        private static void SetupLightingAndCamera()
        {
            // Sonne: warmes Nachmittagslicht von schräg oben, weiche Schatten.
            Light sun = null;
            var sunGo = GameObject.Find("Directional Light");
            if (sunGo != null)
            {
                sunGo.name = "Sonne";
                sun = sunGo.GetComponent<Light>();
                sunGo.transform.rotation = Quaternion.Euler(40f, -38f, 0f);
                sun.color = new Color(1f, 0.9f, 0.78f);
                sun.intensity = 1.7f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.9f;
                sun.shadowBias = 0.05f;
                sun.shadowNormalBias = 0.4f;
            }

            // Himmel (prozedural) mit sichtbarer Sonne.
            string skyPath = MaterialFolder + "/Arena_Himmel.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, skyPath);
            }
            sky.SetFloat("_SunDisk", 2f);            // 2 = hochwertige Sonnenscheibe
            sky.DisableKeyword("_SUNDISK_NONE");
            sky.DisableKeyword("_SUNDISK_SIMPLE");
            sky.EnableKeyword("_SUNDISK_HIGH_QUALITY");
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_SunSizeConvergence", 6f);
            sky.SetFloat("_AtmosphereThickness", 0.85f);
            sky.SetColor("_SkyTint", new Color(0.46f, 0.55f, 0.7f));
            sky.SetColor("_GroundColor", new Color(0.33f, 0.33f, 0.35f));
            sky.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            if (sun != null) RenderSettings.sun = sun;

            // Umgebungslicht und Spiegelungen kommen vom Himmel (wird unten per "Generate Lighting" berechnet).
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.1f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.9f;

            // Leichter Dunst in der Ferne: Häuser draußen verschwimmen, die Arena bleibt klar.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.74f, 0.82f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 240f;

            // Lichteinstellungen: keine Lightmaps (schnell), nur Umgebung + Reflection Probe.
            string lightingPath = MaterialFolder + "/Arena_Licht.lighting";
            var lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(lightingPath);
            if (lighting == null)
            {
                lighting = new LightingSettings();
                AssetDatabase.CreateAsset(lighting, lightingPath);
            }
            lighting.bakedGI = false;
            lighting.realtimeGI = false;
            lighting.autoGenerate = false;
            EditorUtility.SetDirty(lighting);
            Lightmapping.lightingSettings = lighting;

            // Spiegelung der Arena (für Metall, Pfützen-Glanz auf dem Boden usw.).
            var probeGo = new GameObject("Reflection_Probe");
            probeGo.transform.position = new Vector3(0f, 4f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Baked;
            probe.size = new Vector3(HalfX * 2f + 2f, 24f, HalfZ * 2f + 2f);
            probe.boxProjection = true;
            probe.resolution = 256;
            probe.intensity = 1f;

            // Übersichtskamera, bis der eigene Spieler erscheint. Der Spieler übernimmt später Camera.main.
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.SetPositionAndRotation(new Vector3(0f, 55f, -62f), Quaternion.Euler(42f, 0f, 0f));
                cam.farClipPlane = 600f;
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.renderShadows = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            }

            // Globale Nachbearbeitung.
            string profilePath = MaterialFolder + "/Arena_PostFX.asset";
            AssetDatabase.DeleteAsset(profilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);

            var bloom = profile.Add<Bloom>(true);           // Leuchtstreifen strahlen
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.65f);
            bloom.scatter.Override(0.6f);
            var tone = profile.Add<Tonemapping>(true);      // filmischer Look, keine ausgebrannten Farben
            tone.mode.Override(TonemappingMode.ACES);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.45f);
            color.contrast.Override(14f);
            color.saturation.Override(10f);
            var white = profile.Add<WhiteBalance>(true);   // etwas wärmer
            white.temperature.Override(6f);
            var smh = profile.Add<ShadowsMidtonesHighlights>(true); // Schatten leicht blau, Lichter leicht warm
            smh.shadows.Override(new Vector4(0.94f, 0.98f, 1.08f, 0f));
            smh.highlights.Override(new Vector4(1.04f, 1.01f, 0.96f, 0f));
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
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
            box.GetComponent<MeshFilter>().sharedMesh = WorldUvCube(size);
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
            ramp.GetComponent<MeshFilter>().sharedMesh = WorldUvCube(ramp.transform.localScale);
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
            // Alte, einfache Texturen der ersten Version entfernen.
            AssetDatabase.DeleteAsset(MaterialFolder + "/Arena_Kacheln.png");
            AssetDatabase.DeleteAsset(MaterialFolder + "/Arena_Beton.png");

            // Texturen: Graustufen-Farbe + Normal Map (Relief). Die Farbe kommt vom Material.
            var concrete = MakeTextureSet("Arena_Tex_Beton", 512, ConcreteSample, 3f);
            var tiles = MakeTextureSet("Arena_Tex_Boden", 512, FloorSample, 3f);
            var metal = MakeTextureSet("Arena_Tex_Metall", 512, MetalSample, 2.5f);
            var wood = MakeTextureSet("Arena_Tex_Holz", 512, WoodSample, 4f);
            var tread = MakeTextureSet("Arena_Tex_Riffelblech", 256, TreadSample, 5f);

            // Kachelung in "Wiederholungen pro Meter" (die Meshes haben Welt-UVs in Metern).
            const float concreteRep = 1f / 2f, floorRep = 1f / 4f, metalRep = 1f / 2f, woodRep = 1f, treadRep = 1f / 0.5f;

            s_Floor = GetMaterial("Arena_Boden", new Color(0.46f, 0.48f, 0.52f), 0.35f, tiles, floorRep);
            s_Concrete = GetMaterial("Arena_Beton", new Color(0.8f, 0.79f, 0.76f), 0.12f, concrete, concreteRep);
            s_ConcreteDark = GetMaterial("Arena_Beton_Dunkel", new Color(0.36f, 0.37f, 0.4f), 0.2f, concrete, concreteRep);
            s_WallrunWall = GetMaterial("Arena_Wallrun_Wand", new Color(0.44f, 0.5f, 0.6f), 0.35f, metal, metalRep, metallic: 0.3f);
            s_Ramp = GetMaterial("Arena_Rampe", new Color(0.95f, 0.52f, 0.16f), 0.45f, tread, treadRep, metallic: 0.2f);
            s_Crate = GetMaterial("Arena_Kiste", new Color(0.72f, 0.53f, 0.34f), 0.18f, wood, woodRep);
            s_Metal = GetMaterial("Arena_Metall", new Color(0.3f, 0.32f, 0.35f), 0.6f, metal, metalRep, metallic: 0.85f);
            s_Cap = GetMaterial("Arena_Leiste_Gelb", new Color(1f, 0.8f, 0.15f), 0.4f, null, 1f, emission: new Color(1f, 0.75f, 0.1f) * 0.6f);
            s_Neon = GetMaterial("Arena_Neon_Cyan", new Color(0.3f, 0.95f, 1f), 0.5f, null, 1f, emission: new Color(0.2f, 0.9f, 1f) * 3f);
            s_CenterLine = GetMaterial("Arena_Mittellinie", Color.white, 0.5f, null, 1f, emission: Color.white * 1.5f);
            s_TeamBlue = GetMaterial("Arena_Team_Blau", new Color(0.24f, 0.42f, 0.88f), 0.3f, concrete, concreteRep);
            s_TeamRed = GetMaterial("Arena_Team_Rot", new Color(0.88f, 0.27f, 0.23f), 0.3f, concrete, concreteRep);
            s_TeamBlueGlow = GetMaterial("Arena_Team_Blau_Leuchten", new Color(0.3f, 0.55f, 1f), 0.5f, null, 1f, emission: new Color(0.2f, 0.45f, 1f) * 3f);
            s_TeamRedGlow = GetMaterial("Arena_Team_Rot_Leuchten", new Color(1f, 0.35f, 0.3f), 0.5f, null, 1f, emission: new Color(1f, 0.25f, 0.2f) * 3f);
            s_TeamBlueFloor = GetMaterial("Arena_Team_Blau_Boden", new Color(0.26f, 0.36f, 0.62f), 0.4f, tiles, floorRep);
            s_TeamRedFloor = GetMaterial("Arena_Team_Rot_Boden", new Color(0.62f, 0.27f, 0.24f), 0.4f, tiles, floorRep);
            s_Skyline = GetMaterial("Arena_Hochhaus", new Color(0.5f, 0.54f, 0.6f), 0.3f, concrete, 1f / 6f);
            s_Lamp = GetMaterial("Arena_Lampe", new Color(1f, 0.95f, 0.85f), 0.5f, null, 1f, emission: new Color(1f, 0.9f, 0.75f) * 4f);
            s_OuterGround = GetMaterial("Arena_Aussenboden", new Color(0.3f, 0.31f, 0.33f), 0.15f, concrete, 1f / 8f);
            AssetDatabase.SaveAssets();
        }

        private static Material GetMaterial(string name, Color color, float smoothness, (Texture2D albedo, Texture2D normal)? textures,
                                            float repeatsPerMeter, float metallic = 0f, Color? emission = null)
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
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            mat.mainTexture = textures?.albedo;
            mat.mainTextureScale = new Vector2(repeatsPerMeter, repeatsPerMeter);
            if (textures.HasValue && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", textures.Value.normal);
                mat.SetTextureScale("_BumpMap", new Vector2(repeatsPerMeter, repeatsPerMeter));
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                if (mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", null);
                mat.DisableKeyword("_NORMALMAP");
            }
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

        // ---------------- Texturen per Formel ----------------
        // Jede Formel liefert für (u, v) im Bereich 0..1 eine Höhe (Relief) und eine Helligkeit.
        // Alle Muster wiederholen sich nahtlos.

        private delegate void Sampler(float u, float v, out float height, out float albedo);

        /// <summary>Erzeugt Farb-Textur und Normal Map und speichert beide als PNG im Projekt.</summary>
        private static (Texture2D albedo, Texture2D normal) MakeTextureSet(string name, int size, Sampler sample, float bump)
        {
            var heights = new float[size * size];
            var albedo = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                sample((x + 0.5f) / size, (y + 0.5f) / size, out float h, out float a);
                heights[y * size + x] = h;
                byte b = (byte)(Mathf.Clamp01(a) * 255f);
                albedo[y * size + x] = new Color32(b, b, b, 255);
            }

            var normal = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = heights[y * size + (x + 1) % size] - heights[y * size + (x + size - 1) % size];
                float dy = heights[((y + 1) % size) * size + x] - heights[((y + size - 1) % size) * size + x];
                var n = new Vector3(-dx * bump * size / 64f, -dy * bump * size / 64f, 1f).normalized;
                normal[y * size + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255f), (byte)((n.y * 0.5f + 0.5f) * 255f),
                                                   (byte)((n.z * 0.5f + 0.5f) * 255f), 255);
            }

            var albedoTex = SavePng($"{MaterialFolder}/{name}.png", size, albedo, false);
            var normalTex = SavePng($"{MaterialFolder}/{name}_Normal.png", size, normal, true);
            return (albedoTex, normalTex);
        }

        private static Texture2D SavePng(string path, int size, Color32[] pixels, bool isNormalMap)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Beton-Schalung (2 x 2 m): Platten 2 m x 1 m, Fugen, Ankerlöcher, Flecken.</summary>
        private static void ConcreteSample(float u, float v, out float height, out float albedo)
        {
            float mu = u * 2f, mv = v * 2f;                       // in Metern
            float seamV = Mathf.Abs(mv - Mathf.Round(mv));        // waagrechte Fugen alle 1 m
            float seamU = Mathf.Min(u, 1f - u) * 2f;              // senkrechte Fuge alle 2 m
            float seam = Mathf.Min(seamU, seamV);
            float groove = 1f - Smooth(0.006f, 0.016f, seam);

            // Ankerlöcher im 50-cm-Raster
            float hx = mu * 2f, hy = mv * 2f;
            float dx = (hx - Mathf.Floor(hx) - 0.5f) * 0.5f, dy = (hy - Mathf.Floor(hy) - 0.5f) * 0.5f;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            float hole = 1f - Smooth(0.012f, 0.02f, dist);

            float fine = Fbm(u, v, 24, 4, 1);
            float blotch = Fbm(u, v, 3, 4, 2);
            float streak = Fbm(u, v, 2, 3, 3, 4, 1);             // senkrechte Wasserläufe
            height = 0.5f + (fine - 0.5f) * 0.1f - groove * 0.5f - hole * 0.6f;
            albedo = 0.84f + (blotch - 0.5f) * 0.22f + (fine - 0.5f) * 0.12f - Mathf.Max(0f, streak - 0.55f) * 0.35f
                     - groove * 0.25f - hole * 0.45f;
        }

        /// <summary>Bodenplatten (4 x 4 m Textur, Platten 2 x 2 m) mit Fasen, Korn und leicht unterschiedlichen Platten.</summary>
        private static void FloorSample(float u, float v, out float height, out float albedo)
        {
            float mu = u * 2f, mv = v * 2f;                       // Plattenraster
            float eu = Mathf.Abs(mu - Mathf.Round(mu)) * 2f, ev = Mathf.Abs(mv - Mathf.Round(mv)) * 2f; // Abstand zur Fuge in m
            float edge = Mathf.Min(eu, ev);
            float bevel = Smooth(0.008f, 0.04f, edge);
            int tile = (int)Mathf.Floor(mu) + (int)Mathf.Floor(mv) * 7;
            float tileShade = (Hash(tile, 3) - 0.5f) * 0.08f;

            float fine = Fbm(u, v, 48, 3, 5);
            float mottle = Fbm(u, v, 6, 4, 6);
            float scuff = Fbm(u, v, 12, 3, 7);
            height = 0.5f * bevel + (fine - 0.5f) * 0.08f;
            albedo = 0.8f + tileShade + (mottle - 0.5f) * 0.18f + (fine - 0.5f) * 0.1f
                     - Mathf.Max(0f, scuff - 0.6f) * 0.5f - (1f - bevel) * 0.35f;
        }

        /// <summary>Metallplatten (2 x 2 m): gebürstet, Platten 1 x 1 m, Nieten in den Ecken.</summary>
        private static void MetalSample(float u, float v, out float height, out float albedo)
        {
            float mu = u * 2f, mv = v * 2f;
            float eu = Mathf.Abs(mu - Mathf.Round(mu)), ev = Mathf.Abs(mv - Mathf.Round(mv));
            float seam = 1f - Smooth(0.004f, 0.01f, Mathf.Min(eu, ev));
            float ru = Mathf.Abs(eu - 0.05f), rv = Mathf.Abs(ev - 0.05f);
            float rivet = 1f - Smooth(0.008f, 0.014f, Mathf.Sqrt(ru * ru + rv * rv));
            float brushed = Fbm(u, v, 2, 3, 11, 1, 48);           // feine Längsstreifen
            float wear = Fbm(u, v, 5, 4, 12);
            height = 0.5f + (brushed - 0.5f) * 0.05f - seam * 0.5f + rivet * 0.4f;
            albedo = 0.78f + (brushed - 0.5f) * 0.25f + (wear - 0.5f) * 0.18f - seam * 0.35f + rivet * 0.1f;
        }

        /// <summary>Holzbretter (1 x 1 m): 5 Bretter, Maserung, dunkle Fugen.</summary>
        private static void WoodSample(float u, float v, out float height, out float albedo)
        {
            float pv = v * 5f;
            int plank = (int)Mathf.Floor(pv);
            float inPlank = pv - plank;
            float gap = 1f - Smooth(0.02f, 0.06f, Mathf.Min(inPlank, 1f - inPlank));
            float shift = Hash(plank, 21);
            float grain = Fbm(u + shift, v, 3, 4, 22, 1, 40);
            float rings = Mathf.Sin((grain * 18f + u * 4f) * Mathf.PI) * 0.5f + 0.5f;
            float plankShade = (Hash(plank, 23) - 0.5f) * 0.2f;
            height = 0.5f + rings * 0.06f - gap * 0.6f;
            albedo = 0.72f + plankShade + (grain - 0.5f) * 0.3f + rings * 0.08f - gap * 0.5f;
        }

        /// <summary>Riffelblech (0,5 x 0,5 m): erhabene Rauten im Wechsel, abgenutzte Farbe.</summary>
        private static void TreadSample(float u, float v, out float height, out float albedo)
        {
            float cu = u * 8f, cv = v * 8f;
            int iu = (int)Mathf.Floor(cu), iv = (int)Mathf.Floor(cv);
            float fu = cu - iu - 0.5f, fv = cv - iv - 0.5f;
            bool flip = ((iu + iv) & 1) == 0;
            // Längliche, schräge Raute, abwechselnd um 90 Grad gedreht.
            float along = flip ? Mathf.Abs(fu + fv) : Mathf.Abs(fu - fv);
            float across = flip ? Mathf.Abs(fu - fv) : Mathf.Abs(fu + fv);
            float d = across * 1.7f + along * 0.45f;
            float bumpShape = 1f - Smooth(0.25f, 0.33f, d);
            float wear = Fbm(u, v, 4, 4, 31);
            height = bumpShape * 0.8f;
            albedo = 0.8f + (wear - 0.5f) * 0.25f + bumpShape * Mathf.Max(0f, wear - 0.4f) * 0.4f;
        }

        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Nahtlos wiederholendes Rauschen mit mehreren Ebenen (Perioden px/py je Richtung).</summary>
        private static float Fbm(float u, float v, int period, int octaves, int seed, int stretchX = 1, int stretchY = 1)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int px = period * stretchX, py = period * stretchY;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise(u * px, v * py, px, py, seed + o * 17) * amp;
                norm += amp;
                amp *= 0.5f;
                px *= 2;
                py *= 2;
            }
            return sum / norm;
        }

        private static float ValueNoise(float x, float y, int px, int py, int seed)
        {
            int x0 = (int)Mathf.Floor(x), y0 = (int)Mathf.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float Corner(int cx, int cy) => Hash(((cx % px) + px) % px + (((cy % py) + py) % py) * 4099, seed);
            float a = Mathf.Lerp(Corner(x0, y0), Corner(x0 + 1, y0), fx);
            float b = Mathf.Lerp(Corner(x0, y0 + 1), Corner(x0 + 1, y0 + 1), fx);
            return Mathf.Lerp(a, b, fy);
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

        // ---------------- Meshes mit Welt-UVs ----------------

        private static void CreateMeshContainer()
        {
            s_MeshCache.Clear();
            AssetDatabase.DeleteAsset(MeshAssetPath);
            s_MeshContainer = new Mesh { name = "Arena_Meshes" };
            AssetDatabase.CreateAsset(s_MeshContainer, MeshAssetPath);
        }

        /// <summary>
        /// Einheitswürfel (wie der Standard-Würfel), aber die UVs sind in Metern der späteren Größe.
        /// So hat jede Fläche die gleiche Texturdichte und nichts wirkt gestreckt.
        /// </summary>
        private static Mesh WorldUvCube(Vector3 size)
        {
            var key = new Vector3(Mathf.Round(size.x * 100f), Mathf.Round(size.y * 100f), Mathf.Round(size.z * 100f));
            if (s_MeshCache.TryGetValue(key, out var cached)) return cached;

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Vector3[] faceNormals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var n in faceNormals)
            {
                // v zeigt bei Seitenflächen nach oben, bei Deckel/Boden nach vorne; u zeigt (von außen gesehen)
                // nach rechts. Unity ist linkshändig: rechts = Cross(oben, Blickrichtung) mit Blickrichtung = -n.
                Vector3 vAxis = Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up;
                Vector3 uAxis = Vector3.Cross(n, vAxis);
                float su = Mathf.Abs(Vector3.Dot(size, uAxis)), sv = Mathf.Abs(Vector3.Dot(size, vAxis));
                int start = verts.Count;
                Vector2[] corners = { new Vector2(-0.5f, -0.5f), new Vector2(-0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, -0.5f) };
                foreach (var c in corners)
                {
                    verts.Add(n * 0.5f + uAxis * c.x + vAxis * c.y);
                    normals.Add(n);
                    uvs.Add(new Vector2((c.x + 0.5f) * su, (c.y + 0.5f) * sv));
                }
                tris.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }

            var mesh = new Mesh { name = $"Block_{size.x:0.##}x{size.y:0.##}x{size.z:0.##}" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            AssetDatabase.AddObjectToAsset(mesh, s_MeshContainer);
            s_MeshCache[key] = mesh;
            return mesh;
        }

        // ---------------- Wandlampen und Umgebung ----------------

        /// <summary>Leuchtende Lampen an den Außenwänden (nur Optik, Bloom lässt sie strahlen).</summary>
        private static void BuildWallLamps(GameObject g)
        {
            const float y = 7f;
            foreach (float z in new[] { -36f, -20f, -4f, 4f, 20f, 36f })
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = side * (HalfX - 0.12f);
                    Deco(g, $"Lampe_Gehaeuse_{(side < 0 ? "W" : "O")}_{z:0}", new Vector3(x, y, z), new Vector3(0.24f, 0.5f, 2.4f), s_Metal);
                    Deco(g, $"Lampe_Licht_{(side < 0 ? "W" : "O")}_{z:0}", new Vector3(side * (HalfX - 0.25f), y - 0.05f, z), new Vector3(0.04f, 0.25f, 2.1f), s_Lamp);
                }
            }
            foreach (float x in new[] { -20f, -4f, 4f, 20f })
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    float z = side * (HalfZ - 0.12f);
                    Deco(g, $"Lampe_Gehaeuse_{(side < 0 ? "S" : "N")}_{x:0}", new Vector3(x, y, z), new Vector3(2.4f, 0.5f, 0.24f), s_Metal);
                    Deco(g, $"Lampe_Licht_{(side < 0 ? "S" : "N")}_{x:0}", new Vector3(x, y - 0.05f, side * (HalfZ - 0.25f)), new Vector3(2.1f, 0.25f, 0.04f), s_Lamp);
                }
            }
        }

        /// <summary>Hochhäuser und Boden rund um die Arena, damit sie nicht im Nichts schwebt (ohne Collider).</summary>
        private static void BuildSurroundings(GameObject g)
        {
            Deco(g, "Aussenboden", new Vector3(0f, -0.56f, 0f), new Vector3(700f, 1f, 700f), s_OuterGround);

            var rng = new System.Random(1337);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int n = 0;
            for (int ring = 0; ring < 3; ring++)
            {
                float radius = 70f + ring * 45f;
                int count = 14 + ring * 6;
                for (int i = 0; i < count; i++)
                {
                    float angle = (i + R(-0.3f, 0.3f)) / count * Mathf.PI * 2f;
                    var pos = new Vector3(Mathf.Cos(angle) * radius * 0.85f, 0f, Mathf.Sin(angle) * radius * 1.15f);
                    float w = R(12f, 26f), d = R(12f, 26f), h = R(18f, 45f) + ring * 15f;
                    Deco(g, $"Hochhaus_{++n}", pos + Vector3.up * (h / 2f), new Vector3(w, h, d), s_Skyline);
                    // Dachaufbau und kleines rotes Warnlicht.
                    if (rng.NextDouble() < 0.6)
                    {
                        float rw = w * R(0.3f, 0.6f), rh = R(2f, 6f);
                        Deco(g, $"Hochhaus_{n}_Dach", pos + Vector3.up * (h + rh / 2f), new Vector3(rw, rh, rw), s_ConcreteDark);
                        Deco(g, $"Hochhaus_{n}_Warnlicht", pos + Vector3.up * (h + rh + 0.3f), new Vector3(0.6f, 0.6f, 0.6f), s_TeamRedGlow);
                    }
                }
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
