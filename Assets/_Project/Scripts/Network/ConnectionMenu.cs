using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Project1v1.Network
{
    /// <summary>
    /// Einfaches Startmenü: Host starten oder per IP beitreten (z. B. Hamachi-IP).
    /// Lässt höchstens 2 Spieler zu und setzt sie auf die Spawnpunkte.
    /// </summary>
    public class ConnectionMenu : MonoBehaviour
    {
        public const int MaxPlayers = 2;

        [Tooltip("Spawnpunkte: Element 0 = Host, Element 1 = Client.")]
        public Transform[] spawnPoints;

        [Tooltip("Standard-Port. Muss bei Host und Client gleich sein.")]
        public ushort defaultPort = 7777;

        private string m_IpAddress = "127.0.0.1";
        private string m_Port;
        private string m_Status = "";
        private bool m_LeftOnPurpose;
        private readonly List<string> m_LocalAddresses = new List<string>();

        private void Start()
        {
            m_Port = defaultPort.ToString();
            m_IpAddress = PlayerPrefs.GetString("Project1v1.LastIp", "127.0.0.1");
            CollectLocalAddresses();

            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                m_Status = "Kein NetworkManager in der Szene gefunden!";
                return;
            }

            nm.NetworkConfig.ConnectionApproval = true;
            // 60 Updates pro Sekunde statt 30: der Gegner bewegt sich flüssiger und genauer.
            nm.NetworkConfig.TickRate = 60;
            nm.ConnectionApprovalCallback = ApproveConnection;
            nm.OnClientConnectedCallback += OnClientConnected;
            nm.OnClientDisconnectCallback += OnClientDisconnected;
            nm.OnTransportFailure += OnTransportFailure;
        }

        private void OnDestroy()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            nm.ConnectionApprovalCallback = null;
            nm.OnClientConnectedCallback -= OnClientConnected;
            nm.OnClientDisconnectCallback -= OnClientDisconnected;
            nm.OnTransportFailure -= OnTransportFailure;
        }

        // ---------- Starten ----------

        private void StartHost()
        {
            if (!TryGetPort(out var port)) return;
            m_LeftOnPurpose = false;
            var transport = GetTransport();
            // 0.0.0.0 = auf allen Netzwerkkarten lauschen (LAN, Hamachi, ...)
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            if (NetworkManager.Singleton.StartHost())
                m_Status = $"Host läuft auf Port {port}. Warte auf Mitspieler ...";
            else
                m_Status = "Host konnte nicht gestartet werden (Port belegt?).";
        }

        private void StartClient()
        {
            if (!TryGetPort(out var port)) return;
            m_LeftOnPurpose = false;
            var ip = m_IpAddress.Trim();
            PlayerPrefs.SetString("Project1v1.LastIp", ip);
            GetTransport().SetConnectionData(ip, port);
            if (NetworkManager.Singleton.StartClient())
                m_Status = $"Verbinde mit {ip}:{port} ...";
            else
                m_Status = "Client konnte nicht gestartet werden (IP richtig?).";
        }

        private void Disconnect()
        {
            m_LeftOnPurpose = true;
            NetworkManager.Singleton.Shutdown();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            m_Status = "Getrennt.";
        }

        // ---------- Server-Logik ----------

        private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
                                       NetworkManager.ConnectionApprovalResponse response)
        {
            int playerIndex = NetworkManager.Singleton.ConnectedClientsIds.Count;
            if (playerIndex >= MaxPlayers)
            {
                response.Approved = false;
                response.Reason = "Das Spiel ist voll (1v1).";
                return;
            }

            response.Approved = true;
            response.CreatePlayerObject = true;
            if (spawnPoints != null && playerIndex < spawnPoints.Length && spawnPoints[playerIndex] != null)
            {
                response.Position = spawnPoints[playerIndex].position;
                response.Rotation = spawnPoints[playerIndex].rotation;
            }
        }

        // ---------- Rückmeldungen ----------

        private void OnClientConnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer)
                m_Status = nm.ConnectedClientsIds.Count >= MaxPlayers
                    ? "Beide Spieler sind verbunden. Viel Spaß!"
                    : "Host läuft. Warte auf Mitspieler ...";
            else if (clientId == nm.LocalClientId)
                m_Status = "Verbunden!";
        }

        private void OnClientDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer && clientId != nm.LocalClientId)
            {
                m_Status = "Mitspieler hat das Spiel verlassen.";
                return;
            }

            // Wir selbst (Client) wurden getrennt oder konnten nicht verbinden.
            if (m_LeftOnPurpose) { m_LeftOnPurpose = false; m_Status = "Getrennt."; return; }
            var reason = nm.DisconnectReason;
            m_Status = string.IsNullOrEmpty(reason)
                ? "Verbindung getrennt oder fehlgeschlagen. IP, Port, Firewall und Hamachi prüfen."
                : "Getrennt: " + reason;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnTransportFailure()
        {
            m_Status = "Netzwerkfehler (Transport). Neu starten und erneut versuchen.";
        }

        // ---------- Oberfläche (OnGUI = schnell und ohne Canvas) ----------

        private void OnGUI()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) { GUI.Label(new Rect(10, 10, 400, 30), m_Status); return; }

            bool running = nm.IsClient || nm.IsServer;
            // Im Spiel ist die Maus gefangen; mit ESC wird sie frei und das Menü erscheint.
            if (running && Cursor.lockState == CursorLockMode.Locked)
            {
                GUI.Label(new Rect(10, 10, 400, 25), "ESC = Maus freigeben / Menü");
                return;
            }

            GUILayout.BeginArea(new Rect(10, 10, 340, 400), GUI.skin.box);
            GUILayout.Label("<b>Project1v1 – Multiplayer-Test</b>", RichLabel());

            if (!running)
            {
                GUILayout.Label("IP-Adresse des Hosts (Hamachi-IP oder 127.0.0.1):");
                m_IpAddress = GUILayout.TextField(m_IpAddress);
                GUILayout.Label("Port:");
                m_Port = GUILayout.TextField(m_Port);
                GUILayout.Space(6);
                if (GUILayout.Button("Host starten", GUILayout.Height(30))) StartHost();
                if (GUILayout.Button("Beitreten (Join)", GUILayout.Height(30))) StartClient();

                GUILayout.Space(6);
                GUILayout.Label("Meine IP-Adressen (dem Mitspieler die Hamachi-IP geben):");
                foreach (var a in m_LocalAddresses) GUILayout.Label("  " + a);
            }
            else
            {
                string role = nm.IsHost ? "Host" : nm.IsServer ? "Server" : "Client";
                GUILayout.Label($"Rolle: {role}   Spieler: {(nm.IsServer ? nm.ConnectedClientsIds.Count.ToString() : "-")}");
                if (GUILayout.Button("Zurück ins Spiel (Klick ins Bild)", GUILayout.Height(26)))
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                if (GUILayout.Button("Trennen", GUILayout.Height(26))) Disconnect();
            }

            if (!string.IsNullOrEmpty(m_Status))
            {
                GUILayout.Space(6);
                GUILayout.Label(m_Status);
            }
            GUILayout.EndArea();
        }

        // ---------- Hilfsfunktionen ----------

        private UnityTransport GetTransport()
        {
            return (UnityTransport)NetworkManager.Singleton.NetworkConfig.NetworkTransport;
        }

        private bool TryGetPort(out ushort port)
        {
            if (ushort.TryParse(m_Port, out port) && port > 0) return true;
            m_Status = "Ungültiger Port. Beispiel: 7777";
            return false;
        }

        private void CollectLocalAddresses()
        {
            m_LocalAddresses.Clear();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var addr in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (addr.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        var ip = addr.Address.ToString();
                        if (ip.StartsWith("127.")) continue;
                        bool hamachi = ip.StartsWith("25.") || nic.Name.ToLower().Contains("hamachi")
                                       || nic.Description.ToLower().Contains("hamachi");
                        m_LocalAddresses.Add(hamachi ? ip + "   <- Hamachi" : ip);
                    }
                }
            }
            catch
            {
                // Auf manchen Systemen nicht verfügbar – nicht schlimm.
            }
            if (m_LocalAddresses.Count == 0) m_LocalAddresses.Add("(keine gefunden)");
        }

        private static GUIStyle RichLabel()
        {
            var style = new GUIStyle(GUI.skin.label) { richText = true };
            return style;
        }
    }
}
