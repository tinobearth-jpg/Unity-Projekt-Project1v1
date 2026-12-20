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
    /// Tasten: Linksklick schießen (bei Sturmgewehr/MP gedrückt halten), Rechtsklick Zielfernrohr
    /// bzw. starker Schlag, R nachladen, Q/Mausrad Waffe wechseln.
    /// In einer Runde: Taste 1 (oder 2) = Rundenwaffe, Taste 3 = Messer. Beim Aufwärmen: Tasten 1-9 = alle Waffen.
    /// Der Test-Bot (Taste B) wird nur lokal getroffen.
    /// </summary>
    [RequireComponent(typeof(NetworkPlayer))]
    public class PlayerCombat : NetworkBehaviour
    {
        public const int MaxHealth = 100;

        /// <summary>
        /// Alle Waffen, direkt aus dem Code (<see cref="WeaponCatalog"/>). Nicht im Inspector gespeichert,
        /// damit beide PCs immer dieselbe Liste haben und neue Werte sofort gelten.
        /// </summary>
        [System.NonSerialized] public List<WeaponDefinition> weapons = WeaponCatalog.Create();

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
        private int m_BurstCount;
        private float m_LastShotTime;

        // Repetieren (Sniper, Scout) und Schlitten (Pistole) in der Ego-Sicht
        private Transform[] m_ViewBolts, m_ViewSlides;
        private Vector3[] m_BoltBasePos, m_SlideBasePos;
        private Quaternion[] m_BoltBaseRot;
        private float m_BoltCycleStart = -1f, m_BoltCycleEnd;
        private int m_BoltSoundStage;
        private int m_SeenRoundWeapon = -2;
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
            if (weapons == null || weapons.Count == 0) weapons = WeaponCatalog.Create();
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

            // Neue Rundenwaffe? Dann sofort in die Hand nehmen. Nicht erlaubte Waffe? Wechseln.
            var rounds = RoundSystem.Instance;
            int roundWeapon = rounds.RoundWeapon;
            if (roundWeapon != m_SeenRoundWeapon)
            {
                m_SeenRoundWeapon = roundWeapon;
                if (roundWeapon >= 0 && roundWeapon < weapons.Count)
                {
                    m_LastWeapon = WeaponCatalog.KnifeIndex;
                    ForceWeapon(roundWeapon);
                }
            }
            else if (!rounds.IsWeaponAllowed(index))
            {
                ForceWeapon(roundWeapon >= 0 && roundWeapon < weapons.Count ? roundWeapon : 1);
            }
            def = Current;
            index = m_WeaponIndex.Value;

            // Waffe wechseln
            if (control)
            {
                int pressed = DigitPressed();
                if (pressed >= 0)
                {
                    if (roundWeapon >= 0)
                        SwitchWeapon(pressed == 2 ? WeaponCatalog.KnifeIndex : (pressed <= 1 ? roundWeapon : -1));
                    else
                        SwitchWeapon(pressed);
                }
                else if (LastWeaponPressed()) SwitchWeapon(m_LastWeapon);
                else
                {
                    float scroll = ScrollDelta();
                    if (Mathf.Abs(scroll) > 0.01f) SwitchWeapon(NextAllowed(index, scroll > 0f ? 1 : -1));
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

            // Schießen (Messer/Katana: Linksklick = Schnitt, Rechtsklick = starker Schlag)
            if (control && (def.automatic ? FireHeld() : FirePressed())) TryFire(false);
            else if (control && def.isMelee && ScopePressed()) TryFire(true);

            // Auswirkungen auf Kamera und Laufen
            m_Player.FovOverride = m_Scoped ? def.scopeFov : 0f;
            m_Player.LookMultiplier = m_Scoped ? def.scopeFov / Mathf.Max(m_Player.fieldOfView, 1f) : 1f;
            m_Player.SpeedMultiplier = m_Scoped ? def.scopedMoveSpeedMultiplier : def.moveSpeedMultiplier;
            m_Player.HideCrosshair = m_Scoped; // No-Scope: Fadenkreuz bleibt, der Schuss geht genau dorthin

            m_DamageFlash = Mathf.Max(0f, m_DamageFlash - Time.deltaTime);
            UpdateBoltSounds();
            UpdateViewModel();
        }

        private void SwitchWeapon(int newIndex)
        {
            if (newIndex < 0 || newIndex >= weapons.Count || newIndex == m_WeaponIndex.Value) return;
            if (!RoundSystem.Instance.IsWeaponAllowed(newIndex)) return;
            ForceWeapon(newIndex);
        }

        private void ForceWeapon(int newIndex)
        {
            if (newIndex < 0 || newIndex >= weapons.Count || newIndex == m_WeaponIndex.Value) return;
            if (RoundSystem.Instance.IsWeaponAllowed(m_WeaponIndex.Value)) m_LastWeapon = m_WeaponIndex.Value;
            m_WeaponIndex.Value = newIndex;
            m_Reloading = false;
            m_Scoped = false;
            m_RescopeAt = 0f;
            m_BoltCycleStart = -1f;
            m_DrawEnd = Time.time + weapons[newIndex].drawTime;
        }

        /// <summary>Nächste erlaubte Waffe beim Mausrad (vorwärts oder rückwärts).</summary>
        private int NextAllowed(int from, int step)
        {
            int n = weapons.Count;
            for (int k = 1; k < n; k++)
            {
                int i = ((from + step * k) % n + n) % n;
                if (RoundSystem.Instance.IsWeaponAllowed(i)) return i;
            }
            return from;
        }

        private void StartReload()
        {
            int i = m_WeaponIndex.Value;
            if (!Current.UsesAmmo) return;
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
            bool melee = def.isMelee;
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

            // Dauerfeuer: jede weitere Kugel streut etwas mehr (kurz loslassen = wieder genau).
            m_BurstCount = Time.time - m_LastShotTime < def.fireInterval * 1.8f ? m_BurstCount + 1 : 0;
            m_LastShotTime = Time.time;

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
            dir = ApplySpread(dir, CurrentSpread(def) + def.burstSpread * Mathf.Min(m_BurstCount, 10), Random.insideUnitCircle);
            int seed = Random.Range(1, int.MaxValue);

            // Sofortige Rückmeldung beim Schützen (der echte Treffer wird auf dem Server berechnet).
            Transform muzzle = MuzzleOf(i, firstPerson: !m_Player.IsThirdPerson && !m_Scoped);
            Vector3 muzzlePos = muzzle != null ? muzzle.position : origin;
            var dummyDamage = 0;
            bool dummyHead = false;
            TrainingDummy hitDummy = null;
            foreach (var pelletDir in PelletDirections(def, dir, seed))
            {
                Vector3 end = origin + pelletDir * def.range;
                if (RaycastShot(origin, pelletDir, def.range, out var hit))
                {
                    end = hit.point;
                    var dummy = hit.collider.GetComponentInParent<TrainingDummy>();
                    if (dummy != null)
                    {
                        dummyDamage += ComputeDamage(def, alt, hit.point, dummy.transform, 2f, pelletDir, out bool head);
                        dummyHead |= head;
                        hitDummy = dummy;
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
                WeaponEffects.Shot(muzzlePos, end, def.kind);
            }
            if (hitDummy != null) hitDummy.OnHit(dummyDamage, dummyHead);

            ShootRpc(origin, dir, i, alt, seed);
            m_Audio.PlayOneShot(WeaponSounds.ShotFor(def.kind), 0.8f * Project1v1.UI.GameSettings.EffectsVolume);

            if (def.recoilKick > 0f) m_Player.AddRecoil(def.recoilKick * (m_Scoped ? 0.5f : 1f));
            m_ViewKick = 1f;
            m_LastAttackWasAlt = alt;

            // Repetierer: nach dem Schuss Kammerstängel hoch, zurück, vor, runter (bis der nächste Schuss geht).
            if (def.kind == WeaponKind.Sniper || def.kind == WeaponKind.Scout)
            {
                m_BoltCycleStart = Time.time + 0.12f;
                m_BoltCycleEnd = Mathf.Max(m_BoltCycleStart + 0.4f, m_NextFireTime - 0.1f);
                m_BoltSoundStage = 0;
            }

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
            if (def.isMelee)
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

        /// <summary>Lenkt die Richtung um höchstens spreadDegrees ab (r = Punkt im Einheitskreis).</summary>
        private static Vector3 ApplySpread(Vector3 dir, float spreadDegrees, Vector2 r)
        {
            if (spreadDegrees <= 0f) return dir;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(dir, right);
            r *= Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
            return (dir + right * r.x + up * r.y).normalized;
        }

        /// <summary>
        /// Richtungen aller Kugeln eines Schusses. Schrotflinte: mehrere Kugeln, verteilt mit einem Zufalls-Startwert,
        /// den Schütze und Server teilen. So treffen auf beiden PCs genau dieselben Kugeln.
        /// </summary>
        private static List<Vector3> PelletDirections(WeaponDefinition def, Vector3 dir, int seed)
        {
            var list = new List<Vector3>();
            if (def.pellets <= 1)
            {
                list.Add(dir);
                return list;
            }
            var rng = new System.Random(seed);
            list.Add(dir); // eine Kugel geht immer genau in die Mitte
            for (int p = 1; p < def.pellets; p++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius = Mathf.Sqrt((float)rng.NextDouble());
                var r = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                list.Add(ApplySpread(dir, def.pelletSpread, r));
            }
            return list;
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
        private void ShootRpc(Vector3 origin, Vector3 dir, int weaponIndex, bool alt, int seed)
        {
            if (weaponIndex < 0 || weaponIndex >= weapons.Count) return;
            if (!RoundSystem.Instance.IsWeaponAllowed(weaponIndex)) return; // nicht die Waffe dieser Runde
            var def = weapons[weaponIndex];
            alt = alt && def.isMelee;

            // Einfache Prüfungen gegen Schummeln: nicht zu schnell schießen, Startpunkt nahe am Spieler.
            if (Time.time < m_ServerNextFire) return;
            m_ServerNextFire = Time.time + (alt ? def.altFireInterval : def.fireInterval) * 0.75f;
            if ((origin - (transform.position + Vector3.up * 1.5f)).sqrMagnitude > 6f * 6f) return;
            dir.Normalize();

            // Schaden aller Kugeln pro Ziel zusammenzählen (Schrotflinte), dann einmal anwenden.
            PracticeBot hitBot = null;
            PlayerCombat hitPlayer = null;
            int botDamage = 0, playerDamage = 0;
            bool botSpecial = false, playerSpecial = false;
            foreach (var pelletDir in PelletDirections(def, dir, seed))
            {
                if (!RaycastShot(origin, pelletDir, def.range, out var hit)) continue;
                var bot = hit.collider.GetComponentInParent<PracticeBot>();
                var target = hit.collider.GetComponentInParent<PlayerCombat>();
                if (bot != null)
                {
                    botDamage += ComputeDamage(def, alt, hit.point, bot.transform, 2f, pelletDir, out bool special);
                    botSpecial |= special;
                    hitBot = bot;
                }
                else if (target != null && target != this)
                {
                    playerDamage += ComputeDamage(def, alt, hit.point, target.transform,
                                                  target.m_Player.CurrentHeight, pelletDir, out bool special);
                    playerSpecial |= special;
                    hitPlayer = target;
                }
            }
            if (hitBot != null) hitBot.ServerTakeDamage(botDamage, this, botSpecial, weaponIndex);
            if (hitPlayer != null) hitPlayer.ApplyDamageServer(playerDamage, this, playerSpecial, weaponIndex);

            ShotFxRpc(origin, dir, weaponIndex, seed);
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

        public void BroadcastRoundState(int phase, int round, ulong winnerId, float duration, int roundWeapon)
            => RoundStateRpc(phase, round, winnerId, duration, roundWeapon);

        [Rpc(SendTo.Everyone)]
        private void RoundStateRpc(int phase, int round, ulong winnerId, float duration, int roundWeapon)
        {
            RoundSystem.Instance.ApplyState((RoundPhase)phase, round, winnerId, duration, roundWeapon);
        }

        // ================= RPCs an die Clients =================

        /// <summary>Alle anderen sehen und hören den Schuss (Kugelwege werden hier aus dem Startwert nachgerechnet).</summary>
        [Rpc(SendTo.NotOwner)]
        private void ShotFxRpc(Vector3 origin, Vector3 dir, int weaponIndex, int seed)
        {
            if (weaponIndex < 0 || weaponIndex >= weapons.Count) return;
            var def = weapons[weaponIndex];
            Transform muzzle = MuzzleOf(weaponIndex, firstPerson: false);
            Vector3 start = muzzle != null ? muzzle.position : origin;
            foreach (var pelletDir in PelletDirections(def, dir.normalized, seed))
            {
                Vector3 end = origin + pelletDir * def.range;
                if (RaycastShot(origin, pelletDir, def.range, out var hit))
                {
                    end = hit.point;
                    bool hitBody = hit.collider.GetComponentInParent<PlayerCombat>() != null
                                   || hit.collider.GetComponentInParent<PracticeBot>() != null;
                    if (!def.isMelee && !hitBody) WeaponEffects.Impact(hit.point, hit.normal);
                }
                WeaponEffects.Shot(start, end, def.kind);
            }
            AudioSource.PlayClipAtPoint(WeaponSounds.ShotFor(def.kind), start, Project1v1.UI.GameSettings.EffectsVolume);
        }

        [Rpc(SendTo.Owner)]
        private void DiedRpc()
        {
            m_Player.RespawnAtSpawn();
            RefillAmmo();
            m_Reloading = false;
            m_Scoped = false;
            m_RescopeAt = 0f;
            m_BurstCount = 0;
            m_DrawEnd = Time.time + Current.drawTime;
        }

        [Rpc(SendTo.Everyone)]
        private void KillFeedRpc(ulong killerId, ulong victimId, bool headshot, int weaponIndex)
        {
            bool valid = weaponIndex >= 0 && weaponIndex < weapons.Count;
            string weaponName = valid ? weapons[weaponIndex].displayName : "?";
            bool meleeKill = valid && weapons[weaponIndex].isMelee;
            string text = killerId == victimId
                ? $"{NameOf(victimId)} hat sich selbst erwischt"
                : $"{NameOf(killerId)}  [{weaponName}]  {NameOf(victimId)}{(headshot ? (meleeKill ? "  (von hinten)" : "  (Kopfschuss)") : "")}";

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
            m_ViewBolts = new Transform[weapons.Count];
            m_ViewSlides = new Transform[weapons.Count];
            m_BoltBasePos = new Vector3[weapons.Count];
            m_SlideBasePos = new Vector3[weapons.Count];
            m_BoltBaseRot = new Quaternion[weapons.Count];
            var glove = new Color(0.1f, 0.1f, 0.1f);
            var sleeve = new Color(0.33f, 0.36f, 0.3f);
            for (int i = 0; i < weapons.Count; i++)
            {
                var holder = new GameObject(weapons[i].displayName).transform;
                holder.SetParent(m_ViewRoot, false);
                WeaponModelBuilder.Build(weapons[i].kind, holder);
                BuildViewHand(holder, glove, sleeve);
                foreach (var t in holder.GetComponentsInChildren<Transform>())
                {
                    if (t.name == WeaponModelBuilder.BoltName && m_ViewBolts[i] == null)
                    {
                        m_ViewBolts[i] = t;
                        m_BoltBasePos[i] = t.localPosition;
                        m_BoltBaseRot[i] = t.localRotation;
                    }
                    else if (t.name == WeaponModelBuilder.SlideName && m_ViewSlides[i] == null)
                    {
                        m_ViewSlides[i] = t;
                        m_SlideBasePos[i] = t.localPosition;
                    }
                }
                foreach (var r in holder.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_ViewModels[i] = holder;
            }
            ShowViewModel(m_WeaponIndex.Value);
        }

        /// <summary>Handschuh mit Fingern, Ärmel mit Bündchen und Uhr: hält die Waffe in der Ego-Sicht.</summary>
        private static void BuildViewHand(Transform holder, Color glove, Color sleeve)
        {
            var knuckle = glove * 1.4f;
            knuckle.a = 1f;
            BlockModel.Box(holder, "Hand", new Vector3(0.005f, -0.035f, -0.02f), new Vector3(0.068f, 0.07f, 0.085f), glove, Surface.Rubber);
            BlockModel.Box(holder, "Handruecken_Schutz", new Vector3(0.037f, -0.03f, -0.015f), new Vector3(0.008f, 0.05f, 0.06f), knuckle, Surface.Plastic);
            for (int f = 0; f < 3; f++)
                BlockModel.Box(holder, "Finger", new Vector3(-0.03f, -0.02f - f * 0.02f, 0.005f), new Vector3(0.022f, 0.017f, 0.04f), glove, Surface.Rubber);
            BlockModel.Box(holder, "Daumen", new Vector3(-0.028f, 0.005f, -0.01f), new Vector3(0.02f, 0.02f, 0.05f), glove, Surface.Rubber, new Vector3(0f, 20f, 0f));
            BlockModel.RoundLimb(holder, "Unterarm", new Vector3(0.01f, -0.045f, -0.06f), new Vector3(0.03f, -0.09f, -0.3f), 0.075f, sleeve, Surface.Cloth);
            BlockModel.Cylinder(holder, "Buendchen", new Vector3(0.012f, -0.05f, -0.08f), 0.078f, 0.03f, glove, Surface.Rubber, new Vector3(-10f, 0f, 0f));
            BlockModel.Box(holder, "Uhr", new Vector3(0.012f, -0.012f, -0.1f), new Vector3(0.035f, 0.012f, 0.035f), new Color(0.08f, 0.08f, 0.09f), Surface.Plastic, new Vector3(-10f, 0f, 0f));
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

        /// <summary>Fortschritt des Repetierens 0..1, oder -1 wenn gerade nicht repetiert wird.</summary>
        private float BoltCycle()
        {
            if (m_BoltCycleStart < 0f || Time.time < m_BoltCycleStart) return -1f;
            if (Time.time >= m_BoltCycleEnd)
            {
                m_BoltCycleStart = -1f;
                return -1f;
            }
            return Mathf.InverseLerp(m_BoltCycleStart, m_BoltCycleEnd, Time.time);
        }

        private void UpdateBoltSounds()
        {
            float c = BoltCycle();
            if (c < 0f || m_Audio == null) return;
            float vol = 0.7f * Project1v1.UI.GameSettings.EffectsVolume;
            if (m_BoltSoundStage == 0 && c >= 0.18f) { m_Audio.PlayOneShot(WeaponSounds.BoltOpen, vol); m_BoltSoundStage = 1; }
            if (m_BoltSoundStage == 1 && c >= 0.78f) { m_Audio.PlayOneShot(WeaponSounds.BoltClose, vol); m_BoltSoundStage = 2; }
        }

        /// <summary>Bewegt Kammerstängel (Repetieren) und Pistolenschlitten (Rückstoß) der aktuellen Waffe.</summary>
        private float AnimateMovingParts(int index, float cycle)
        {
            if (m_ViewBolts == null || index < 0 || index >= m_ViewBolts.Length) return 0f;
            var bolt = m_ViewBolts[index];
            if (bolt != null)
            {
                float turn = 0f, back = 0f;
                if (cycle >= 0f)
                {
                    turn = cycle < 0.2f ? cycle / 0.2f : (cycle < 0.8f ? 1f : (1f - cycle) / 0.2f);
                    back = cycle < 0.2f || cycle > 0.8f ? 0f : (cycle < 0.5f ? (cycle - 0.2f) / 0.3f : 1f - (cycle - 0.5f) / 0.3f);
                    turn = Mathf.SmoothStep(0f, 1f, turn);
                    back = Mathf.SmoothStep(0f, 1f, back);
                }
                bolt.localRotation = m_BoltBaseRot[index] * Quaternion.Euler(0f, 0f, 70f * turn);
                bolt.localPosition = m_BoltBasePos[index] + Vector3.back * 0.085f * back;
            }
            var slide = m_ViewSlides[index];
            if (slide != null)
                slide.localPosition = m_SlideBasePos[index] + Vector3.back * 0.03f * Mathf.Clamp01(m_ViewKick * 1.4f);
            return cycle >= 0f ? Mathf.Sin(cycle * Mathf.PI) : 0f;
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

            Vector3 offset = def.viewOffset;
            float cycleMove = AnimateMovingParts(m_WeaponIndex.Value, BoltCycle());
            if (def.isMelee)
            {
                // Messer/Katana: Schnitt quer (Linksklick) oder Stich nach vorne (Rechtsklick).
                float k = m_ViewKick * (def.kind == WeaponKind.Katana ? 1.4f : 1f);
                Vector3 move = m_LastAttackWasAlt ? new Vector3(-0.05f, 0.02f, 0.12f) * k : new Vector3(-0.12f, 0.03f, 0.05f) * k;
                m_ViewRoot.localPosition = offset + bob + move + new Vector3(0f, -0.25f * lower, 0f);
                var swing = m_LastAttackWasAlt
                    ? Quaternion.Euler(-15f * k + 30f * lower, -10f * k, 0f)
                    : Quaternion.Euler(10f * k + 30f * lower, -50f * k, -40f * k);
                // Messer seitlich halten (Klinge flach, Schneide zur Bildmitte), Katana leicht nach oben.
                var hold = def.kind == WeaponKind.Katana ? Quaternion.Euler(-18f, -6f, 0f) : Quaternion.Euler(-4f, -10f, -75f);
                m_ViewRoot.localRotation = swing * hold;
            }
            else
            {
                // Beim Repetieren die Waffe etwas kippen und zur Mitte holen.
                m_ViewRoot.localPosition = offset + bob + new Vector3(-0.03f * cycleMove, -0.25f * lower - 0.02f * cycleMove, -0.06f * m_ViewKick);
                m_ViewRoot.localRotation = Quaternion.Euler(-10f * m_ViewKick + 30f * lower + tilt + 4f * cycleMove, -6f * cycleMove,
                                                            -tilt * 0.5f + 18f * cycleMove);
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

            bool melee = def.isMelee;
            string ammo = m_Mag != null && !melee ? $"{m_Mag[i]} / {m_Reserve[i]}" : "";
            GUI.Label(new Rect(w - 320f, h - 80f, 300f, 40f), ammo, right);
            string status = melee ? $"Links: Schnitt  Rechts: {(def.kind == WeaponKind.Katana ? "Hieb" : "Stich")}  (+{Mathf.RoundToInt((def.moveSpeedMultiplier - 1f) * 100f)}% Tempo)"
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
        private static bool FireHeld() => Mouse.current != null && Mouse.current.leftButton.isPressed;
        private static bool ScopePressed() => Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
        private static bool ReloadPressed() => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        /// <summary>Gedrückte Zifferntaste: 0 für Taste 1 ... 8 für Taste 9, sonst -1.</summary>
        private static int DigitPressed()
        {
            var k = Keyboard.current;
            if (k == null) return -1;
            if (k.digit1Key.wasPressedThisFrame) return 0;
            if (k.digit2Key.wasPressedThisFrame) return 1;
            if (k.digit3Key.wasPressedThisFrame) return 2;
            if (k.digit4Key.wasPressedThisFrame) return 3;
            if (k.digit5Key.wasPressedThisFrame) return 4;
            if (k.digit6Key.wasPressedThisFrame) return 5;
            if (k.digit7Key.wasPressedThisFrame) return 6;
            if (k.digit8Key.wasPressedThisFrame) return 7;
            if (k.digit9Key.wasPressedThisFrame) return 8;
            return -1;
        }
        private static bool LastWeaponPressed() => Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
        private static float ScrollDelta() => Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#else
        private static bool FirePressed() => Input.GetMouseButtonDown(0);
        private static bool FireHeld() => Input.GetMouseButton(0);
        private static bool ScopePressed() => Input.GetMouseButtonDown(1);
        private static bool ReloadPressed() => Input.GetKeyDown(KeyCode.R);
        private static int DigitPressed()
        {
            for (int d = 0; d < 9; d++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + d)) return d;
            return -1;
        }
        private static bool LastWeaponPressed() => Input.GetKeyDown(KeyCode.Q);
        private static float ScrollDelta() => Input.mouseScrollDelta.y;
#endif
    }
}
