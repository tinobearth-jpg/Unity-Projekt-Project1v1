using System.IO;
using System.Linq;
using Project1v1.Network;
using Project1v1.Player;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Project1v1.EditorTools
{
    /// <summary>
    /// Baut per Klick die Multiplayer-Testszene und den Spieler-Prefab.
    /// Menü: Project1v1 > Multiplayer-Testszene erstellen
    /// </summary>
    public static class MultiplayerTestSceneBuilder
    {
        private const string Root = "Assets/_Project";
        internal const string PrefabPath = Root + "/Prefabs/NetworkPlayer.prefab";
        private const string ScenePath = Root + "/Scenes/MultiplayerTest.unity";

        [MenuItem("Project1v1/Multiplayer-Testszene erstellen")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Testszene existiert schon",
                    "Die Szene und der Spieler-Prefab werden neu erstellt (Änderungen daran gehen verloren). Fortfahren?",
                    "Ja, neu erstellen", "Abbrechen"))
                return;

            Directory.CreateDirectory(Root + "/Prefabs");
            Directory.CreateDirectory(Root + "/Scenes");
            AssetDatabase.Refresh();

            var playerPrefab = BuildPlayerPrefab();
            BuildScene(playerPrefab);

            Debug.Log("[Project1v1] Testszene erstellt: " + ScenePath + ". Jetzt Play drücken und 'Host starten' klicken.");
        }

        internal static GameObject BuildPlayerPrefab()
        {
            var root = new GameObject("NetworkPlayer");

            var cc = root.AddComponent<CharacterController>();
            cc.height = 2f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 1f, 0f);

            // Körper (nur Optik, Kollision macht der CharacterController)
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 1f, 0f);
            body.transform.localScale = new Vector3(0.8f, 1f, 0.8f);

            // "Visier": zeigt, wohin der Spieler schaut
            var visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "Visor";
            Object.DestroyImmediate(visor.GetComponent<Collider>());
            visor.transform.SetParent(root.transform, false);
            visor.transform.localPosition = new Vector3(0f, 1.55f, 0.33f);
            visor.transform.localScale = new Vector3(0.5f, 0.15f, 0.15f);

            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 1.6f, 0f);

            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<ClientNetworkTransform>();
            // Für eine Figur, die nur um die Hochachse dreht, reicht Y-Rotation; keine Skalierung.
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;

            var player = root.AddComponent<NetworkPlayer>();
            player.settingsVersion = NetworkPlayer.CurrentSettingsVersion;
            root.AddComponent<Project1v1.Weapons.PlayerCombat>();
            root.AddComponent<PlayerIdentity>();
            player.cameraPivot = pivot.transform;
            player.colorRenderers = new Renderer[] { body.GetComponent<Renderer>() };

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            // Neu importieren, damit Netcode die GlobalObjectIdHash des Prefabs berechnet.
            AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            EditorUtility.SetDirty(prefab);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        private static void BuildScene(GameObject playerPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Kamera als Übersicht, bis der eigene Spieler erscheint
            var cam = Camera.main;
            if (cam != null)
                cam.transform.SetPositionAndRotation(new Vector3(0f, 18f, -22f), Quaternion.Euler(38f, 0f, 0f));

            // Arena: Boden, Wände, ein paar Deckungen
            var arena = new GameObject("Arena");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(arena.transform);
            ground.transform.localScale = new Vector3(4f, 1f, 4f); // 40 x 40 m

            CreateBox(arena, "Wall_N", new Vector3(0, 1.5f, 20), new Vector3(40, 3, 1));
            CreateBox(arena, "Wall_S", new Vector3(0, 1.5f, -20), new Vector3(40, 3, 1));
            CreateBox(arena, "Wall_E", new Vector3(20, 1.5f, 0), new Vector3(1, 3, 40));
            CreateBox(arena, "Wall_W", new Vector3(-20, 1.5f, 0), new Vector3(1, 3, 40));
            CreateBox(arena, "Cover_Center", new Vector3(0, 1f, 0), new Vector3(4, 2, 1));
            CreateBox(arena, "Cover_Left", new Vector3(-8, 0.75f, 4), new Vector3(2, 1.5f, 2));
            CreateBox(arena, "Cover_Right", new Vector3(8, 0.75f, -4), new Vector3(2, 1.5f, 2));
            CreateBox(arena, "Ramp", new Vector3(10, 0.5f, 10), new Vector3(4, 1, 6), Quaternion.Euler(-12f, 0f, 0f));

            // Spawnpunkte: 0 = Host, 1 = Client
            var spawnA = new GameObject("Spawn_Host").transform;
            spawnA.SetPositionAndRotation(new Vector3(0f, 0.1f, -15f), Quaternion.identity);
            var spawnB = new GameObject("Spawn_Client").transform;
            spawnB.SetPositionAndRotation(new Vector3(0f, 0.1f, 15f), Quaternion.Euler(0f, 180f, 0f));

            // NetworkManager + Unity Transport
            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            var transport = nmGo.AddComponent<UnityTransport>();
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = transport;
            nm.NetworkConfig.PlayerPrefab = playerPrefab;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.NetworkConfig.TickRate = 60;
            transport.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");

            // Menü für Host / Join
            var menu = new GameObject("ConnectionMenu").AddComponent<ConnectionMenu>();
            menu.spawnPoints = new[] { spawnA, spawnB };

            EditorSceneManager.SaveScene(scene, ScenePath);

            // Szene als erste in die Build-Liste setzen
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void CreateBox(GameObject parent, string name, Vector3 pos, Vector3 size, Quaternion? rot = null)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent.transform);
            box.transform.SetPositionAndRotation(pos, rot ?? Quaternion.identity);
            box.transform.localScale = size;
        }
    }
}
