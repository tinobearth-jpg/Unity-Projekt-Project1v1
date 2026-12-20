using System.Collections.Generic;
using Project1v1.Player;
using Unity.Netcode;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project1v1.Weapons
{
    /// <summary>
    /// Waffen, Leben, Treffer und Respawn (Roadmap 04).
    ///
    /// Ablauf beim Schießen:
    ///  1. Der Schütze zeigt sofort Mündungsfeuer, Leuchtspur und Sound (fühlt sich direkt an).
    ///  2. Er schickt Startpunkt und Richtung an den Server (ShootRpc).
    ///  3. Der SERVER prüft den Treffer selbst und zieht Leben ab. So kann niemand schummeln.
    ///  4. Bei 0 HP: Kill zählen, Meldung an alle, der Getroffene respawnt.
    ///
    /// Tasten: Linksklick schießen, Rechtsklick Zielfernrohr, R nachladen, 1/2/Q/Mausrad Waffe wechseln.
    /// Der Test-Bot (Taste B) wird nur lokal getroffen.
    /// </summary>
    [RequireComponent(typeof(NetworkPlayer))]
    public class PlayerCombat : NetworkBehaviour
    {
        public const int MaxHealth = 100;

        [Tooltip("Element 0 = Taste 1, Element 1 = Taste 2, Element 2 = Taste 3.")]
        public List<WeaponDefinition> weapons = new List<WeaponDefinition>
        {
            WeaponDefinition.DefaultSniper(),
            WeaponDefinition.DefaultPistol(),
            WeaponDefinition.DefaultKnife(),
        };

        [Header("Waffe in der Ego-Sicht (relativ zur Kamera)")]
        public Vector3 sniperViewOffset = new Vector3(0.19f, -0.2f, 0.3f);
        public Vector3 pistolViewOffset = new Vector3(0.16f, -0.15f, 0.3f);
        public Vector3 knifeViewOffset = new Vector3(0.17f, -0.17f, 0.32f);

        private readonly NetworkVariable<int> m_Health = new NetworkVariable<int>(MaxHealth);
        private readonly NetworkVariable<int> m_Kills = new NetworkVariable<int>(0);
        private readonly NetworkVariable<int> m_Deaths = new NetworkVariable<int>(0);
        private readonly NetworkVariable<int> m_RoundWins = new NetworkVariable<int>(0);
        private readonly NetworkVariable<int> m_WeaponIndex = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private NetworkPlayer m_Player;
        private CharacterController m_Controller;
        private AudioSource m_Audio;

        // Modelle
        private Transform[] m_WorldModels;
        private Transform m_ViewRoot;
        private Transform[] m_ViewModels;

        // Nur beim Besitzer
        private int[] m_Mag;
        private int[] m_Reserve;
        private int m_LastWeapon = 1;
        private float m_NextFireTime;
        private float m_DrawEnd;
        private bool m_Reloading;
        private float m_ReloadStart;
        private float m_ReloadEnd;
        private bool m_Scoped;
        private float m_RescopeAt;
        private bool m_WasLocked;
        private float m_ViewKick;
        private bool m_LastAttackWasAlt;
        private float m_HitMarkerUntil;
        private float m_DamageFlash;
        private readonly List<(string text, float time)> m_KillFeed = new List<(string, float)>();

        // Nur auf dem Server
        private float m_ServerNextFire;

        private WeaponDefinition Current => weapons[Mathf.Clamp(m_WeaponIndex.Value, 0, weapons.Count - 1)];
        public int Health => m_Health.Value;
        public int RoundWins => m_RoundWins.Value;
        public Color TeamColor => OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId
            ? m_Player.hostColor : m_Player.clientColor;

        private void Awake()
        {
            m_Player = GetComponent<NetworkPlayer>();
            m_Controller = GetComponent<CharacterController>();

            // Ältere Prefabs kennen das Messer noch nicht: dann hier ergänzen (auf allen PCs gleich).
            if (!weapons.Exists(w => w.kind == WeaponKind.Knife))
                weapons.Add(WeaponDefinition.DefaultKnife());
        }

        public override void OnNetworkSpawn()
        {
            _ = RoundSystem.Instance; // Rundensystem anlegen (Anzeige oben, auf dem Server auch die Logik)
            BuildWorldModels();
            m_WeaponIndex.OnValueChanged += OnWeaponChanged;
            m_Health.OnValueChanged += OnHealthChanged;
            ShowWorldModel(m_WeaponIndex.Value);

            if (!IsOwner) return;

            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;

            m_Mag = new int[weapons.Count];
            m_Reserve = new int[weapons.Count];
            RefillAmmo();
            BuildViewModels();
            m_Player.RefreshBodyVisibility();
            m_DrawEnd = Time.time + Current.drawTime;
        }

        public override void OnNetworkDespawn()
        {
            m_WeaponIndex.OnValueChanged -= OnWeaponChanged;
            m_Health.OnValueChanged -= OnHealthChanged;
            if (m_ViewRoot != null) Destroy(m_ViewRoot.gameObject);
            if (IsOwner && m_Player != null)
            {
                m_Player.FovOverride = 0f;
                m_Player.SpeedMultiplier = 1f;
                m_Player.LookMultiplier = 1f;
                m_Player.HideCrosshair = false;
            }
        }

        // ================= Besitzer: Eingabe und Schießen =================

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            if (m_ViewRoot == null) BuildViewModels(); // falls die Kamera beim Spawnen noch fehlte

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool control = locked && m_WasLocked; // der Klick, der die Maus einfängt, schießt nicht
            m_WasLocked = locked;

            var def = Current;
            int index = m_WeaponIndex.Value;

            // Waffe wechseln
            if (control)
            {
                if (Weapon1Pressed()) SwitchWeapon(0);
                else if (Weapon2Pressed()) SwitchWeapon(1);
                else if (Weapon3Pressed()) SwitchWeapon(2);
                else if (LastWeaponPressed()) SwitchWeapon(m_LastWeapon);
                else
                {
                    float scroll = ScrollDelta();
                    if (Mathf.Abs(scroll) > 0.01f)
                        SwitchWeapon((index + (scroll > 0f ? 1 : weapons.Count - 1)) % weapons.Count);
                }
                def = Current;
                index = m_WeaponIndex.Value;
            }

            // Nachladen
            if (control && ReloadPressed()) StartReload();
            if (m_Reloading && Time.time >= m_ReloadEnd) FinishReload();

            // Zielfernrohr
            bool ready = !m_Reloading && Time.time >= m_DrawEnd;
            if (def.hasScope && control && ScopePressed() && ready)
            {
                m_Scoped = !m_Scoped;
                m_RescopeAt = 0f;
            }
            if (m_RescopeAt > 0f && Time.time >= m_RescopeAt)
            {
                m_RescopeAt = 0f;
                if (ready && m_Mag[index] > 0) m_Scoped = true;
            }
            if (!def.hasScope || m_Reloading || !locked) m_Scoped = false;

            // Schießen (Messer: Linksklick = Schnitt, Rechtsklick = starker Stich)
            if (control && FirePressed()) TryFire(false);
            else if (control && def.kind == WeaponKind.Knife && ScopePressed()) TryFire(true);

            // Auswirkungen auf Kamera und Laufen
            m_Player.FovOverride = m_Scoped ? def.scopeFov : 0f;
            m_Player.LookMultiplier = m_Scoped ? def.scopeFov / Mathf.Max(m_Player.fieldOfView, 1f) : 1f;
            m_Player.SpeedMultiplier = m_Scoped ? def.scopedMoveSpeedMultiplier : def.moveSpeedMultiplier;
            m_Player.HideCrosshair = def.hasScope; // Sniper hat (wie üblich) kein Fadenkreuz ohne Zielfernrohr

            m_DamageFlash = Mathf.Max(0f, m_DamageFlash - Time.deltaTime);
            UpdateViewModel();
        }

        private void SwitchWeapon(int newIndex)
        {
            if (newIndex < 0 || newIndex >= weapons.Count || newIndex == m_WeaponIndex.Value) return;
            m_LastWeapon = m_WeaponIndex.Value;
            m_WeaponIndex.Value = newIndex;
            m_Reloading = false;
            m_Scoped = false;
            m_RescopeAt = 0f;
            m_DrawEnd = Time.time + weapons[newIndex].drawTime;
        }

        private void StartReload()
        {
            int i = m_WeaponIndex.Value;
            if (m_Reloading || m_Mag[i] >= Current.magazineSize || m_Reserve[i] <= 0) return;
            m_Reloading = true;
            m_ReloadStart = Time.time;
            m_ReloadEnd = Time.time + Current.reloadTime;
            m_Scoped = false;
            m_RescopeAt = 0f;
            m_Audio.PlayOneShot(WeaponSounds.Click, 0.6f * Project1v1.UI.GameSettings.EffectsVolume);
        }

        private void FinishReload()
        {
            int i = m_WeaponIndex.Value;
            int take = Mathf.Min(Current.magazineSize - m_Mag[i], m_Reserve[i]);
            m_Mag[i] += take;
            m_Reserve[i] -= take;
            m_Reloading = false;
            m_Audio.PlayOneShot(WeaponSounds.Click, 0.8f * Project1v1.UI.GameSettings.EffectsVolume);
        }

        private void RefillAmmo()
        {
            for (int i = 0; i < weapons.Count; i++)
            {
                m_Mag[i] = weapons[i].magazineSize;
                m_Reserve[i] = weapons[i].reserveAmmo;
            }
        }

        private void TryFire(bool alt)
        {
            var def = Current;
            int i = m_WeaponIndex.Value;
            bool melee = def.kind == WeaponKind.Knife;
            if (Time.time < m_NextFireTime || Time.time < m_DrawEnd || m_Reloading) return;
            if (!melee && m_Mag[i] <= 0)
            {
                m_Audio.PlayOneShot(WeaponSounds.Click, 0.8f * Project1v1.UI.GameSettings.EffectsVolume);
                m_NextFireTime = Time.time + 0.25f;
                StartReload();
                return;
            }

            var cam = m_Player.ViewCamera;
            if (cam == null) return;

            if (!melee) m_Mag[i]--;
            m_NextFireTime = Time.time + (melee && alt ? def.altFireInterval : def.fireInterval);

            // Zielrichtung: Ego = aus der Kamera. Third Person = vom Kopf auf den Punkt in der Bildmitte.
            Vector3 origin, dir;
            if (m_Player.IsThirdPerson && m_Player.cameraPivot != null)
            {
                float aimRange = Mathf.Max(def.range, 200f); // auch beim Messer weit genug zielen
                Vector3 aimPoint = cam.transform.position + cam.transform.forward * aimRange;
                if (RaycastShot(cam.transform.position, cam.transform.forward, aimRange, out var aimHit))
                    aimPoint = aimHit.point;
                origin = m_Player.cameraPivot.position;
                dir = (aimPoint - origin).normalized;
            }
            else
            {
                origin = cam.transform.position;
                dir = cam.transform.forward;
            }
            dir = ApplySpread(dir, CurrentSpread(def), cam.transform);

            // Sofortige Rückmeldung beim Schützen (der echte Treffer wird auf dem Server berechnet).
            Vector3 end = origin + dir * def.range;
            if (RaycastShot(origin, dir, def.range, out var hit))
            {
                end = hit.point;
                var dummy = hit.collider.GetComponentInParent<TrainingDummy>();
                if (dummy != null)
                {
                    int dmg = ComputeDamage(def, alt, hit.point, dummy.transform, 2f, dir, out bool head);
                    dummy.OnHit(dmg, head);
                    m_HitMarkerUntil = Time.time + 0.15f;
                }
                else if (hit.collider.GetComponentInParent<PlayerCombat>() != null
                         || hit.collider.GetComponentInParent<PracticeBot>() != null)
                {
                    m_HitMarkerUntil = Time.time + 0.15f;
                }
                else if (!melee)
                {
                    WeaponEffects.Impact(hit.point, hit.normal);
                }
            }

            ShootRpc(origin, dir, i, alt);

            Transform muzzle = MuzzleOf(i, firstPerson: !m_Player.IsThirdPerson && !m_Scoped);
            WeaponEffects.Shot(muzzle != null ? muzzle.position : origin, end, def.kind);
            m_Audio.PlayOneShot(WeaponSounds.ShotFor(def.kind), 0.8f * Project1v1.UI.GameSettings.EffectsVolume);

            if (def.recoilKick > 0f) m_Player.AddRecoil(def.recoilKick * (m_Scoped ? 0.5f : 1f));
            m_ViewKick = 1f;
            m_LastAttackWasAlt = alt;

            // Sniper: nach dem Schuss raus aus dem Zielfernrohr, nach dem Repetieren automatisch wieder rein.
            if (def.hasScope && m_Scoped)
            {
                m_Scoped = false;
                m_RescopeAt = m_NextFireTime;
            }
            if (!melee && m_Mag[i] == 0 && m_Reserve[i] > 0) m_RescopeAt = 0f;
        }

        /// <summary>
        /// Schaden eines Treffers. Kopfschuss über die Trefferhöhe am Körper,
        /// beim Messer stattdessen Bonus für Treffer von hinten.
        /// </summary>
        private static int ComputeDamage(WeaponDefinition def, bool alt, Vector3 hitPoint, Transform target,
                                         float targetHeight, Vector3 shotDir, out bool special)
        {
            if (def.kind == WeaponKind.Knife)
            {
                float baseDamage = alt ? def.altDamage : def.damage;
                Vector3 flatDir = shotDir;
                flatDir.y = 0f;
                // Von hinten: Schlagrichtung zeigt in dieselbe Richtung wie der Blick des Getroffenen.
                special = flatDir.sqrMagnitude > 0.001f && Vector3.Dot(target.forward, flatDir.normalized) > 0.5f;
                return Mathf.RoundToInt(baseDamage * (special ? def.backstabMultiplier : 1f));
            }
            special = hitPoint.y - target.position.y > targetHeight * 0.78f;
            return Mathf.RoundToInt(def.damage * (special ? def.headshotMultiplier : 1f));
        }

        private float CurrentSpread(WeaponDefinition def)
        {
            float spread = def.hasScope && !m_Scoped ? def.unscopedSpread : def.baseSpread;
            spread += def.movingSpread * Mathf.Clamp01(m_Player.HorizontalSpeed / Mathf.Max(m_Player.walkSpeed, 0.1f));
            if (!m_Player.IsGrounded) spread += def.airSpread;
            if (m_Player.IsCrouching) spread *= def.crouchSpreadFactor;
            return spread;
        }

        private static Vector3 ApplySpread(Vector3 dir, float spreadDegrees, Transform cam)
        {
            if (spreadDegrees <= 0f) return dir;
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
            return (dir + cam.right * r.x + cam.up * r.y).normalized;
        }

        /// <summary>Nächster Treffer entlang des Strahls, ohne den eigenen Spieler.</summary>
        private bool RaycastShot(Vector3 origin, Vector3 dir, float range, out RaycastHit best)
        {
            best = default(RaycastHit);
            float bestDist = float.MaxValue;
            foreach (var h in Physics.RaycastAll(origin, dir, range, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == m_Controller || h.distance >= bestDist) continue;
                best = h;
                bestDist = h.distance;
            }
            return bestDist < float.MaxValue;
        }

        // ================= Server: Treffer prüfen und Schaden =================

        [Rpc(SendTo.Server)]
        private void ShootRpc(Vector3 origin, Vector3 dir, int weaponIndex, bool alt)
        {
            if (weaponIndex < 0 || weaponIndex >= weapons.Count) return;
            var def = weapons[weaponIndex];
            alt = alt && def.kind == WeaponKind.Knife;

            // Einfache Prüfungen gegen Schummeln: nicht zu schnell schießen, Startpunkt nahe am Spieler.
            if (Time.time < m_ServerNextFire) return;
            m_ServerNextFire = Time.time + (alt ? def.altFireInterval : def.fireInterval) * 0.75f;
            if ((origin - (transform.position + Vector3.up * 1.5f)).sqrMagnitude > 6f * 6f) return;
            dir.Normalize();

            Vector3 end = origin + dir * def.range;
            if (RaycastShot(origin, dir, def.range, out var hit))
            {
                end = hit.point;
                var bot = hit.collider.GetComponentInParent<PracticeBot>();
                var target = hit.collider.GetComponentInParent<PlayerCombat>();
                if (bot != null)
                {
                    int damage = ComputeDamage(def, alt, hit.point, bot.transform, 2f, dir, out bool special);
                    bot.ServerTakeDamage(damage, this, special, weaponIndex);
                }
                else if (target != null && target != this)
                {
                    int damage = ComputeDamage(def, alt, hit.point, target.transform,
                                               target.m_Player.CurrentHeight, dir, out bool special);
                    target.ApplyDamageServer(damage, this, special, weaponIndex);
                }
            }

            ShotFxRpc(origin, end, weaponIndex);
        }

        private void ApplyDamageServer(int damage, PlayerCombat attacker, bool headshot, int weaponIndex)
        {
            if (!RoundSystem.Instance.DamageAllowed) return; // Pause zwischen den Runden
            int hp = m_Health.Value - damage;
            if (hp > 0)
            {
                m_Health.Value = hp;
                return;
            }

            // Tot: zählen, allen melden, Leben auffüllen und beim Getroffenen respawnen.
            m_Deaths.Value++;
            if (attacker != null && attacker != this) attacker.m_Kills.Value++;
            m_Health.Value = MaxHealth;
            KillFeedRpc(attacker != null ? attacker.OwnerClientId : PracticeBot.BotId, OwnerClientId, headshot, weaponIndex);
            DiedRpc();
            RoundSystem.Instance.ServerOnKill(this, attacker);
        }

        // ================= Übungs-Bot (nur auf dem Host) =================

        /// <summary>Der Bot trifft diesen Spieler (attacker = null heißt: der Bot).</summary>
        public void ServerTakeBotDamage(int damage, bool headshot, int weaponIndex)
            => ApplyDamageServer(damage, null, headshot, weaponIndex);

        public void ServerAddKill() => m_Kills.Value++;

        public void ServerAnnounceKill(ulong killerId, ulong victimId, bool special, int weaponIndex)
            => KillFeedRpc(killerId, victimId, special, weaponIndex);

        public int IndexOfKind(WeaponKind kind) => weapons.FindIndex(w => w.kind == kind);

        // ================= Runden (vom RoundSystem auf dem Server aufgerufen) =================

        public void ServerAddRoundWin() => m_RoundWins.Value++;
        public void ServerResetRoundWins() => m_RoundWins.Value = 0;

        /// <summary>Neue Runde: volles Leben, zurück zum Spawn, volle Munition.</summary>
        public void ServerResetForRound()
        {
            m_Health.Value = MaxHealth;
            DiedRpc();
        }

        public void BroadcastRoundState(int phase, int round, ulong winnerId, float duration)
            => RoundStateRpc(phase, round, winnerId, duration);

        [Rpc(SendTo.Everyone)]
        private void RoundStateRpc(int phase, int round, ulong winnerId, float duration)
        {
            RoundSystem.Instance.ApplyState((RoundPhase)phase, round, winnerId, duration);
        }

        // ================= RPCs an die Clients =================

        /// <summary>Alle anderen sehen und hören den Schuss.</summary>
        [Rpc(SendTo.NotOwner)]
        private void ShotFxRpc(Vector3 origin, Vector3 end, int weaponIndex)
        {
            if (weaponIndex < 0 || weaponIndex >= weapons.Count) return;
            var kind = weapons[weaponIndex].kind;
            Transform muzzle = MuzzleOf(weaponIndex, firstPerson: false);
            Vector3 start = muzzle != null ? muzzle.position : origin;
            WeaponEffects.Shot(start, end, kind);
            if (kind != WeaponKind.Knife && (end - origin).sqrMagnitude < weapons[weaponIndex].range * weapons[weaponIndex].range * 0.98f)
                WeaponEffects.Impact(end, -(end - origin).normalized);
            AudioSource.PlayClipAtPoint(WeaponSounds.ShotFor(kind), start, Project1v1.UI.GameSettings.EffectsVolume);
        }

        [Rpc(SendTo.Owner)]
        private void DiedRpc()
        {
            m_Player.RespawnAtSpawn();
            RefillAmmo();
            m_Reloading = false;
            m_Scoped = false;
            m_RescopeAt = 0f;
            m_DrawEnd = Time.time + Current.drawTime;
        }

        [Rpc(SendTo.Everyone)]
        private void KillFeedRpc(ulong killerId, ulong victimId, bool headshot, int weaponIndex)
        {
            string weaponName = weaponIndex >= 0 && weaponIndex < weapons.Count ? weapons[weaponIndex].displayName : "?";
            string text = killerId == victimId
                ? $"{NameOf(victimId)} hat sich selbst erwischt"
                : $"{NameOf(killerId)}  [{weaponName}]  {NameOf(victimId)}{(headshot ? (weaponName == "Messer" ? "  (von hinten)" : "  (Kopfschuss)") : "")}";

            // Die Meldung beim eigenen Spieler anzeigen (dort wird das HUD gezeichnet).
            foreach (var combat in FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None))
                if (combat.IsOwner) combat.AddKillFeed(text);
        }

        private void AddKillFeed(string text)
        {
            m_KillFeed.Add((text, Time.time));
            if (m_KillFeed.Count > 5) m_KillFeed.RemoveAt(0);
        }

        private string NameOf(ulong clientId)
        {
            if (clientId == PracticeBot.BotId) return "Bot";
            string role = clientId == Unity.Netcode.NetworkManager.ServerClientId ? "Host" : "Client";
            return clientId == NetworkManager.LocalClientId ? $"Du ({role})" : role;
        }

        private void OnHealthChanged(int previous, int current)
        {
            if (IsOwner && current < previous) m_DamageFlash = 0.5f;
        }

        // ================= Modelle =================

        private void BuildWorldModels()
        {
            m_WorldModels = new Transform[weapons.Count];
            Transform anchor = m_Player.WeaponAnchor != null ? m_Player.WeaponAnchor : transform;
            for (int i = 0; i < weapons.Count; i++)
            {
                m_WorldModels[i] = WeaponModelBuilder.Build(weapons[i].kind, anchor);
                m_WorldModels[i].gameObject.SetActive(false);
            }
        }

        private void BuildViewModels()
        {
            var cam = m_Player.ViewCamera != null ? m_Player.ViewCamera : Camera.main;
            if (cam == null || m_ViewRoot != null) return;

            m_ViewRoot = new GameObject("Waffe (Ego-Sicht)").transform;
            m_ViewRoot.SetParent(cam.transform, false);
            m_ViewModels = new Transform[weapons.Count];
            var glove = new Color(0.1f, 0.1f, 0.1f);
            var sleeve = new Color(0.33f, 0.36f, 0.3f);
            for (int i = 0; i < weapons.Count; i++)
            {
                var holder = new GameObject(weapons[i].displayName).transform;
                holder.SetParent(m_ViewRoot, false);
                WeaponModelBuilder.Build(weapons[i].kind, holder);
                // Hand und Ärmel, die die Waffe halten
                BlockModel.Box(holder, "Hand", new Vector3(0.005f, -0.035f, -0.02f), new Vector3(0.07f, 0.07f, 0.09f), glove);
                BlockModel.Box(holder, "Aermel", new Vector3(0.02f, -0.07f, -0.2f), new Vector3(0.085f, 0.085f, 0.28f), sleeve, new Vector3(-10f, 0f, 0f));
                foreach (var r in holder.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_ViewModels[i] = holder;
            }
            ShowViewModel(m_WeaponIndex.Value);
        }

        private void OnWeaponChanged(int previous, int current)
        {
            ShowWorldModel(current);
            if (IsOwner) ShowViewModel(current);
        }

        private void ShowWorldModel(int index)
        {
            if (m_WorldModels == null) return;
            for (int i = 0; i < m_WorldModels.Length; i++)
                if (m_WorldModels[i] != null) m_WorldModels[i].gameObject.SetActive(i == index);
            if (IsOwner) m_Player.RefreshBodyVisibility();
        }

        private void ShowViewModel(int index)
        {
            if (m_ViewModels == null) return;
            for (int i = 0; i < m_ViewModels.Length; i++)
                if (m_ViewModels[i] != null) m_ViewModels[i].gameObject.SetActive(i == index);
        }

        private Transform MuzzleOf(int index, bool firstPerson)
        {
            var models = firstPerson ? m_ViewModels : m_WorldModels;
            if (models == null || index < 0 || index >= models.Length || models[index] == null) return null;
            foreach (var t in models[index].GetComponentsInChildren<Transform>())
                if (t.name == WeaponModelBuilder.MuzzleName) return t;
            return null;
        }

        private void UpdateViewModel()
        {
            if (m_ViewRoot == null) return;
            bool visible = !m_Player.IsThirdPerson && !m_Scoped;
            if (m_ViewRoot.gameObject.activeSelf != visible) m_ViewRoot.gameObject.SetActive(visible);
            if (!visible) return;

            var def = Current;
            float dt = Time.deltaTime;
            m_ViewKick = Mathf.Lerp(m_ViewKick, 0f, dt * 12f);

            // Absenken beim Ziehen und Nachladen
            float lower = 0f, tilt = 0f;
            if (Time.time < m_DrawEnd)
                lower = Mathf.Clamp01((m_DrawEnd - Time.time) / Mathf.Max(def.drawTime, 0.01f));
            if (m_Reloading)
            {
                float t = Mathf.InverseLerp(m_ReloadStart, m_ReloadEnd, Time.time);
                float k = Mathf.Sin(t * Mathf.PI); // runter und wieder hoch
                lower = Mathf.Max(lower, k * 0.6f);
                tilt = k * 35f;
            }

            // Leichtes Wippen beim Laufen
            float speed01 = Mathf.Clamp01(m_Player.HorizontalSpeed / Mathf.Max(m_Player.walkSpeed, 0.1f));
            float bobT = Time.time * 9f;
            Vector3 bob = m_Player.IsGrounded
                ? new Vector3(Mathf.Cos(bobT) * 0.006f, Mathf.Abs(Mathf.Sin(bobT)) * 0.008f, 0f) * speed01
                : Vector3.zero;

            Vector3 offset = def.kind == WeaponKind.Sniper ? sniperViewOffset
                : (def.kind == WeaponKind.Knife ? knifeViewOffset : pistolViewOffset);
            if (def.kind == WeaponKind.Knife)
            {
                // Messer: Schnitt quer (Linksklick) oder Stich nach vorne (Rechtsklick).
                float k = m_ViewKick;
                Vector3 move = m_LastAttackWasAlt ? new Vector3(-0.05f, 0.02f, 0.12f) * k : new Vector3(-0.12f, 0.03f, 0.05f) * k;
                m_ViewRoot.localPosition = offset + bob + move + new Vector3(0f, -0.25f * lower, 0f);
                m_ViewRoot.localRotation = m_LastAttackWasAlt
                    ? Quaternion.Euler(-15f * k + 30f * lower, -10f * k, 0f)
                    : Quaternion.Euler(10f * k + 30f * lower, -50f * k, -40f * k);
            }
            else
            {
                m_ViewRoot.localPosition = offset + bob + new Vector3(0f, -0.25f * lower, -0.06f * m_ViewKick);
                m_ViewRoot.localRotation = Quaternion.Euler(-10f * m_ViewKick + 30f * lower + tilt, 0f, -tilt * 0.5f);
            }
        }

        // ================= HUD =================

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner) return;
            var def = Current;
            int i = Mathf.Clamp(m_WeaponIndex.Value, 0, weapons.Count - 1);
            float w = Screen.width, h = Screen.height, cx = w * 0.5f, cy = h * 0.5f;

            // Zielfernrohr
            if (m_Scoped) DrawScopeOverlay(w, h, cx, cy);

            // Roter Rand bei Schaden
            if (m_DamageFlash > 0f)
            {
                DrawRect(new Rect(0, 0, w, h), new Color(0.8f, 0f, 0f, m_DamageFlash * 0.5f));
            }

            // Treffer-Markierung
            if (Time.time < m_HitMarkerUntil)
            {
                var c = new Color(1f, 1f, 1f, 0.95f);
                for (int s = 0; s < 4; s++)
                {
                    float dx = (s % 2 == 0 ? -1 : 1) * 9f, dy = (s < 2 ? -1 : 1) * 9f;
                    DrawRect(new Rect(cx + dx - 2f, cy + dy - 2f, 4f, 4f), c);
                    DrawRect(new Rect(cx + dx * 0.6f - 1.5f, cy + dy * 0.6f - 1.5f, 3f, 3f), c);
                }
            }

            var big = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
            var small = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            var right = new GUIStyle(big) { alignment = TextAnchor.LowerRight };

            // Leben unten links, Munition unten rechts
            int hp = m_Health.Value;
            var old = GUI.color;
            GUI.color = hp > 50 ? Color.white : (hp > 25 ? new Color(1f, 0.8f, 0.3f) : new Color(1f, 0.35f, 0.3f));
            GUI.Label(new Rect(20f, h - 75f, 250f, 40f), $"+ {hp}", big);
            GUI.color = old;

            bool melee = def.kind == WeaponKind.Knife;
            string ammo = m_Mag != null && !melee ? $"{m_Mag[i]} / {m_Reserve[i]}" : "";
            GUI.Label(new Rect(w - 320f, h - 80f, 300f, 40f), ammo, right);
            string status = melee ? "Links: Schnitt  Rechts: Stich  (+10% Tempo)"
                : (m_Reloading ? "Nachladen ..." : (m_Mag != null && m_Mag[i] == 0 ? "Leer - R drücken" : ""));
            GUI.Label(new Rect(w - 320f, h - 110f, 300f, 30f), $"{def.displayName}  {status}",
                new GUIStyle(small) { alignment = TextAnchor.LowerRight });

            // Kills und Tode oben in der Mitte
            GUI.Label(new Rect(cx - 100f, 56f, 200f, 25f), $"Kills {m_Kills.Value}   Tode {m_Deaths.Value}",
                new GUIStyle(small) { alignment = TextAnchor.UpperCenter });

            // Kill-Meldungen oben rechts
            float y = 10f;
            for (int k = m_KillFeed.Count - 1; k >= 0; k--)
            {
                if (Time.time - m_KillFeed[k].time > 6f) continue;
                GUI.Label(new Rect(w - 520f, y, 500f, 24f), m_KillFeed[k].text, new GUIStyle(small) { alignment = TextAnchor.UpperRight });
                y += 22f;
            }
        }

        private static void DrawScopeOverlay(float w, float h, float cx, float cy)
        {
            float size = h; // runder Ausschnitt in Bildhöhe
            float left = cx - size * 0.5f;
            var black = Color.black;
            DrawRect(new Rect(0, 0, left + 1f, h), black);
            DrawRect(new Rect(left + size - 1f, 0, w - (left + size) + 1f, h), black);
            var old = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(left, 0f, size, size), WeaponEffects.ScopeMask);
            GUI.color = old;
            // Fadenkreuz über das ganze Bild
            DrawRect(new Rect(0, cy - 0.5f, w, 1f), black);
            DrawRect(new Rect(cx - 0.5f, 0, 1f, h), black);
        }

        private static void DrawRect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        // ================= Eingabe =================
#if ENABLE_INPUT_SYSTEM
        private static bool FirePressed() => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        private static bool ScopePressed() => Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
        private static bool ReloadPressed() => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        private static bool Weapon1Pressed() => Keyboard.current != null && Keyboard.current.digit1Key.wasPressedThisFrame;
        private static bool Weapon2Pressed() => Keyboard.current != null && Keyboard.current.digit2Key.wasPressedThisFrame;
        private static bool Weapon3Pressed() => Keyboard.current != null && Keyboard.current.digit3Key.wasPressedThisFrame;
        private static bool LastWeaponPressed() => Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
        private static float ScrollDelta() => Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#else
        private static bool FirePressed() => Input.GetMouseButtonDown(0);
        private static bool ScopePressed() => Input.GetMouseButtonDown(1);
        private static bool ReloadPressed() => Input.GetKeyDown(KeyCode.R);
        private static bool Weapon1Pressed() => Input.GetKeyDown(KeyCode.Alpha1);
        private static bool Weapon2Pressed() => Input.GetKeyDown(KeyCode.Alpha2);
        private static bool Weapon3Pressed() => Input.GetKeyDown(KeyCode.Alpha3);
        private static bool LastWeaponPressed() => Input.GetKeyDown(KeyCode.Q);
        private static float ScrollDelta() => Input.mouseScrollDelta.y;
#endif
    }
}
