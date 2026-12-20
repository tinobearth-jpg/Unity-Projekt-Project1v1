using Project1v1.Weapons;
using UnityEditor;
using UnityEngine;

namespace Project1v1.EditorTools
{
    /// <summary>
    /// Sorgt automatisch dafür, dass der Spieler-Prefab alle nötigen Komponenten hat
    /// (z. B. "Player Combat" für die Waffen). Läuft nach jedem Kompilieren einmal.
    /// Falls etwas schiefgeht: Menü Project1v1 > Spieler-Prefab aktualisieren.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayerPrefabUpdater
    {
        static PlayerPrefabUpdater()
        {
            EditorApplication.delayCall += () => UpdatePrefab(false);
        }

        [MenuItem("Project1v1/Spieler-Prefab aktualisieren")]
        public static void UpdateFromMenu() => UpdatePrefab(true);

        private static void UpdatePrefab(bool verbose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MultiplayerTestSceneBuilder.PrefabPath);
            if (prefab == null)
            {
                if (verbose) Debug.LogWarning("[Project1v1] Kein Spieler-Prefab gefunden. Erst 'Multiplayer-Testszene erstellen' ausführen.");
                return;
            }
            if (prefab.GetComponent<PlayerCombat>() != null)
            {
                if (verbose) Debug.Log("[Project1v1] Spieler-Prefab ist schon aktuell.");
                return;
            }

            var contents = PrefabUtility.LoadPrefabContents(MultiplayerTestSceneBuilder.PrefabPath);
            try
            {
                contents.AddComponent<PlayerCombat>();
                PrefabUtility.SaveAsPrefabAsset(contents, MultiplayerTestSceneBuilder.PrefabPath);
                Debug.Log("[Project1v1] Spieler-Prefab aktualisiert: Waffen-Komponente 'Player Combat' hinzugefügt.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }
}
