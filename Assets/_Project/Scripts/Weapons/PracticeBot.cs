using Project1v1.Network;
using Project1v1.Player;
using Unity.Netcode;
using UnityEngine;

namespace Project1v1.Weapons
{
    /// <summary>
    /// Übungs-Bot für das Rundensystem ("Bot hinzufügen" im Menü). Nur auf dem Host, nicht vernetzt.
    /// Er spawnt auf der roten Seite, läuft auf dich zu, weicht seitlich aus, wenn er dich sieht,
    /// und schießt mit der Pistole (absichtlich nicht perfekt). Er zählt als Gegner für die Runden.
    /// Sobald ein echter Mitspieler beitritt, verschwindet der Bot.
    /// </summary>
    public class PracticeBot : MonoBehaviour
    {
        /// <summary>Kennung des Bots in Kill-Meldungen und Rundenanzeige.</summary>
        public const ulong BotId = ulong.MaxValue;
        public static readonly Color BotColor = new Color(1f, 0.8f, 0.2f);

        [Header("Schwierigkeit")]
        public int bodyDamage = 22;
        public int headDamage = 55;
        [Tooltip("Ungenauigkeit in Grad. Größer = leichter.")]
        public float aimSpread = 3.5f;
        [Tooltip("So lange braucht der Bot, bis er schießt, nachdem er dich gesehen hat.")]
        public float reactionTime = 0.55f;
        public float minShotInterval = 0.6f;
        public float maxShotInterval = 1.0f;

        [Header("Bewegung")]
        public float runSpeed = 5.5f;
        public float strafeSpeed = 3.5f;
        public float gravity = -22f;

        public int RoundWins { get; set; }

        private const float Height = 2f;
        private int m_Health = 100;
        private bool m_Dead;
        private CharacterController m_Controller;
        private Transform m_Model;
        private Transform m_Muzzle;
        private Vector3 m_Velocity;
        private float m_StrafeDir = 1f;
        private float m_NextStrafeChange;
        private float m_NextShot;
        private float m_SeenSince = -1f;
        private float m_StuckTime;
        private Renderer[] m_Renderers;
        private Material[] m_Materials;
        private float m_FlashUntil;
        private PlayerCombat m_Target;
        private int m_PistolIndex = 1;

        // ================= Erzeugen / Entfernen =================

        /// <summary>Bot auf dem Host erzeugen (nur wenn noch kein Bot und kein Mitspieler da ist).</summary>
        public static PracticeBot Spawn()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return null;
            var rounds = RoundSystem.Instance;
            if (rounds.Bot != null) return rounds.Bot;

            var go = new GameObject("Bot (Übungsgegner)");
            var cc = go.AddComponent<CharacterController>();
            cc.height = Height;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, Height * 0.5f, 0f);

            var bot = go.AddComponent<PracticeBot>();
            bot.m_Controller = cc;
            bot.m_Model = PlayerModelBuilder.Build(go.transform, BotColor);
            var anchor = bot.m_Model.Find(PlayerModelBuilder.WeaponAnchorName);
            var pistol = WeaponModelBuilder.BuildPistol(anchor != null ? anchor : go.transform);
            foreach (var t in pistol.GetComponentsInChildren<Transform>())
                if (t.name == WeaponModelBuilder.MuzzleName) bot.m_Muzzle = t;

            bot.m_Renderers = go.GetComponentsInChildren<Renderer>();
            bot.m_Materials = new Material[bot.m_Renderers.Length];
            for (int i = 0; i < bot.m_Renderers.Length; i++) bot.m_Materials[i] = bot.m_Renderers[i].sharedMaterial;

            rounds.Bot = bot;
            bot.ResetForRound();
            return bot;
        }

        public void Remove()
        {
            if (RoundSystem.Instance.Bot == this) RoundSystem.Instance.Bot = null;
            Destroy(gameObject);
        }

        /// <summary>Neue Runde: volles Leben, zurück auf den roten Spawn.</summary>
        public void ResetForRound()
        {
            m_Dead = false;
            m_Health = 100;
            m_Velocity = Vector3.zero;
            m_SeenSince = -1f;
            m_NextShot = Time.time + 1f;
            if (m_Model != null) m_Model.localRotation = Quaternion.identity;

            if (!SpawnPoints.TryGet(1, out var pos, out var rot))
            {
                pos = new Vector3(0f, 0.1f, 20f);
                rot = Quaternion.Euler(0f, 180f, 0f);
            }
            m_Controller.enabled = false;
            transform.SetPositionAndRotation(pos, rot);
            m_Controller.enabled = true;
        }

        // ================= Treffer =================

        public void ServerTakeDamage(int damage, PlayerCombat attacker, bool special, int weaponIndex)
        {
            if (m_Dead || !RoundSystem.Instance.DamageAllowed) return;
            m_Health -= damage;
            m_FlashUntil = Time.time + 0.1f;
            SetFlash(true);
            if (m_Health > 0) return;

            m_Dead = true;
            m_Controller.enabled = false;
            if (m_Model != null) m_Model.localRotation = Quaternion.Euler(-80f, 0f, 0f); // umfallen
            if (attacker != null)
            {
                attacker.ServerAddKill();
                attacker.ServerAnnounceKill(attacker.OwnerClientId, BotId, special, weaponIndex);
            }
            RoundSystem.Instance.ServerOnBotKilled(attacker);
        }

        private void SetFlash(bool on)
        {
            var red = BlockModel.GetMaterial(new Color(0.9f, 0.1f, 0.1f));
            for (int i = 0; i < m_Renderers.Length; i++)
                if (m_Renderers[i] != null) m_Renderers[i].sharedMaterial = on ? red : m_Materials[i];
        }

        // ================= Verhalten =================

        private void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening)
            {
                Remove(); // Host beendet
                return;
            }

            if (m_FlashUntil > 0f && Time.time >= m_FlashUntil)
            {
                m_FlashUntil = 0f;
                SetFlash(false);
            }
            if (m_Dead) return;

            float dt = Time.deltaTime;
            if (m_Target == null || !m_Target.IsSpawned) m_Target = FindTarget();
            bool active = m_Target != null && RoundSystem.Instance.Phase == RoundPhase.Playing;

            Vector3 move = Vector3.zero;
            if (active)
            {
                Vector3 eye = transform.position + Vector3.up * 1.6f;
                Vector3 targetEye = TargetPoint(m_Target, 0.8f);
                Vector3 toTarget = targetEye - eye;
                Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);

                // Zum Spieler drehen
                if (flat.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(flat.normalized, Vector3.up), 400f * dt);

                bool canSee = CanSee(eye, targetEye);
                if (canSee)
                {
                    if (m_SeenSince < 0f) m_SeenSince = Time.time;
                    // Seitlich ausweichen, ab und zu Richtung wechseln
                    if (Time.time >= m_NextStrafeChange)
                    {
                        m_StrafeDir = Random.value < 0.5f ? -1f : 1f;
                        m_NextStrafeChange = Time.time + Random.Range(0.7f, 1.6f);
                    }
                    move = transform.right * (m_StrafeDir * strafeSpeed);
                    if (flat.magnitude > 25f) move += transform.forward * (runSpeed * 0.5f);

                    if (Time.time - m_SeenSince >= reactionTime && Time.time >= m_NextShot)
                    {
                        Shoot(eye);
                        m_NextShot = Time.time + Random.Range(minShotInterval, maxShotInterval);
                    }
                }
                else
                {
                    m_SeenSince = -1f;
                    move = transform.forward * runSpeed; // auf den Spieler zulaufen
                }
            }

            // Schwerkraft und Bewegung
            if (m_Controller.isGrounded && m_Velocity.y < 0f) m_Velocity.y = -2f;
            m_Velocity.y += gravity * dt;
            m_Velocity.x = move.x;
            m_Velocity.z = move.z;
            var flags = m_Controller.Move(m_Velocity * dt);

            // Hängt an einer Kante fest? Kurz springen bzw. Richtung wechseln.
            bool blocked = (flags & CollisionFlags.Sides) != 0 && move.sqrMagnitude > 0.1f;
            m_StuckTime = blocked ? m_StuckTime + dt : 0f;
            if (m_StuckTime > 0.3f && m_Controller.isGrounded)
            {
                m_Velocity.y = 7f;
                m_StrafeDir = -m_StrafeDir;
                m_StuckTime = 0f;
            }

            if (transform.position.y < -20f) ResetForRound();
        }

        private void Shoot(Vector3 eye)
        {
            // Absichtlich ungenau zielen: mal Kopf, meist Körper
            float aimHeight = Random.value < 0.2f ? 0.9f : 0.55f;
            Vector3 aim = TargetPoint(m_Target, aimHeight) - eye;
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(aimSpread * Mathf.Deg2Rad);
            Vector3 right = Vector3.Cross(Vector3.up, aim).normalized;
            Vector3 up = Vector3.Cross(aim.normalized, right);
            Vector3 dir = (aim.normalized + right * r.x + up * r.y).normalized;

            Vector3 end = eye + dir * 200f;
            if (Physics.Raycast(eye, dir, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var victim = hit.collider.GetComponentInParent<PlayerCombat>();
                if (victim != null)
                {
                    var np = victim.GetComponent<Project1v1.Player.NetworkPlayer>();
                    float h = np != null ? np.CurrentHeight : Height;
                    bool head = hit.point.y - victim.transform.position.y > h * 0.78f;
                    int pistolIndex = victim.IndexOfKind(WeaponKind.Pistol);
                    victim.ServerTakeBotDamage(head ? headDamage : bodyDamage, head, pistolIndex >= 0 ? pistolIndex : m_PistolIndex);
                }
                else
                {
                    WeaponEffects.Impact(hit.point, hit.normal);
                }
            }

            Vector3 muzzle = m_Muzzle != null ? m_Muzzle.position : eye;
            WeaponEffects.Shot(muzzle, end, WeaponKind.Pistol);
            AudioSource.PlayClipAtPoint(WeaponSounds.Pistol, muzzle, 1f);
        }

        private bool CanSee(Vector3 eye, Vector3 targetEye)
        {
            Vector3 d = targetEye - eye;
            if (!Physics.Raycast(eye, d.normalized, out var hit, d.magnitude + 0.5f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            return hit.collider.GetComponentInParent<PlayerCombat>() == m_Target;
        }

        private static Vector3 TargetPoint(PlayerCombat target, float heightFactor)
        {
            var np = target.GetComponent<Project1v1.Player.NetworkPlayer>();
            float h = np != null ? np.CurrentHeight : Height;
            return target.transform.position + Vector3.up * (h * heightFactor);
        }

        private static PlayerCombat FindTarget()
        {
            foreach (var p in FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None))
                if (p.IsSpawned) return p;
            return null;
        }
    }
}
