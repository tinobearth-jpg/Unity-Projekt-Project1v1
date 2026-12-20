using System.Collections.Generic;
using Project1v1.UI;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Project1v1.Player
{
    /// <summary>
    /// Spielername übers Netz. Jeder Spieler schickt beim Beitreten seinen Namen aus dem Hauptmenü.
    /// Andere Skripte (z. B. Rundenanzeige) holen ihn mit PlayerIdentity.NameOf(clientId).
    /// Über dem Gegner wird der Name angezeigt, wenn man ihn direkt sieht.
    /// </summary>
    public class PlayerIdentity : NetworkBehaviour
    {
        private static readonly Dictionary<ulong, PlayerIdentity> s_ByClient = new Dictionary<ulong, PlayerIdentity>();

        [Tooltip("Namen über dem Gegner anzeigen.")]
        public bool showNameTag = true;
        [Tooltip("Höhe des Namens über dem Boden (Meter).")]
        public float nameTagHeight = 2.35f;
        public float nameTagMaxDistance = 60f;

        private readonly NetworkVariable<FixedString64Bytes> m_Name = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private GUIStyle m_TagStyle;

        /// <summary>Angezeigter Name dieses Spielers.</summary>
        public string DisplayName
        {
            get
            {
                string n = m_Name.Value.ToString();
                return string.IsNullOrEmpty(n) ? FallbackName(OwnerClientId) : n;
            }
        }

        /// <summary>Name eines Spielers über seine Client-ID (z. B. aus NetworkManager.ConnectedClientsIds).</summary>
        public static string NameOf(ulong clientId)
        {
            return s_ByClient.TryGetValue(clientId, out var id) && id != null ? id.DisplayName : FallbackName(clientId);
        }

        private static string FallbackName(ulong clientId) =>
            clientId == Unity.Netcode.NetworkManager.ServerClientId ? "Host" : "Spieler " + clientId;

        public override void OnNetworkSpawn()
        {
            s_ByClient[OwnerClientId] = this;
            if (IsOwner)
            {
                GameSettings.EnsureLoaded();
                m_Name.Value = ToFixed(GameSettings.PlayerName);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (s_ByClient.TryGetValue(OwnerClientId, out var id) && id == this) s_ByClient.Remove(OwnerClientId);
        }

        private static FixedString64Bytes ToFixed(string name)
        {
            name = GameSettings.CleanName(name);
            // 14 Zeichen passen immer hinein (höchstens 4 Byte pro Zeichen).
            try { return new FixedString64Bytes(name); }
            catch { return new FixedString64Bytes("Spieler"); }
        }

        private void OnGUI()
        {
            if (!showNameTag || !IsSpawned || IsOwner) return;
            if (Cursor.lockState != CursorLockMode.Locked) return; // im Menü ausblenden
            var cam = Camera.main;
            if (cam == null) return;

            Vector3 head = transform.position + Vector3.up * nameTagHeight;
            Vector3 toHead = head - cam.transform.position;
            float dist = toHead.magnitude;
            if (dist > nameTagMaxDistance || Vector3.Dot(cam.transform.forward, toHead) <= 0f) return;

            // Nur zeigen, wenn nichts dazwischen ist (keine "Wallhacks").
            if (Physics.Linecast(cam.transform.position, head - toHead.normalized * 0.3f, out var hit, ~0, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(transform))
                return;

            Vector3 sp = cam.WorldToScreenPoint(head);
            if (sp.z <= 0f) return;

            if (m_TagStyle == null)
            {
                m_TagStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                m_TagStyle.normal.textColor = Color.white;
            }
            m_TagStyle.fontSize = Mathf.RoundToInt(Mathf.Lerp(20f, 13f, dist / nameTagMaxDistance) * Mathf.Max(0.6f, Screen.height / 1080f));

            float alpha = Mathf.Clamp01(1.2f - dist / nameTagMaxDistance);
            var r = new Rect(sp.x - 150f, Screen.height - sp.y - 16f, 300f, 32f);
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f * alpha);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), DisplayName, m_TagStyle);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(r, DisplayName, m_TagStyle);
            GUI.color = old;
        }
    }
}
