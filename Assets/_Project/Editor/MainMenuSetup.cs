using System.Linq;
using Project1v1.Network;
using Project1v1.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Project1v1.EditorTools
{
    /// <summary>
    /// Hauptmenü und Spielername:
    ///  - Fügt dem Spieler-Prefab automatisch "Player Identity" (Name übers Netz) hinzu.
    ///  - Menü Project1v1 > Hauptmenü in offene Szene einbauen: legt das Menü an, falls es fehlt.
    /// </summary>
    [InitializeOnLoad]
    public static class MainMenuSetup
    {
        static MainMenuSetup()
        {
            EditorApplication.delayCall += () => AddIdentityToPrefab(false);
        }

        private static void AddIdentityToPrefab(bool verbose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            string path = MultiplayerTestSceneBuilder.PrefabPath;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || prefab.GetComponent<PlayerIdentity>() != null)
            {
                if (verbose && prefab != null) Debug.Log("[Project1v1] Spieler-Prefab hat schon 'Player Identity'.");
                return;
            }

            var contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                contents.AddComponent<PlayerIdentity>();
                PrefabUtility.SaveAsPrefabAsset(contents, path);
                Debug.Log("[Project1v1] Spieler-Prefab: 'Player Identity' (Spielername) hinzugefügt.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        [MenuItem("Project1v1/Hauptmenü in offene Szene einbauen")]
        public static void AddMenuToOpenScene()
        {
            AddIdentityToPrefab(true);

            var existing = Object.FindObjectsByType<ConnectionMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            ConnectionMenu menu = existing.FirstOrDefault();
            if (menu == null)
            {
                menu = new GameObject("ConnectionMenu").AddComponent<ConnectionMenu>();
                Undo.RegisterCreatedObjectUndo(menu.gameObject, "Hauptmenü einbauen");
            }

            if (menu.spawnPoints == null || menu.spawnPoints.Length < 2 || menu.spawnPoints.Any(t => t == null))
            {
                var host = GameObject.Find("Spawn_Host");
                var client = GameObject.Find("Spawn_Client");
                if (host != null && client != null)
                    menu.spawnPoints = new[] { host.transform, client.transform };
                else
                    Debug.LogWarning("[Project1v1] Keine Spawnpunkte 'Spawn_Host' und 'Spawn_Client' gefunden. Bitte am ConnectionMenu von Hand eintragen.");
            }

            if (Object.FindFirstObjectByType<Unity.Netcode.NetworkManager>() == null)
                Debug.LogWarning("[Project1v1] In dieser Szene fehlt ein NetworkManager. Am einfachsten eine Szene mit den Project1v1-Buildern erstellen.");

            EditorUtility.SetDirty(menu);
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
            Selection.activeObject = menu.gameObject;
            Debug.Log("[Project1v1] Hauptmenü ist in der Szene. Speichern (Strg+S) und Play drücken.");
        }
    }
}
