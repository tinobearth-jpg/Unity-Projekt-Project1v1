using Project1v1.Player;
using Project1v1.Weapons;
using UnityEditor;
using UnityEngine;

namespace Project1v1.EditorTools
{
    /// <summary>
    /// Hält den Spieler-Prefab automatisch aktuell. Läuft nach jedem Kompilieren einmal:
    ///  - fügt "Player Combat" (Waffen) hinzu, falls es fehlt
    ///  - fügt das Messer zur Waffenliste hinzu, falls es fehlt
    ///  - hebt alte Einstellungen an (Version 2: Tempo-Grenzen +5 m/s)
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

            string path = MultiplayerTestSceneBuilder.PrefabPath;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                if (verbose) Debug.LogWarning("[Project1v1] Kein Spieler-Prefab gefunden. Erst 'Multiplayer-Testszene erstellen' ausführen.");
                return;
            }

            var existingCombat = prefab.GetComponent<PlayerCombat>();
            var existingPlayer = prefab.GetComponent<NetworkPlayer>();
            bool needsCombat = existingCombat == null;
            bool needsKnife = existingCombat != null && !existingCombat.weapons.Exists(w => w.kind == WeaponKind.Knife);
            bool needsSettings = existingPlayer != null && existingPlayer.settingsVersion < NetworkPlayer.CurrentSettingsVersion;
            if (!needsCombat && !needsKnife && !needsSettings)
            {
                if (verbose) Debug.Log("[Project1v1] Spieler-Prefab ist schon aktuell.");
                return;
            }

            var contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var combat = contents.GetComponent<PlayerCombat>();
                if (combat == null)
                {
                    combat = contents.AddComponent<PlayerCombat>();
                    Debug.Log("[Project1v1] Spieler-Prefab: Waffen-Komponente 'Player Combat' hinzugefügt.");
                }
                if (!combat.weapons.Exists(w => w.kind == WeaponKind.Knife))
                {
                    combat.weapons.Add(WeaponDefinition.DefaultKnife());
                    Debug.Log("[Project1v1] Spieler-Prefab: Messer hinzugefügt (Taste 3).");
                }

                var player = contents.GetComponent<NetworkPlayer>();
                if (player != null && player.settingsVersion < 2)
                {
                    // Version 2: Tempo-Grenzen um 5 m/s höher.
                    player.maxSpeed = Mathf.Max(player.maxSpeed, 21f);
                    player.bunnyhopMaxSpeed = Mathf.Max(player.bunnyhopMaxSpeed, 18f);
                    player.slideBoostMaxSpeed = Mathf.Max(player.slideBoostMaxSpeed, 18f);
                    player.settingsVersion = 2;
                    Debug.Log("[Project1v1] Spieler-Prefab: Tempo-Grenzen erhöht (max 21, Bunnyhop 18, Slide 18 m/s).");
                }

                PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }
}
