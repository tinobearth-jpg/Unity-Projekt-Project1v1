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
    /// Grafik: echte PBR-Foto-Texturen, Kisten- und Fass-Modelle und ein HDR-Himmel von Poly Haven (CC0, liegen in
    /// Assets/_Project/Art/Arena). Alle Blöcke haben Welt-UVs (nichts gestreckt). Sonne steht wie im Himmelsfoto,
    /// Umgebungslicht vom Himmel, Reflection Probes, Lichtproben, Wandlampen, Hochhäuser rundherum, Post-Processing.
    /// Für noch besseres Licht (Streulicht wie in CS2): Project1v1 > 1v1-Arena: Licht backen (hohe Qualität).
    /// </summary>
    public static class ArenaMapBuilder
    {
        private const string Root = "Assets/_Project";
        public const string ScenePath = Root + "/Scenes/Arena1v1.unity";
        private const string MaterialFolder = Root + "/Materials/Arena";
        private const string ArtFolder = Root + "/Art/Arena";
        private const string CrateModelPath = ArtFolder + "/Models/wooden_crate_02/wooden_crate_02.fbx";
        private const string BarrelModelPath = ArtFolder + "/Models/barrel_03/barrel_03.fbx";
        private const string SkyHdriPath = ArtFolder + "/Sky/kloofendal_48d_partly_cloudy_puresky_2k.hdr";

        // Sonnenstand im Himmelsbild (HDRI): Höhe über dem Horizont und Richtung. Das Sonnenlicht wird danach ausgerichtet.
        private const float SunElevation = 47.9f;
        private const float SunAzimuth = -34.2f; // atan2(z, x) in Grad, passend zur Panorama-Abbildung von Unity

        private const float HalfX = 26f;   // Map ist 52 m breit ...
        private const float HalfZ = 44f;   // ... und 88 m lang
        private const float OuterWallHeight = 10f;

        // Materialien
        private static Material s_Floor, s_Concrete, s_ConcreteDark, s_WallrunWall, s_Ramp, s_Crate, s_Metal,
                                s_Cap, s_Neon, s_CenterLine, s_TeamBlue, s_TeamRed, s_TeamBlueGlow, s_TeamRedGlow,
                                s_TeamBlueFloor, s_TeamRedFloor, s_Skyline, s_Lamp, s_OuterGround,
                                s_Stone, s_CrateModel, s_BarrelModel;

        // Würfel-Meshes mit Welt-UVs (Textur wiederholt sich je Meter gleich, egal wie groß ein Block ist).
        private static readonly Dictionary<Vector3, Mesh> s_MeshCache = new Dictionary<Vector3, Mesh>();
        private static Mesh s_MeshContainer;
        private const string MeshAssetPath = MaterialFolder + "/Arena_Meshes.asset";

        private static GameObject s_South, s_North, s_Center;

        /// <summary>Name eines Objekts, das nur die aktuelle Version der Arena hat (alte Szenen haben es nicht).</summary>
        private const string VersionMarker = "Reflection_Probes";

        [MenuItem("Project1v1/1v1-Arena erstellen")]
        public static void Build()
        {
            if (!BuildScene()) return;

            if (EditorUtility.DisplayDialog("Arena fertig",
                    "Die Arena ist erstellt.\n\nJetzt noch das Licht in hoher Qualität backen? (Streulicht und weiche Schatten " +
                    "wie in CS2. Dauert ein paar Minuten, den Fortschritt siehst du unten rechts.)",
                    "Ja, Licht backen", "Später"))
                BakeHighQuality();
        }

        /// <summary>Baut die Szene. Fehler werden als Fenster angezeigt statt still in der Konsole zu landen.</summary>
        private static bool BuildScene()
        {
            try
            {
                return BuildSceneInternal();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Fehler beim Erstellen der Arena",
                    "Die Arena konnte nicht erstellt werden:\n\n" + e.Message +
                    "\n\nBitte einen Screenshot der Konsole (rote Zeile anklicken) an Claude schicken.", "OK");
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static bool BuildSceneInternal()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Arena existiert schon",
                    "Die Szene Arena1v1 wird neu erstellt (Änderungen daran gehen verloren). Fortfahren?",
                    "Ja, neu erstellen", "Abbrechen"))
                return false;

            Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerTestSceneBuilder.PrefabPath);
            if (playerPrefab == null) playerPrefab = MultiplayerTestSceneBuilder.BuildPlayerPrefab();

            EditorUtility.DisplayProgressBar("1v1-Arena", "Texturen und Modelle vorbereiten ...", 0.1f);
            PrepareModel(CrateModelPath);
            PrepareModel(BarrelModelPath);
            CreateMaterials();
            CreateMeshContainer();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            EditorUtility.DisplayProgressBar("1v1-Arena", "Map bauen ...", 0.5f);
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
            BuildLightProbes(map);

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

            EditorUtility.DisplayProgressBar("1v1-Arena", "Himmelslicht und Spiegelungen berechnen ...", 0.85f);
            // "Generate Lighting" ohne Lightmaps: berechnet nur Umgebungslicht vom Himmel und die Spiegelung
            // (Reflection Probe). Dauert nur ein paar Sekunden.
            if (Lightmapping.Bake())
                EditorSceneManager.SaveScene(scene, ScenePath);
            else
                Debug.LogWarning("[Project1v1] Licht konnte nicht berechnet werden. Window > Rendering > Lighting > 'Generate Lighting' klicken.");

            AddToBuildSettings();

            Debug.Log("[Project1v1] 1v1-Arena erstellt: " + ScenePath + ". Play drücken und 'Host starten' klicken.");
            return true;
        }

        // ---------------- Licht, Kamera, Nachbearbeitung ----------------

        private static void SetupLightingAndCamera()
        {
            // Sonne: genau aus der Richtung, in der sie im Himmelsbild steht.
            float el = SunElevation * Mathf.Deg2Rad, az = SunAzimuth * Mathf.Deg2Rad;
            var towardSun = new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az));
            Light sun = null;
            var sunGo = GameObject.Find("Directional Light");
            if (sunGo != null)
            {
                sunGo.name = "Sonne";
                sun = sunGo.GetComponent<Light>();
                sunGo.transform.rotation = Quaternion.LookRotation(-towardSun, Vector3.up);
                sun.color = new Color(1f, 0.93f, 0.82f);
                sun.intensity = 2.1f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 1f;
                sun.shadowBias = 0.05f;
                sun.shadowNormalBias = 0.4f;
                // Gemischt: Schatten bleiben in Echtzeit, beim Backen kommt das Streulicht (Bounce) dazu.
                sun.lightmapBakeType = LightmapBakeType.Mixed;
            }

            // Himmel: echtes HDR-Foto (Poly Haven, CC0). Fehlt es, prozeduraler Himmel.
            var sky = CreateSkyMaterial();
            RenderSettings.skybox = sky;
            if (sun != null) RenderSettings.sun = sun;

            // Umgebungslicht und Spiegelungen kommen vom Himmel (wird unten per "Generate Lighting" berechnet).
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;

            // Leichter Dunst in der Ferne: Häuser draußen verschwimmen, die Arena bleibt klar.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.78f, 0.86f);
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 300f;

            // Lichteinstellungen: keine Lightmaps (schnell), nur Umgebung + Reflection Probe.
            var lighting = GetOrCreateLightingSettings();
            lighting.bakedGI = false;
            lighting.realtimeGI = false;
            lighting.autoGenerate = false;
            EditorUtility.SetDirty(lighting);
            Lightmapping.lightingSettings = lighting;

            // Spiegelungen: eine große Probe für die ganze Arena, dazu genauere für beide Hälften und die Mitte.
            var probes = new GameObject("Reflection_Probes");
            AddReflectionProbe(probes, "Probe_Gesamt", new Vector3(0f, 4f, 0f), new Vector3(HalfX * 2f + 2f, 24f, HalfZ * 2f + 2f), 0);
            AddReflectionProbe(probes, "Probe_Sued", new Vector3(0f, 2.5f, -26f), new Vector3(HalfX * 2f, 12f, 36f), 1);
            AddReflectionProbe(probes, "Probe_Nord", new Vector3(0f, 2.5f, 26f), new Vector3(HalfX * 2f, 12f, 36f), 1);
            AddReflectionProbe(probes, "Probe_Mitte", new Vector3(0f, 2f, 0f), new Vector3(HalfX * 2f, 10f, 16f), 2);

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
            color.postExposure.Override(0.2f);
            color.contrast.Override(14f);
            color.saturation.Override(6f);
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

        private static LightingSettings GetOrCreateLightingSettings()
        {
            string lightingPath = MaterialFolder + "/Arena_Licht.lighting";
            var lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(lightingPath);
            if (lighting == null)
            {
                Directory.CreateDirectory(MaterialFolder);
                lighting = new LightingSettings { name = "Arena_Licht" };
                AssetDatabase.CreateAsset(lighting, lightingPath);
            }
            return lighting;
        }

        private static void AddReflectionProbe(GameObject parent, string name, Vector3 pos, Vector3 size, int importance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform);
            go.transform.position = pos;
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Baked;
            probe.size = size;
            probe.boxProjection = true;
            probe.resolution = 256;
            probe.importance = importance;
            probe.blendDistance = 2f;
        }

        /// <summary>
        /// Lichtproben-Gitter: Spieler, Waffen und Modelle bekommen damit das gebackene Streulicht ab.
        /// </summary>
        private static void BuildLightProbes(GameObject parent)
        {
            var go = new GameObject("Light_Probes");
            go.transform.SetParent(parent.transform);
            var positions = new List<Vector3>();
            for (float x = -HalfX + 2f; x <= HalfX - 1.99f; x += 4f)
            for (float z = -HalfZ + 2f; z <= HalfZ - 1.99f; z += 4f)
            foreach (float y in new[] { 0.6f, 2.2f, 5f, 9f })
                positions.Add(new Vector3(x, y, z));
            go.AddComponent<LightProbeGroup>().probePositions = positions.ToArray();
        }

        /// <summary>
        /// Gebackenes Licht in hoher Qualität (Streulicht zwischen den Wänden, weiche Verdeckung in Ecken).
        /// Wie in CS2. Dauert je nach Grafikkarte ein paar Minuten, läuft im Hintergrund.
        /// Menü: Project1v1 > 1v1-Arena: Licht backen (hohe Qualität)
        /// </summary>
        [MenuItem("Project1v1/1v1-Arena: Licht backen (hohe Qualität)")]
        public static void BakeHighQuality()
        {
            if (File.Exists(ScenePath) && EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            // Alte Arena (oder gar keine)? Dann zuerst neu bauen, sonst fehlen Texturen, Himmel und Lichteinstellungen.
            if (!File.Exists(ScenePath) || GameObject.Find(VersionMarker) == null)
            {
                if (!EditorUtility.DisplayDialog("Arena ist veraltet",
                        "Die geöffnete Arena ist noch die alte Version. Sie wird jetzt neu erstellt, danach wird das Licht gebacken.",
                        "OK", "Abbrechen"))
                    return;
                if (!BuildScene()) return;
            }

            if (!Lightmapping.TryGetLightingSettings(out var lighting) || lighting == null)
            {
                lighting = GetOrCreateLightingSettings();
                Lightmapping.lightingSettings = lighting;
            }
            lighting.bakedGI = true;
            lighting.realtimeGI = false;
            lighting.mixedBakeMode = MixedLightingMode.IndirectOnly;
            lighting.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            lighting.lightmapResolution = 6f;       // Texel pro Meter
            lighting.lightmapPadding = 4;
            lighting.lightmapMaxSize = 2048;
            lighting.lightmapCompression = LightmapCompression.HighQuality;
            lighting.directionalityMode = LightmapsMode.CombinedDirectional;
            lighting.ao = true;
            lighting.aoMaxDistance = 1.5f;
            lighting.aoExponentIndirect = 1.2f;
            lighting.directSampleCount = 32;
            lighting.indirectSampleCount = 256;
            lighting.environmentSampleCount = 256;
            lighting.maxBounces = 3;
            lighting.filteringMode = LightingSettings.FilterMode.Auto;
            EditorUtility.SetDirty(lighting);

            Lightmapping.bakeCompleted -= OnBakeCompleted;
            Lightmapping.bakeCompleted += OnBakeCompleted;
            if (!Lightmapping.BakeAsync())
                Debug.LogWarning("[Project1v1] Backen konnte nicht starten.");
            else
                Debug.Log("[Project1v1] Licht wird gebacken (unten rechts siehst du den Fortschritt).");
        }

        private static void OnBakeCompleted()
        {
            Lightmapping.bakeCompleted -= OnBakeCompleted;
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path == ScenePath) EditorSceneManager.SaveScene(scene);
            Debug.Log("[Project1v1] Licht fertig gebacken und Szene gespeichert.");
        }

        private static Material CreateSkyMaterial()
        {
            string skyPath = MaterialFolder + "/Arena_Himmel.mat";
            AssetDatabase.DeleteAsset(skyPath);

            var hdrImporter = AssetImporter.GetAtPath(SkyHdriPath) as TextureImporter;
            if (hdrImporter != null)
            {
                if (hdrImporter.mipmapEnabled || hdrImporter.wrapModeV != TextureWrapMode.Clamp)
                {
                    hdrImporter.textureShape = TextureImporterShape.Texture2D;
                    hdrImporter.mipmapEnabled = false;          // sonst sieht man eine Naht im Himmel
                    hdrImporter.wrapModeU = TextureWrapMode.Repeat;
                    hdrImporter.wrapModeV = TextureWrapMode.Clamp;
                    hdrImporter.maxTextureSize = 4096;
                    hdrImporter.SaveAndReimport();
                }
                var hdr = AssetDatabase.LoadAssetAtPath<Texture2D>(SkyHdriPath);
                var pano = new Material(Shader.Find("Skybox/Panoramic"));
                pano.SetTexture("_MainTex", hdr);
                pano.SetFloat("_Mapping", 1f);       // Breiten-/Längengrad (360-Grad-Foto)
                pano.SetFloat("_ImageType", 0f);     // 360 Grad
                pano.SetFloat("_Rotation", 0f);
                pano.SetFloat("_Exposure", 1f);
                pano.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
                pano.DisableKeyword("_MAPPING_6_FRAMES_LAYOUT");
                AssetDatabase.CreateAsset(pano, skyPath);
                return pano;
            }

            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunDisk", 2f);
            sky.DisableKeyword("_SUNDISK_NONE");
            sky.DisableKeyword("_SUNDISK_SIMPLE");
            sky.EnableKeyword("_SUNDISK_HIGH_QUALITY");
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 0.85f);
            sky.SetColor("_SkyTint", new Color(0.46f, 0.55f, 0.7f));
            sky.SetFloat("_Exposure", 1.25f);
            AssetDatabase.CreateAsset(sky, skyPath);
            return sky;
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
            MBox("Spawn_Schild", new Vector3(0f, 2f, -30f), new Vector3(10f, 4f, 1f), s_Stone);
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
            MCrate("Wand_Kiste", new Vector3(-24f, 1f, -2f), new Vector3(2.5f, 2f, 2.5f));
        }

        /// <summary>Rechte Seite: Hochplattform mit Tunnel, Treppenrampe vom Spawn, lange Slide-Rampe zur Mitte.</summary>
        private static void BuildRightLane()
        {
            const float x = 18.5f, top = 3.5f;
            // Plattform aus drei Teilen, damit quer ein Duck-Tunnel (1,4 m hoch) durchgeht.
            MBox("Hochplattform_Hinten", new Vector3(x, top / 2f, -27.25f), new Vector3(9f, top, 3.5f), s_Stone);
            MBox("Hochplattform_Vorne", new Vector3(x, top / 2f, -20.75f), new Vector3(9f, top, 3.5f), s_Stone);
            MBox("Hochplattform_Tunneldecke", new Vector3(x, 1.4f + (top - 1.4f) / 2f, -24f), new Vector3(9f, top - 1.4f, 3f), s_Stone);
            MDeco("Tunnel_Licht", new Vector3(x, 1.38f, -24f), new Vector3(8.6f, 0.04f, 0.2f), s_Neon, s_Neon);
            MDeco("Hochplattform_Kante", new Vector3(x, top - 0.1f, -24f), new Vector3(9.04f, 0.15f, 10.04f), s_TeamBlueGlow, s_TeamRedGlow);

            // Hoch vom Spawn (ca. 24 Grad) und lange, flache Abfahrt Richtung Mitte (zum Sliden, ca. 12 Grad).
            MRamp("Hochplattform_Aufgang", new Vector3(x, 0f, -37f), Vector3.forward, 8f, top, 5f);
            MRamp("Slide_Rampe", new Vector3(x, 0f, -3f), Vector3.back, 16f, top, 8f);

            // Deckung oben: Geländer zur Mitte hin und eine Kiste.
            MBox("Hochplattform_Gelaender", new Vector3(14.3f, top + 0.6f, -24f), new Vector3(0.6f, 1.2f, 6f), s_Metal);
            MCrate("Hochplattform_Kiste", new Vector3(21.5f, top + 0.75f, -27.5f), new Vector3(1.5f, 1.5f, 1.5f));
        }

        /// <summary>Mitte: Block mit Rampen von beiden Seiten, Duck-Tunnel quer durch, Deckung oben.</summary>
        private static void BuildCenter()
        {
            const float top = 2.5f;
            MBox("Mittelblock", new Vector3(0f, top / 2f, -3.25f), new Vector3(10f, top, 3.5f), s_Stone);
            MDeco("Mittelblock_Kante", new Vector3(0f, top - 0.1f, -3.25f), new Vector3(10.04f, 0.15f, 3.54f), s_TeamBlueGlow, s_TeamRedGlow);
            Box(s_Center, "Mittelblock_Tunneldecke", new Vector3(0f, 1.4f + (top - 1.4f) / 2f, 0f), new Vector3(10f, top - 1.4f, 3f), s_Stone);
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
            MCrate("Kiste_Gross", new Vector3(-8f, 1f, -12f), new Vector3(2f, 2f, 2f));
            MCrate("Kiste_Klein", new Vector3(-9.6f, 0.6f, -10.4f), new Vector3(1.2f, 1.2f, 1.2f));

            // Fässer (Modell von Poly Haven) als kleine Deckung und Deko.
            MBarrel("Fass_Spawn_1", new Vector3(12.6f, 0f, -36.5f));
            MBarrel("Fass_Spawn_2", new Vector3(13.4f, 0f, -35.6f));
            MBarrel("Fass_Korridor", new Vector3(-23.6f, 0f, -9.5f));
            MBarrel("Fass_Mitte", new Vector3(4.3f, 0f, -14.2f));
            MBarrel("Fass_Plattform", new Vector3(13.2f, 0f, -31.5f));

            // Niedrige Deckungen (zum Ducken oder Drüberspringen).
            MBox("Deckung_Rechts", new Vector3(8f, 0.75f, -11f), new Vector3(3f, 1.5f, 1.5f), s_Concrete);
            Cap("Deckung_Rechts", new Vector3(8f, 0.75f, -11f), new Vector3(3f, 1.5f, 1.5f));
            MBox("Deckung_Vor_Spawn", new Vector3(4f, 0.75f, -23f), new Vector3(2.5f, 1.5f, 1.5f), s_Concrete);
            Cap("Deckung_Vor_Spawn", new Vector3(4f, 0.75f, -23f), new Vector3(2.5f, 1.5f, 1.5f));
        }

        // ---------------- Bausteine (gespiegelt) ----------------
        // Alles mit "M" wird zweimal gebaut: einmal im Süden und einmal um die Mitte gedreht im Norden.

        private static Vector3 Mirror(Vector3 p) => new Vector3(-p.x, p.y, -p.z);

        private static (GameObject south, GameObject north) MBox(string name, Vector3 center, Vector3 size, Material south, Material north = null)
        {
            return (Box(s_South, name + "_S", center, size, south),
                    Box(s_North, name + "_N", Mirror(center), size, north ?? south));
        }

        /// <summary>Kiste: Kollision ist ein Block, sichtbar ist das Holzkisten-Modell (falls vorhanden).</summary>
        private static void MCrate(string name, Vector3 center, Vector3 size)
        {
            var (south, north) = MBox(name, center, size, s_Crate);
            ReplaceWithModel(south, CrateModelPath, s_CrateModel, new Vector3(0f, (name.Length % 4) * 90f, 0f));
            ReplaceWithModel(north, CrateModelPath, s_CrateModel, new Vector3(0f, ((name.Length + 1) % 4) * 90f, 0f));
        }

        /// <summary>Fass (ca. 0,6 m breit, 0,9 m hoch) mit Block-Kollision.</summary>
        private static void MBarrel(string name, Vector3 groundPos)
        {
            var size = new Vector3(0.62f, 0.9f, 0.62f);
            var center = groundPos + Vector3.up * (size.y / 2f);
            var (south, north) = MBox(name, center, size, s_Metal);
            ReplaceWithModel(south, BarrelModelPath, s_BarrelModel, new Vector3(0f, 25f, 0f));
            ReplaceWithModel(north, BarrelModelPath, s_BarrelModel, new Vector3(0f, 205f, 0f));
        }

        /// <summary>
        /// Blendet den Block aus (Kollision bleibt) und setzt das Modell genau in seine Größe.
        /// Fehlt das Modell, bleibt einfach der Block sichtbar.
        /// </summary>
        private static void ReplaceWithModel(GameObject box, string modelPath, Material mat, Vector3 euler)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (prefab == null || mat == null) return;

            var model = (GameObject)Object.Instantiate(prefab);
            model.name = "Modell";
            foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            // Hülle: nicht gedreht, wird auf die Blockgröße skaliert. Das Modell darin darf gedreht sein.
            var pivot = new GameObject(box.name + "_Modell");
            model.transform.SetParent(pivot.transform, false);
            model.transform.localRotation = Quaternion.Euler(euler);
            var bounds = ModelBounds(model);
            // Liegt das Fass auf der Seite (Y nicht die längste Achse), aufrichten.
            if (modelPath == BarrelModelPath && bounds.size.y < Mathf.Max(bounds.size.x, bounds.size.z) * 0.9f)
            {
                model.transform.localRotation = Quaternion.Euler(-90f, euler.y, 0f);
                bounds = ModelBounds(model);
            }
            // Modell in die Mitte der Hülle schieben, dann Hülle auf Blockgröße bringen.
            model.transform.localPosition -= bounds.center;
            Vector3 target = box.transform.localScale;
            pivot.transform.localScale = new Vector3(target.x / Mathf.Max(bounds.size.x, 0.001f),
                                                     target.y / Mathf.Max(bounds.size.y, 0.001f),
                                                     target.z / Mathf.Max(bounds.size.z, 0.001f));
            pivot.transform.position = box.transform.position;
            model = pivot;

            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
            foreach (var t in model.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            model.transform.SetParent(box.transform.parent, true);
            box.GetComponent<MeshRenderer>().enabled = false;
        }

        private static Bounds ModelBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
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
            var renderer = box.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveGI = ReceiveGI.LightProbes; // Streifen, Häuser usw. brauchen keinen Platz in den Lightmaps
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
            // Echte PBR-Texturen (Foto-Scans, CC0) von Poly Haven, liegen unter Assets/_Project/Art/Arena.
            var paving = LoadPbr("precast_stone_paving");
            var plaster = LoadPbr("plaster_grey_04");
            var sandstone = LoadPbr("large_sandstone_blocks_01");
            var concrete = LoadPbr("concrete_floor_worn_001");
            var corrugated = LoadPbr("corrugated_iron_03");
            var tread = LoadPbr("metal_plate");
            var rusty = LoadPbr("rusty_metal_02");
            var crate = LoadPbr("wooden_crate_02", CrateModelPath);
            var barrel = LoadPbr("barrel_03", BarrelModelPath);

            // Zahlen = Größe der Textur in Metern (aus den Angaben von Poly Haven), damit alles maßstabsgetreu ist.
            s_Floor = GetMaterial("Arena_Boden", new Color(1f, 0.96f, 0.9f), 1f, paving, 2.24f);
            s_Concrete = GetMaterial("Arena_Beton", new Color(0.98f, 0.9f, 0.78f), 0.9f, plaster, 1.5f);
            s_Stone = GetMaterial("Arena_Sandstein", new Color(1f, 0.95f, 0.86f), 0.9f, sandstone, 3f);
            s_ConcreteDark = GetMaterial("Arena_Beton_Dunkel", new Color(0.62f, 0.6f, 0.58f), 1f, concrete, 3f);
            s_WallrunWall = GetMaterial("Arena_Wallrun_Wand", new Color(0.62f, 0.74f, 0.9f), 1f, corrugated, 2f);
            s_Ramp = GetMaterial("Arena_Rampe", new Color(1f, 0.78f, 0.55f), 1f, tread, 1f);
            s_Metal = GetMaterial("Arena_Metall", new Color(0.55f, 0.56f, 0.58f), 1f, rusty, 1f);
            s_Crate = GetMaterial("Arena_Kiste", Color.white, 1f, crate, 1.5f);
            s_CrateModel = GetMaterial("Arena_Kiste_Modell", Color.white, 1f, crate, 0f);
            s_BarrelModel = GetMaterial("Arena_Fass_Modell", Color.white, 1f, barrel, 0f);
            s_Cap = GetMaterial("Arena_Leiste_Gelb", new Color(1f, 0.8f, 0.15f), 0.4f, null, 0f, emission: new Color(1f, 0.75f, 0.1f) * 0.6f);
            s_Neon = GetMaterial("Arena_Neon_Cyan", new Color(0.3f, 0.95f, 1f), 0.5f, null, 0f, emission: new Color(0.2f, 0.9f, 1f) * 3f);
            s_CenterLine = GetMaterial("Arena_Mittellinie", Color.white, 0.5f, null, 0f, emission: Color.white * 1.2f);
            s_TeamBlue = GetMaterial("Arena_Team_Blau", new Color(0.45f, 0.6f, 1f), 0.9f, plaster, 1.5f);
            s_TeamRed = GetMaterial("Arena_Team_Rot", new Color(1f, 0.5f, 0.42f), 0.9f, plaster, 1.5f);
            s_TeamBlueGlow = GetMaterial("Arena_Team_Blau_Leuchten", new Color(0.3f, 0.55f, 1f), 0.5f, null, 0f, emission: new Color(0.2f, 0.45f, 1f) * 3f);
            s_TeamRedGlow = GetMaterial("Arena_Team_Rot_Leuchten", new Color(1f, 0.35f, 0.3f), 0.5f, null, 0f, emission: new Color(1f, 0.25f, 0.2f) * 3f);
            s_TeamBlueFloor = GetMaterial("Arena_Team_Blau_Boden", new Color(0.62f, 0.72f, 1f), 1f, paving, 2.24f);
            s_TeamRedFloor = GetMaterial("Arena_Team_Rot_Boden", new Color(1f, 0.7f, 0.64f), 1f, paving, 2.24f);
            s_Skyline = GetMaterial("Arena_Hochhaus", new Color(0.85f, 0.82f, 0.78f), 0.8f, plaster, 8f);
            s_Lamp = GetMaterial("Arena_Lampe", new Color(1f, 0.95f, 0.85f), 0.5f, null, 0f, emission: new Color(1f, 0.9f, 0.75f) * 4f);
            s_OuterGround = GetMaterial("Arena_Aussenboden", new Color(0.8f, 0.76f, 0.7f), 1f, concrete, 6f);
            AssetDatabase.SaveAssets();
        }

        private struct Pbr
        {
            public Texture2D albedo, normal, mask;
        }

        /// <summary>
        /// Lädt Farbe, Normal Map und Maske (R = Metall, G = Verdeckung/AO, A = Glätte) eines Materials
        /// und stellt die Import-Einstellungen richtig ein. Ohne Dateien: null (dann einfarbig).
        /// </summary>
        private static Pbr? LoadPbr(string name, string modelPath = null)
        {
            string dir = modelPath != null ? Path.GetDirectoryName(modelPath).Replace('\\', '/') : $"{ArtFolder}/Textures/{name}";
            string basePath = $"{dir}/{name}";
            var albedo = PrepareTexture(basePath + "_albedo.jpg", TextureImporterType.Default, true);
            if (albedo == null) return null;
            return new Pbr
            {
                albedo = albedo,
                normal = PrepareTexture(basePath + "_normal.jpg", TextureImporterType.NormalMap, false),
                mask = PrepareTexture(basePath + "_mask.png", TextureImporterType.Default, false),
            };
        }

        private static Texture2D PrepareTexture(string path, TextureImporterType type, bool sRGB)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return null;
            if (importer.textureType != type || importer.sRGBTexture != sRGB || importer.anisoLevel != 8 ||
                importer.wrapMode != TextureWrapMode.Repeat)
            {
                importer.textureType = type;
                importer.sRGBTexture = sRGB;
                importer.anisoLevel = 8;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <param name="tileMeters">Wie viele Meter eine Texturkachel abdeckt. 0 = Modell-UVs (keine Welt-UVs).</param>
        private static Material GetMaterial(string name, Color color, float smoothness, Pbr? textures,
                                            float tileMeters, float metallic = 0f, Color? emission = null)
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
            float repeats = tileMeters > 0f ? 1f / tileMeters : 1f;
            mat.mainTexture = textures?.albedo;
            mat.mainTextureScale = new Vector2(repeats, repeats);

            // Normal Map
            var normal = textures?.normal;
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1f);
            SetKeyword(mat, "_NORMALMAP", normal != null);

            // Maske: Metall (R), Verdeckung (G), Glätte (A). _Smoothness skaliert dann die Glätte aus der Maske.
            var mask = textures?.mask;
            mat.SetTexture("_MetallicGlossMap", mask);
            mat.SetTexture("_OcclusionMap", mask);
            mat.SetFloat("_OcclusionStrength", 1f);
            SetKeyword(mat, "_METALLICSPECGLOSSMAP", mask != null);
            SetKeyword(mat, "_OCCLUSIONMAP", mask != null);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);

            if (emission.HasValue)
            {
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else
            {
                mat.SetColor("_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            SetKeyword(mat, "_EMISSION", emission.HasValue);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void SetKeyword(Material mat, string keyword, bool on)
        {
            if (on) mat.EnableKeyword(keyword);
            else mat.DisableKeyword(keyword);
        }

        /// <summary>FBX-Modelle: keine eigenen Materialien, Lightmap-UVs erzeugen (für gebackenes Licht).</summary>
        private static void PrepareModel(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            if (importer.materialImportMode != ModelImporterMaterialImportMode.None || !importer.generateSecondaryUV)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.generateSecondaryUV = true;
                importer.importAnimation = false;
                importer.SaveAndReimport();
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
            Unwrapping.GenerateSecondaryUVSet(mesh); // Lightmap-UVs für gebackenes Licht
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
