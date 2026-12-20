using UnityEngine;

namespace Project1v1.Network
{
    /// <summary>
    /// Findet die Spawnpunkte der Szene. Team 0 = Host (blau), Team 1 = Client bzw. Bot (rot).
    /// Zuerst aus dem ConnectionMenu (Liste "Spawn Points"), sonst über die Namen Spawn_Host / Spawn_Client.
    /// </summary>
    public static class SpawnPoints
    {
        private static readonly string[] Names = { "Spawn_Host", "Spawn_Client" };

        public static bool TryGet(int team, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            team = Mathf.Clamp(team, 0, 1);

            Transform t = null;
            var menu = Object.FindFirstObjectByType<ConnectionMenu>();
            if (menu != null && menu.spawnPoints != null && team < menu.spawnPoints.Length)
                t = menu.spawnPoints[team];
            if (t == null)
            {
                var go = GameObject.Find(Names[team]);
                if (go != null) t = go.transform;
            }
            if (t == null) return false;

            position = t.position;
            rotation = t.rotation;
            return true;
        }
    }
}
