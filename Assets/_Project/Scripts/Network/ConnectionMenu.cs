using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Project1v1.UI;
using Project1v1.Weapons;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project1v1.Network
{
    /// <summary>
    /// Hauptmenü des Spiels (liegt in jeder Spielszene):
    ///  - Name eingeben, Spiel hosten, per IP beitreten (z. B. Hamachi-IP), Einstellungen, Beenden
    ///  - Im Spiel: ESC öffnet das Pausemenü (Weiter, Einstellungen, Trennen, Beenden)
    /// Lässt höchstens 2 Spieler zu und setzt sie auf die Spawnpunkte.
    /// Während man im Hauptmenü ist, fliegt die Kamera langsam um die Map.
    /// </summary>
    public class ConnectionMenu : MonoBehaviour
    {
        public const int MaxPlayers = 2;

        [Tooltip("Spawnpunkte: Element 0 = Host, Element 1 = Client.")]
        public Transform[] spawnPoints;

        [Tooltip("Standard-Port. Muss bei Host und Client gleich sein.")]
        public ushort defaultPort = 7777;

        [Header("Hauptmenü")]
        public string gameTitle = "PROJECT 1v1";
        public string gameSubtitle = "1v1 ARENA-SHOOTER";
        [Tooltip("Drehgeschwindigkeit der Kamera um die Map im Hauptmenü (Grad pro Sekunde). 0 = still.")]
        public float menuOrbitSpeed = 5f;
        [Tooltip("Optional: Punkt, um den die Kamera im Hauptmenü kreist. Leer = automatisch.")]
        public Transform menuCameraPivot;

        private enum Page { Main, Host, Join, Settings, Connecting, Pause }

        private Page m_Page = Page.Main;
        private Page m_SettingsReturn = Page.Main;
        private bool m_Paused;
        private bool m_WasRunning;

        private string m_IpAddress = "127.0.0.1";
        private string m_Port;
        private string m_NameInput;
        private string m_Status = "";
        private bool m_StatusIsError;
        private bool m_LeftOnPurpose;
        private readonly List<string> m_LocalAddresses = new List<string>();
        private readonly List<bool> m_IsHamachi = new List<bool>();
        private readonly SettingsPanel m_Settings = new SettingsPanel();

        private AudioSource m_Audio;
        private Camera m_Cam;
        private Vector3 m_CamStartPos, m_OrbitPivot;
        private Quaternion m_CamStartRot;
        private float m_CamStartFov = 60f;
        private float m_OrbitAngle;

        private Project1v1.Player.NetworkPlayer m_LocalPlayer;
        private float m_Fps, m_FpsTimer;
        private int m_FpsFrames;

        // ================= Lebenszyklus =================

        private void Awake()
        {
            MenuState.Active = true;
            MenuState.IsOpen = true;
        }

        private void Start()
        {
            GameSettings.EnsureLoaded();
            m_Port = defaultPort.ToString();
            m_IpAddress = PlayerPrefs.GetString("Project1v1.LastIp", "127.0.0.1");
            m_NameInput = GameSettings.PlayerName;
            CollectLocalAddresses();

            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            m_Audio.ignoreListenerPause = true;

            CaptureMenuCamera();
            GameSettings.ApplyCamera(Camera.main);
            GameSettings.Changed += OnSettingsChanged;
            ShowCursor(true);

            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                SetStatus("Kein NetworkManager in der Szene gefunden!", true);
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
            MenuState.Active = false;
            MenuState.IsOpen = false;
            GameSettings.Changed -= OnSettingsChanged;

            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            nm.ConnectionApprovalCallback = null;
            nm.OnClientConnectedCallback -= OnClientConnected;
            nm.OnClientDisconnectCallback -= OnClientDisconnected;
            nm.OnTransportFailure -= OnTransportFailure;
        }

        private void OnSettingsChanged()
        {
            GameSettings.ApplyCamera(Camera.main);
            ApplySettingsToLocalPlayer();
        }

        private void Update()
        {
            CountFps();

            var nm = NetworkManager.Singleton;
            bool running = nm != null && (nm.IsClient || nm.IsServer);

            if (running != m_WasRunning)
            {
                m_WasRunning = running;
                m_Paused = false;
                m_LocalPlayer = null;
                if (!running)
                {
                    // Zurück im Hauptmenü
                    if (m_Page == Page.Pause || m_Page == Page.Settings) m_Page = Page.Main;
                    if (m_Page == Page.Connecting) m_Page = Page.Join;
                    ResetMenuCamera();
                    ShowCursor(true);
                }
            }

            if (!running)
            {
                if (EscapePressed() && m_Page != Page.Main) m_Page = m_Page == Page.Settings ? m_SettingsReturn : Page.Main;
                if (Cursor.lockState == CursorLockMode.Locked) ShowCursor(true);
                OrbitMenuCamera();
            }
            else
            {
                bool connected = nm.IsServer || nm.IsConnectedClient;
                if (!connected)
                {
                    m_Page = Page.Connecting;
                }
                else
                {
                    if (m_Page != Page.Pause && m_Page != Page.Settings) m_Page = Page.Pause;
                    HandleInGameEscape();
                    ApplySettingsToLocalPlayer();
                }
            }

            MenuState.IsOpen = !running || m_Paused || m_Page == Page.Connecting;
        }

        private void HandleInGameEscape()
        {
            if (EscapePressed())
            {
                if (!m_Paused) OpenPause();
                else if (m_Page == Page.Settings) m_Page = Page.Pause;
                else ResumeGame();
                return;
            }

            // Maus wurde anders freigegeben (z. B. Alt+Tab) -> Pausemenü zeigen.
            // Maus wurde gefangen (z. B. beim Spawnen) -> Menü zu.
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (!m_Paused && !locked) OpenPause();
            else if (m_Paused && locked) m_Paused = false;
        }

        private void OpenPause()
        {
            m_Paused = true;
            m_Page = Page.Pause;
            ShowCursor(true);
        }

        private void ResumeGame()
        {
            m_Paused = false;
            m_Page = Page.Pause;
            ShowCursor(false);
        }

        // ================= Starten / Trennen =================

        private void StartHost()
        {
            CommitName();
            if (!TryGetPort(out var port)) return;
            m_LeftOnPurpose = false;
            var transport = GetTransport();
            // 0.0.0.0 = auf allen Netzwerkkarten lauschen (LAN, Hamachi, ...)
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            if (NetworkManager.Singleton.StartHost())
                SetStatus($"Host läuft auf Port {port}. Warte auf Mitspieler ...", false);
            else
                SetStatus("Host konnte nicht gestartet werden (Port belegt?).", true);
        }

        /// <summary>Host starten und sofort einen Übungs-Bot als Gegner dazu (Runden laufen wie im echten Match).</summary>
        private void StartBotMatch()
        {
            StartHost();
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                PracticeBot.Spawn();
                SetStatus("Übungsmatch gegen den Bot gestartet.", false);
            }
        }

        private void StartClient()
        {
            CommitName();
            if (!TryGetPort(out var port)) return;
            var ip = m_IpAddress.Trim();
            if (string.IsNullOrEmpty(ip)) { SetStatus("Bitte die IP-Adresse des Hosts eingeben.", true); return; }
            m_LeftOnPurpose = false;
            PlayerPrefs.SetString("Project1v1.LastIp", ip);
            PlayerPrefs.Save();
            GetTransport().SetConnectionData(ip, port);
            if (NetworkManager.Singleton.StartClient())
            {
                SetStatus($"Verbinde mit {ip}:{port} ...", false);
                m_Page = Page.Connecting;
            }
            else
                SetStatus("Client konnte nicht gestartet werden (IP richtig?).", true);
        }

        private void Disconnect()
        {
            m_LeftOnPurpose = true;
            NetworkManager.Singleton.Shutdown();
            m_Paused = false;
            m_Page = Page.Main;
            ShowCursor(true);
            SetStatus("Getrennt.", false);
        }

        private void QuitGame()
        {
            GameSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void CommitName()
        {
            GameSettings.PlayerName = GameSettings.CleanName(m_NameInput);
            m_NameInput = GameSettings.PlayerName;
            GameSettings.Save();
        }

        // ================= Server-Logik =================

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

        // ================= Rückmeldungen =================

        private void OnClientConnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer)
                SetStatus(nm.ConnectedClientsIds.Count >= MaxPlayers
                    ? "Beide Spieler sind verbunden. Viel Spaß!"
                    : "Host läuft. Warte auf Mitspieler ...", false);
            else if (clientId == nm.LocalClientId)
                SetStatus("Verbunden!", false);
        }

        private void OnClientDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer && clientId != nm.LocalClientId)
            {
                SetStatus("Mitspieler hat das Spiel verlassen.", false);
                return;
            }

            // Wir selbst (Client) wurden getrennt oder konnten nicht verbinden.
            if (m_LeftOnPurpose) { m_LeftOnPurpose = false; SetStatus("Getrennt.", false); return; }
            var reason = nm.DisconnectReason;
            SetStatus(string.IsNullOrEmpty(reason)
                ? "Verbindung getrennt oder fehlgeschlagen. IP, Port, Firewall und Hamachi prüfen."
                : "Getrennt: " + reason, true);
            ShowCursor(true);
        }

        private void OnTransportFailure()
        {
            SetStatus("Netzwerkfehler (Transport). Neu starten und erneut versuchen.", true);
        }

        private void SetStatus(string text, bool error)
        {
            m_Status = text;
            m_StatusIsError = error;
        }

        // ================= Einstellungen auf den eigenen Spieler =================

        private void ApplySettingsToLocalPlayer()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return;
            if (m_LocalPlayer == null)
            {
                var obj = nm.SpawnManager.GetLocalPlayerObject();
                if (obj == null) return;
                m_LocalPlayer = obj.GetComponent<Project1v1.Player.NetworkPlayer>();
                if (m_LocalPlayer == null) return;
            }
            m_LocalPlayer.mouseSensitivity = GameSettings.MouseSensitivity;
            m_LocalPlayer.fieldOfView = GameSettings.FieldOfView;
        }

        // ================= Kamera im Hauptmenü =================

        private void CaptureMenuCamera()
        {
            m_Cam = Camera.main;
            if (m_Cam == null) return;
            m_CamStartPos = m_Cam.transform.position;
            m_CamStartRot = m_Cam.transform.rotation;
            m_CamStartFov = m_Cam.fieldOfView;

            if (menuCameraPivot != null)
            {
                m_OrbitPivot = menuCameraPivot.position;
                return;
            }
            // Punkt auf dem Boden, auf den die Kamera schaut.
            Vector3 fwd = m_Cam.transform.forward;
            if (fwd.y < -0.05f)
                m_OrbitPivot = m_CamStartPos + fwd * (-m_CamStartPos.y / fwd.y);
            else
                m_OrbitPivot = new Vector3(m_CamStartPos.x + fwd.x * 20f, 0f, m_CamStartPos.z + fwd.z * 20f);
        }

        private void ResetMenuCamera()
        {
            if (m_Cam == null) { CaptureMenuCamera(); return; }
            m_OrbitAngle = 0f;
            m_Cam.transform.SetPositionAndRotation(m_CamStartPos, m_CamStartRot);
            m_Cam.fieldOfView = m_CamStartFov;
        }

        private void OrbitMenuCamera()
        {
            if (m_Cam == null || menuOrbitSpeed == 0f) return;
            m_OrbitAngle = (m_OrbitAngle + menuOrbitSpeed * Time.unscaledDeltaTime) % 360f;
            var spin = Quaternion.Euler(0f, m_OrbitAngle, 0f);
            m_Cam.transform.SetPositionAndRotation(m_OrbitPivot + spin * (m_CamStartPos - m_OrbitPivot), spin * m_CamStartRot);
        }

        // ================= Oberfläche =================

        private void OnGUI()
        {
            GUI.depth = -100; // über allen anderen Anzeigen
            MenuUI.Begin();

            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                GUI.Label(new Rect(MenuUI.S(20), MenuUI.S(20), MenuUI.S(800), MenuUI.S(40)), m_Status, MenuUI.Status);
                return;
            }

            bool running = nm.IsClient || nm.IsServer;
            if (running && !m_Paused && m_Page != Page.Connecting)
            {
                DrawInGameHud(nm);
                DrawFps();
                return;
            }

            if (!running || m_Page == Page.Connecting)
            {
                MenuUI.LeftGradient(1f);
                switch (m_Page)
                {
                    case Page.Host: DrawHostPage(); break;
                    case Page.Join: DrawJoinPage(); break;
                    case Page.Connecting: DrawConnectingPage(); break;
                    case Page.Settings: DrawSettingsPage(false); break;
                    default: DrawMainPage(); break;
                }
            }
            else
            {
                MenuUI.Dim(0.6f);
                if (m_Page == Page.Settings) DrawSettingsPage(true);
                else DrawPausePage(nm);
            }
            DrawFps();
        }

        private Rect ColumnRect(float width)
        {
            float top = MenuUI.S(110);
            return new Rect(MenuUI.S(110), top, Mathf.Min(MenuUI.S(width), Screen.width - MenuUI.S(140)), Screen.height - top - MenuUI.S(60));
        }

        private void DrawHeader()
        {
            GUILayout.Label(gameTitle, MenuUI.Title);
            GUILayout.Label(gameSubtitle, MenuUI.Subtitle);
            GUILayout.Space(MenuUI.S(50));
        }

        private void DrawMainPage()
        {
            GUILayout.BeginArea(ColumnRect(520));
            DrawHeader();

            string before = m_NameInput;
            m_NameInput = MenuUI.FieldRow("Dein Name", m_NameInput, GameSettings.MaxNameLength);
            if (m_NameInput != before) GameSettings.PlayerName = GameSettings.CleanName(m_NameInput);
            GUILayout.Space(MenuUI.S(18));

            if (Btn("Spiel hosten", MenuUI.BigButton, 64)) { CommitName(); m_Page = Page.Host; SetStatus("", false); }
            if (Btn("Spiel beitreten", MenuUI.BigButton, 64)) { CommitName(); m_Page = Page.Join; SetStatus("", false); }
            if (Btn("Gegen Bot üben", MenuUI.BigButton, 64)) StartBotMatch();
            if (Btn("Einstellungen", MenuUI.BigButton, 64)) { CommitName(); m_SettingsReturn = Page.Main; m_Page = Page.Settings; }
            if (Btn("Beenden", MenuUI.BigButton, 64)) QuitGame();

            DrawStatus();
            GUILayout.FlexibleSpace();
            GUILayout.Label("Online spielen über Hamachi  ·  Im Spiel öffnet ESC das Menü", MenuUI.Small);
            GUILayout.EndArea();
        }

        private void DrawHostPage()
        {
            GUILayout.BeginArea(ColumnRect(580));
            DrawHeader();
            GUILayout.Label("SPIEL HOSTEN", MenuUI.Heading);
            GUILayout.Label("Schick deinem Mitspieler deine IP-Adresse. Über Hamachi ist es die Adresse mit „Hamachi“ (beginnt meist mit 25.).", MenuUI.Muted);
            GUILayout.Space(MenuUI.S(12));

            for (int i = 0; i < m_LocalAddresses.Count; i++)
            {
                GUILayout.BeginHorizontal(GUILayout.Height(MenuUI.S(40)));
                string text = m_IsHamachi[i] ? $"<color=#FF8F1F><b>{m_LocalAddresses[i]}</b></color>   Hamachi" : m_LocalAddresses[i];
                GUILayout.Label(text, MenuUI.Label, GUILayout.Height(MenuUI.S(40)));
                GUILayout.FlexibleSpace();
                if (m_IsHamachi.Count > i && m_LocalAddresses[i].Contains("."))
                    if (GUILayout.Button("Kopieren", MenuUI.Tab, GUILayout.Width(MenuUI.S(130)), GUILayout.Height(MenuUI.S(34))))
                    {
                        GUIUtility.systemCopyBuffer = m_LocalAddresses[i];
                        Click();
                        SetStatus("IP " + m_LocalAddresses[i] + " kopiert.", false);
                    }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(MenuUI.S(12));
            m_Port = MenuUI.FieldRow("Port", m_Port, 5, 120);
            GUILayout.Space(MenuUI.S(12));

            if (Btn("Host starten", MenuUI.AccentButton, 64)) StartHost();
            if (Btn("Zurück", MenuUI.Button, 54)) { m_Page = Page.Main; SetStatus("", false); }
            DrawStatus();
            GUILayout.EndArea();
        }

        private void DrawJoinPage()
        {
            GUILayout.BeginArea(ColumnRect(580));
            DrawHeader();
            GUILayout.Label("SPIEL BEITRETEN", MenuUI.Heading);
            GUILayout.Label("IP-Adresse des Hosts eingeben (Hamachi-IP). Auf demselben PC: 127.0.0.1", MenuUI.Muted);
            GUILayout.Space(MenuUI.S(12));

            m_IpAddress = MenuUI.FieldRow("IP-Adresse", m_IpAddress, 64, 160);
            m_Port = MenuUI.FieldRow("Port", m_Port, 5, 160);
            GUILayout.Space(MenuUI.S(12));

            if (Btn("Verbinden", MenuUI.AccentButton, 64)) StartClient();
            if (Btn("Zurück", MenuUI.Button, 54)) { m_Page = Page.Main; SetStatus("", false); }
            DrawStatus();
            GUILayout.EndArea();
        }

        private void DrawConnectingPage()
        {
            GUILayout.BeginArea(ColumnRect(580));
            DrawHeader();
            string dots = new string('.', 1 + (int)(Time.unscaledTime * 2f) % 3);
            GUILayout.Label("VERBINDE" + dots, MenuUI.Heading);
            GUILayout.Label($"{m_IpAddress.Trim()} : {m_Port}", MenuUI.Muted);
            GUILayout.Space(MenuUI.S(20));
            if (Btn("Abbrechen", MenuUI.Button, 54))
            {
                Disconnect();
                m_Page = Page.Join;
                SetStatus("Abgebrochen.", false);
            }
            GUILayout.EndArea();
        }

        private void DrawSettingsPage(bool inGame)
        {
            Rect r;
            if (inGame)
            {
                float w = Mathf.Min(MenuUI.S(860), Screen.width - MenuUI.S(60));
                float h = Mathf.Min(MenuUI.S(760), Screen.height - MenuUI.S(60));
                r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            }
            else
            {
                float top = MenuUI.S(80);
                r = new Rect(MenuUI.S(110), top, Mathf.Min(MenuUI.S(860), Screen.width - MenuUI.S(140)),
                    Mathf.Min(MenuUI.S(800), Screen.height - top - MenuUI.S(50)));
            }
            if (m_Settings.Draw(r))
            {
                Click();
                m_Page = inGame ? Page.Pause : m_SettingsReturn;
            }
        }

        private void DrawPausePage(NetworkManager nm)
        {
            float w = Mathf.Min(MenuUI.S(520), Screen.width - MenuUI.S(60));
            float h = MenuUI.S(600);
            GUILayout.BeginArea(new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h), MenuUI.Panel);
            GUILayout.Label("PAUSE", MenuUI.Heading);

            string info;
            if (nm.IsServer)
            {
                int count = nm.ConnectedClientsIds.Count;
                info = $"Host  ·  {count}/{MaxPlayers} Spieler";
                if (count < MaxPlayers) info += "  ·  IP: " + BestAddress();
            }
            else info = "Verbunden mit " + m_IpAddress.Trim();
            GUILayout.Label(info, MenuUI.Muted);
            GUILayout.Space(MenuUI.S(16));

            if (Btn("Weiter", MenuUI.AccentButton, 60)) ResumeGame();
            // Übungs-Bot: nur als Host, solange kein echter Mitspieler da ist.
            if (nm.IsServer && nm.ConnectedClientsIds.Count < MaxPlayers)
            {
                var bot = RoundSystem.Instance.Bot;
                if (bot == null)
                {
                    if (Btn("Bot hinzufügen", MenuUI.Button, 56)) { PracticeBot.Spawn(); ResumeGame(); }
                }
                else if (Btn("Bot entfernen", MenuUI.Button, 56)) bot.Remove();
            }
            if (Btn("Einstellungen", MenuUI.Button, 56)) { m_SettingsReturn = Page.Pause; m_Page = Page.Settings; }
            if (Btn("Verbindung trennen", MenuUI.Button, 56)) Disconnect();
            if (Btn("Spiel beenden", MenuUI.Button, 56)) QuitGame();

            GUILayout.FlexibleSpace();
            GUILayout.Label("Das Spiel läuft im Hintergrund weiter.  ESC = zurück ins Spiel", MenuUI.Small);
            GUILayout.EndArea();
        }

        private void DrawInGameHud(NetworkManager nm)
        {
            // Host allein: IP anzeigen, damit man sie dem Mitspieler schicken kann.
            if (nm.IsServer && nm.ConnectedClientsIds.Count < MaxPlayers)
            {
                var r = new Rect(MenuUI.S(16), MenuUI.S(14), MenuUI.S(700), MenuUI.S(34));
                MenuUI.FillRect(new Rect(r.x - MenuUI.S(8), r.y - MenuUI.S(2), MenuUI.S(560), r.height + MenuUI.S(4)), new Color(0f, 0f, 0f, 0.45f));
                GUI.Label(r, "Warte auf Mitspieler ...  Deine IP: <b>" + BestAddress() + "</b>", MenuUI.Status);
            }
        }

        private void DrawStatus()
        {
            if (string.IsNullOrEmpty(m_Status)) return;
            GUILayout.Space(MenuUI.S(10));
            var old = MenuUI.Status.normal.textColor;
            MenuUI.Status.normal.textColor = m_StatusIsError ? MenuUI.ErrorText : MenuUI.GoodText;
            GUILayout.Label(m_Status, MenuUI.Status);
            MenuUI.Status.normal.textColor = old;
        }

        private void DrawFps()
        {
            if (!GameSettings.ShowFps) return;
            var r = new Rect(Screen.width - MenuUI.S(130), Screen.height - MenuUI.S(40), MenuUI.S(120), MenuUI.S(30));
            GUI.Label(r, Mathf.RoundToInt(m_Fps) + " FPS", MenuUI.Status);
        }

        private bool Btn(string text, GUIStyle style, float height)
        {
            if (!MenuUI.ButtonRow(text, style, height)) return false;
            Click();
            return true;
        }

        private void Click()
        {
            if (m_Audio != null) m_Audio.PlayOneShot(WeaponSounds.Click, 0.5f * GameSettings.EffectsVolume);
        }

        // ================= Hilfsfunktionen =================

        private void CountFps()
        {
            m_FpsFrames++;
            m_FpsTimer += Time.unscaledDeltaTime;
            if (m_FpsTimer >= 0.5f)
            {
                m_Fps = m_FpsFrames / m_FpsTimer;
                m_FpsFrames = 0;
                m_FpsTimer = 0f;
            }
        }

        private static void ShowCursor(bool show)
        {
            Cursor.lockState = show ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = show;
        }

        private UnityTransport GetTransport()
        {
            return (UnityTransport)NetworkManager.Singleton.NetworkConfig.NetworkTransport;
        }

        private bool TryGetPort(out ushort port)
        {
            if (ushort.TryParse(m_Port, out port) && port > 0) return true;
            SetStatus("Ungültiger Port. Beispiel: 7777", true);
            return false;
        }

        /// <summary>Hamachi-IP, sonst die erste gefundene IP.</summary>
        private string BestAddress()
        {
            for (int i = 0; i < m_LocalAddresses.Count; i++)
                if (m_IsHamachi[i]) return m_LocalAddresses[i];
            return m_LocalAddresses.Count > 0 ? m_LocalAddresses[0] : "?";
        }

        private void CollectLocalAddresses()
        {
            m_LocalAddresses.Clear();
            m_IsHamachi.Clear();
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
                        // Hamachi zuerst
                        int at = hamachi ? 0 : m_LocalAddresses.Count;
                        m_LocalAddresses.Insert(at, ip);
                        m_IsHamachi.Insert(at, hamachi);
                    }
                }
            }
            catch
            {
                // Auf manchen Systemen nicht verfügbar – nicht schlimm.
            }
            if (m_LocalAddresses.Count == 0)
            {
                m_LocalAddresses.Add("(keine gefunden)");
                m_IsHamachi.Add(false);
            }
        }

        // ================= Eingabe =================
#if ENABLE_INPUT_SYSTEM
        private static bool EscapePressed() => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        private static bool EscapePressed() => Input.GetKeyDown(KeyCode.Escape);
#endif
    }
}
