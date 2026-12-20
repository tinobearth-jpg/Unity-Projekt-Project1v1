using System.Collections.Generic;
using Project1v1.Player;
using Unity.Netcode;
using UnityEngine;

namespace Project1v1.Weapons
{
    public enum RoundPhase
    {
        /// <summary>Nur ein Spieler da: freies Üben, keine Runden.</summary>
        Warmup,
        Playing,
        /// <summary>Kurze Pause nach einem Kill, danach neue Runde.</summary>
        RoundOver,
        /// <summary>Jemand hat 11 Runden gewonnen. Nach einer Pause startet ein neues Match.</summary>
        MatchOver,
    }

    /// <summary>
    /// Rundensystem für das 1v1: Wer den anderen tötet, gewinnt die Runde.
    /// Wer zuerst <see cref="WinsNeeded"/> Runden gewinnt, gewinnt das Match.
    ///
    /// Der SERVER entscheidet alles (Rundensieg, Pausen, Neustart) und schickt den Stand per RPC an alle.
    /// Die gewonnenen Runden stehen in PlayerCombat.RoundWins (NetworkVariable, kommt also automatisch an).
    /// Dieses Objekt wird automatisch erzeugt; es muss nicht in die Szene gelegt werden.
    /// </summary>
    public class RoundSystem : MonoBehaviour
    {
        public const int WinsNeeded = 11;
        public const float RoundOverPause = 3f;
        public const float MatchOverPause = 10f;

        private static RoundSystem s_Instance;

        public static RoundSystem Instance
        {
            get
            {
                if (s_Instance == null)
                    s_Instance = new GameObject("RoundSystem").AddComponent<RoundSystem>();
                return s_Instance;
            }
        }

        // Stand (auf allen PCs gleich, kommt vom Server)
        public RoundPhase Phase { get; private set; } = RoundPhase.Warmup;
        public int Round { get; private set; }
        private ulong m_LastWinnerId;
        private float m_LocalPhaseEnd;
        private float m_WeaponBannerUntil;

        /// <summary>
        /// Waffe dieser Runde (Nummer in <see cref="WeaponCatalog"/>), für beide Spieler gleich.
        /// -1 = Aufwärmen: alle Waffen frei wählbar (Tasten 1-9).
        /// </summary>
        public int RoundWeapon { get; private set; } = -1;

        /// <summary>Darf diese Waffe gerade benutzt werden? (Rundenwaffe + Messer, beim Aufwärmen alles.)</summary>
        public bool IsWeaponAllowed(int index)
            => RoundWeapon < 0 || index == RoundWeapon || index == WeaponCatalog.KnifeIndex;

        /// <summary>Waffen, die als Rundenwaffe kommen können (alle außer dem Messer, das man immer hat).</summary>
        private static readonly List<int> s_RoundWeaponPool = BuildPool();

        private static List<int> BuildPool()
        {
            var pool = new List<int>();
            var all = WeaponCatalog.Create();
            for (int i = 0; i < all.Count; i++)
                if (i != WeaponCatalog.KnifeIndex) pool.Add(i);
            return pool;
        }

        // Nur Server
        private float m_ServerPhaseEnd;

        /// <summary>Übungs-Bot als Gegner (nur auf dem Host, solange kein echter Mitspieler da ist).</summary>
        public PracticeBot Bot { get; set; }

        /// <summary>Darf gerade Schaden gemacht werden? (Nicht in den Pausen.)</summary>
        public bool DamageAllowed => Phase == RoundPhase.Playing || Phase == RoundPhase.Warmup;

        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer
                                        && NetworkManager.Singleton.IsListening;

        private static bool IsConnected => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening
                                           && (NetworkManager.Singleton.IsServer || NetworkManager.Singleton.IsConnectedClient);

        // ================= Server =================

        private void Update()
        {
            if (!IsServer) return;

            var players = AllPlayers();
            // Echter Mitspieler da? Dann hat er Vorrang vor dem Bot.
            if (players.Count >= 2 && Bot != null) Bot.Remove();
            if (players.Count + (Bot != null ? 1 : 0) < 2)
            {
                if (Phase != RoundPhase.Warmup)
                {
                    RoundWeapon = -1;
                    SetPhase(RoundPhase.Warmup, 0ul, 0f);
                }
                return;
            }

            if (Phase == RoundPhase.Warmup)
            {
                // Der zweite Spieler ist da: Match startet.
                ResetMatch();
                return;
            }

            if ((Phase == RoundPhase.RoundOver || Phase == RoundPhase.MatchOver) && Time.time >= m_ServerPhaseEnd)
            {
                if (Phase == RoundPhase.MatchOver) ResetMatch();
                else StartRound();
            }
        }

        /// <summary>Server: Ein Spieler ist gestorben.</summary>
        public void ServerOnKill(PlayerCombat victim, PlayerCombat attacker)
        {
            if (!IsServer || Phase != RoundPhase.Playing) return;

            // Vom Bot getötet: Runde für den Bot.
            if (attacker == null && Bot != null)
            {
                Bot.RoundWins++;
                if (Bot.RoundWins >= WinsNeeded) SetPhase(RoundPhase.MatchOver, PracticeBot.BotId, MatchOverPause);
                else SetPhase(RoundPhase.RoundOver, PracticeBot.BotId, RoundOverPause);
                return;
            }

            // Selbst getötet? Dann bekommt der andere die Runde.
            PlayerCombat winner = attacker;
            if (winner == null || winner == victim)
            {
                winner = null;
                foreach (var p in AllPlayers())
                    if (p != victim) { winner = p; break; }
            }
            if (winner == null) return;

            winner.ServerAddRoundWin();
            if (winner.RoundWins >= WinsNeeded)
                SetPhase(RoundPhase.MatchOver, winner.OwnerClientId, MatchOverPause);
            else
                SetPhase(RoundPhase.RoundOver, winner.OwnerClientId, RoundOverPause);
        }

        /// <summary>Server: Der Bot wurde getötet.</summary>
        public void ServerOnBotKilled(PlayerCombat attacker)
        {
            if (!IsServer || Phase != RoundPhase.Playing || attacker == null) return;
            attacker.ServerAddRoundWin();
            if (attacker.RoundWins >= WinsNeeded)
                SetPhase(RoundPhase.MatchOver, attacker.OwnerClientId, MatchOverPause);
            else
                SetPhase(RoundPhase.RoundOver, attacker.OwnerClientId, RoundOverPause);
        }

        private void ResetMatch()
        {
            Round = 0;
            if (Bot != null) Bot.RoundWins = 0;
            foreach (var p in AllPlayers()) p.ServerResetRoundWins();
            StartRound();
        }

        private void StartRound()
        {
            Round++;
            // Komplett zufällig, Wiederholungen erlaubt (dieselbe Waffe kann auch 8-mal hintereinander kommen).
            RoundWeapon = s_RoundWeaponPool[Random.Range(0, s_RoundWeaponPool.Count)];
            foreach (var p in AllPlayers()) p.ServerResetForRound();
            if (Bot != null) Bot.ResetForRound();
            SetPhase(RoundPhase.Playing, 0ul, 0f);
        }

        private void SetPhase(RoundPhase phase, ulong winnerId, float duration)
        {
            Phase = phase;
            m_ServerPhaseEnd = Time.time + duration;
            var players = AllPlayers();
            if (players.Count > 0)
                players[0].BroadcastRoundState((int)phase, Round, winnerId, duration, RoundWeapon);
        }

        private static List<PlayerCombat> AllPlayers()
        {
            var list = new List<PlayerCombat>();
            foreach (var p in FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None))
                if (p.IsSpawned) list.Add(p);
            return list;
        }

        // ================= Alle PCs =================

        /// <summary>Kommt per RPC vom Server.</summary>
        public void ApplyState(RoundPhase phase, int round, ulong winnerId, float duration, int roundWeapon)
        {
            if (phase == RoundPhase.Playing && (Phase != RoundPhase.Playing || round != Round))
                m_WeaponBannerUntil = Time.time + 2.5f;
            RoundWeapon = phase == RoundPhase.Warmup ? -1 : roundWeapon;
            Phase = phase;
            Round = round;
            m_LastWinnerId = winnerId;
            m_LocalPhaseEnd = Time.time + duration;
        }

        private void OnGUI()
        {
            if (!IsConnected) return;

            PlayerCombat host = null, client = null;
            foreach (var p in AllPlayers())
            {
                if (p.OwnerClientId == NetworkManager.ServerClientId) host = p;
                else client = p;
            }

            float w = Screen.width, h = Screen.height, cx = w * 0.5f;
            var center = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15 };
            var score = new GUIStyle(center) { fontSize = 26, fontStyle = FontStyle.Bold };

            // ---- Leiste oben ----
            const float barW = 420f, barH = 46f;
            var bar = new Rect(cx - barW * 0.5f, 6f, barW, barH);
            DrawRect(bar, new Color(0f, 0f, 0f, 0.55f));

            Color hostColor = host != null ? host.TeamColor : new Color(0.2f, 0.5f, 1f);
            bool vsBot = client == null && Bot != null;
            Color clientColor = client != null ? client.TeamColor : (vsBot ? PracticeBot.BotColor : new Color(1f, 0.3f, 0.25f));
            int clientWins = client != null ? client.RoundWins : (vsBot ? Bot.RoundWins : 0);
            DrawRect(new Rect(bar.x, bar.y, 8f, barH), hostColor);
            DrawRect(new Rect(bar.xMax - 8f, bar.y, 8f, barH), clientColor);

            GUI.Label(new Rect(bar.x + 14f, bar.y, 110f, barH), Label("Host", host), new GUIStyle(center) { alignment = TextAnchor.MiddleLeft });
            GUI.Label(new Rect(bar.xMax - 124f, bar.y, 110f, barH), vsBot ? "Bot" : Label("Client", client), new GUIStyle(center) { alignment = TextAnchor.MiddleRight });
            GUI.Label(new Rect(cx - 90f, bar.y - 4f, 180f, 34f),
                $"{(host != null ? host.RoundWins : 0)}  :  {clientWins}", score);
            string weaponName = WeaponName(RoundWeapon);
            string sub = Phase == RoundPhase.Warmup ? "Warte auf 2. Spieler  ·  Tasten 1-9: alle Waffen"
                : $"Runde {Mathf.Max(Round, 1)}  ·  {weaponName}  ·  bis {WinsNeeded}";
            GUI.Label(new Rect(cx - 170f, bar.y + 26f, 340f, 20f), sub, new GUIStyle(center) { fontSize = 12 });

            // ---- Rundenwaffe kurz groß anzeigen ----
            if (Phase == RoundPhase.Playing && Time.time < m_WeaponBannerUntil && RoundWeapon >= 0)
            {
                float a = Mathf.Clamp01((m_WeaponBannerUntil - Time.time) / 0.5f);
                var box = new Rect(cx - 220f, h * 0.3f, 440f, 70f);
                DrawRect(box, new Color(0f, 0f, 0f, 0.55f * a));
                var old = GUI.color;
                GUI.color = new Color(1f, 0.85f, 0.35f, a);
                GUI.Label(new Rect(box.x, box.y + 4f, box.width, 40f), $"{weaponName}-Runde!",
                    new GUIStyle(center) { fontSize = 30, fontStyle = FontStyle.Bold });
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(new Rect(box.x, box.y + 44f, box.width, 22f), "Taste 1: Rundenwaffe   Taste 3: Messer",
                    new GUIStyle(center) { fontSize = 14 });
                GUI.color = old;
            }

            // ---- Banner in der Mitte ----
            if (Phase == RoundPhase.RoundOver || Phase == RoundPhase.MatchOver)
            {
                bool match = Phase == RoundPhase.MatchOver;
                string winner = NameOf(m_LastWinnerId);
                int seconds = Mathf.Max(0, Mathf.CeilToInt(m_LocalPhaseEnd - Time.time));
                string title = match ? $"{winner} gewinnt das Match!" : $"{winner} gewinnt die Runde";
                string info = match
                    ? $"{(host != null ? host.RoundWins : 0)} : {clientWins}   ·   Neues Match in {seconds} s"
                    : $"Nächste Runde in {seconds} s";

                var banner = new Rect(cx - 300f, h * 0.28f, 600f, 90f);
                DrawRect(banner, new Color(0f, 0f, 0f, 0.6f));
                var old = GUI.color;
                GUI.color = m_LastWinnerId == NetworkManager.ServerClientId ? hostColor : clientColor;
                GUI.Label(new Rect(banner.x, banner.y + 8f, banner.width, 45f), title,
                    new GUIStyle(center) { fontSize = match ? 34 : 28, fontStyle = FontStyle.Bold });
                GUI.color = old;
                GUI.Label(new Rect(banner.x, banner.y + 55f, banner.width, 25f), info, new GUIStyle(center) { fontSize = 17 });
            }
        }

        private static List<WeaponDefinition> s_Names;

        private static string WeaponName(int index)
        {
            if (s_Names == null) s_Names = WeaponCatalog.Create();
            return index >= 0 && index < s_Names.Count ? s_Names[index].displayName : "";
        }

        private static string Label(string role, PlayerCombat p)
        {
            if (p == null) return role + " (fehlt)";
            return p.IsOwner ? role + " (du)" : role;
        }

        private static string NameOf(ulong clientId)
        {
            if (clientId == PracticeBot.BotId) return "Der Bot";
            string role = clientId == NetworkManager.ServerClientId ? "Host" : "Client";
            bool me = NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == clientId;
            return me ? "Du" : role;
        }

        private static void DrawRect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
