using Unity.Netcode;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project1v1.Player
{
    /// <summary>
    /// First-Person-Steuerung für den 1v1-Arena-Shooter (Roadmap 03: Movement).
    ///
    /// Funktioniert ähnlich wie in schnellen Arena-Shootern:
    ///  - Am Boden: schnelles Beschleunigen und präzises Stoppen (Reibung).
    ///  - In der Luft: Air-Strafe. Wer A/D drückt und gleichzeitig die Maus in dieselbe
    ///    Richtung dreht, lenkt in der Luft und kann sogar Tempo aufbauen.
    ///  - Bunnyhop: Leertaste gedrückt halten, dann springt man bei jeder Landung sofort
    ///    wieder ab, ohne am Boden abgebremst zu werden.
    ///  - Ducken (Strg oder C): kleiner, langsamer. In der Luft ziehen sich die Beine an
    ///    (Crouch-Jump), so kommt man auf höhere Kisten.
    ///
    /// Nur der Besitzer steuert seine Figur; die Position wird über ClientNetworkTransform
    /// übertragen, das Ducken über eine NetworkVariable (damit der Gegner es sieht).
    /// Alle Werte lassen sich im Inspector am Spieler-Prefab einstellen.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class NetworkPlayer : NetworkBehaviour
    {
        [Header("Laufen (Meter pro Sekunde)")]
        public float walkSpeed = 7f;
        public float sprintSpeed = 9.5f;
        public float crouchSpeed = 3.5f;
        [Tooltip("Wie schnell man am Boden auf Tempo kommt. Höher = direkter.")]
        public float groundAcceleration = 12f;
        [Tooltip("Bremsen am Boden. Höher = präziseres Stoppen.")]
        public float friction = 7f;
        [Tooltip("Unter diesem Tempo bremst die Reibung wie bei diesem Tempo, damit man nicht ewig ausrollt.")]
        public float stopSpeed = 2.5f;

        [Header("Luft (Air-Strafe und Bunnyhop)")]
        [Tooltip("Wie stark man in der Luft lenken kann.")]
        public float airAcceleration = 40f;
        [Tooltip("Begrenzt den Anteil, den man in der Luft direkt in Blickrichtung zulegen kann. Klein halten (Strafe-Gefühl).")]
        public float airSpeedCap = 0.9f;
        [Tooltip("Höchsttempo insgesamt (Sicherheitsgrenze, auch für Bunnyhop).")]
        public float maxSpeed = 21f;
        [Tooltip("Leertaste halten = bei jeder Landung sofort wieder springen.")]
        public bool holdJumpToBunnyhop = true;
        [Tooltip("Tempo-Bonus pro Bunnyhop (m/s), wenn man direkt nach der Landung wieder abspringt und dabei läuft.")]
        public float bunnyhopSpeedGain = 0.8f;
        [Tooltip("Bis zu diesem Tempo bringt der Bunnyhop-Bonus etwas (m/s).")]
        public float bunnyhopMaxSpeed = 18f;
        [Tooltip("So kurz nach der Landung muss man wieder abspringen, damit es als Bunnyhop zählt (Sekunden).")]
        public float bunnyhopWindow = 0.15f;

        [Header("Sliden (bei vollem Tempo Strg/C drücken)")]
        [Tooltip("Ab diesem Tempo kann man sliden (m/s). Mit Sprinten erreichbar.")]
        public float slideMinStartSpeed = 7.5f;
        [Tooltip("Tempo-Schub beim Start eines Slides (m/s).")]
        public float slideBoost = 3f;
        [Tooltip("Bis zu diesem Tempo gibt es den Schub (m/s).")]
        public float slideBoostMaxSpeed = 18f;
        [Tooltip("Wartezeit, bis ein neuer Slide wieder Schub gibt (Sekunden).")]
        public float slideBoostCooldown = 1.5f;
        [Tooltip("Abbremsen beim Sliden (m/s pro Sekunde). Klein = langer Slide.")]
        public float slideDeceleration = 3f;
        [Tooltip("Wie stark man beim Sliden mit der Maus lenken kann (Grad pro Sekunde).")]
        public float slideSteering = 70f;
        [Tooltip("Unter diesem Tempo endet der Slide (m/s).")]
        public float slideEndSpeed = 4f;

        [Header("Wallrun (in der Luft seitlich an einer Wand, W halten)")]
        public bool enableWallrun = true;
        [Tooltip("Mindesttempo für einen Wallrun (m/s).")]
        public float wallRunMinSpeed = 4f;
        [Tooltip("Tempo entlang der Wand (m/s). Man wird mindestens so schnell.")]
        public float wallRunSpeed = 9.5f;
        [Tooltip("Wie lange man höchstens an der Wand laufen kann (Sekunden).")]
        public float wallRunMaxTime = 1.6f;
        [Tooltip("Schwerkraft an der Wand (Anteil der normalen). Klein = man sinkt langsam.")]
        public float wallRunGravityScale = 0.2f;
        [Tooltip("Wie weit der Absprung von der Wand wegschiebt (m/s).")]
        public float wallJumpPush = 6.5f;

        [Header("Springen und Schwerkraft")]
        public float jumpHeight = 1.15f;
        public float gravity = -22f;
        [Tooltip("So lange nach dem Verlassen einer Kante darf man noch springen (Sekunden).")]
        public float coyoteTime = 0.1f;
        [Tooltip("Ein zu früh gedrückter Sprung wird so lange gemerkt (Sekunden).")]
        public float jumpBufferTime = 0.12f;

        [Header("Ducken")]
        public float standingHeight = 2f;
        public float crouchingHeight = 1.2f;
        [Tooltip("Wie schnell man in die Hocke geht bzw. aufsteht (Meter pro Sekunde).")]
        public float crouchTransitionSpeed = 8f;

        [Header("Kamera")]
        [Tooltip("Punkt auf Augenhöhe, an dem die Kamera sitzt.")]
        public Transform cameraPivot;
        [Tooltip("Abstand der Augen von der Oberkante des Kopfes.")]
        public float eyeOffsetFromTop = 0.4f;
        public float mouseSensitivity = 0.12f;
        public float fieldOfView = 90f;
        [Tooltip("Zusätzliches Sichtfeld beim schnellen Laufen (Tempo-Gefühl). 0 = aus.")]
        public float speedFovBoost = 6f;
        [Tooltip("Leichtes Wippen der Kamera beim Laufen. 0 = aus.")]
        public float headBobAmount = 0.035f;

        [Header("Third Person (Taste V)")]
        [Tooltip("Abstand der Kamera hinter dem Spieler.")]
        public float thirdPersonDistance = 4f;
        [Tooltip("Kamera etwas nach rechts versetzt (über die Schulter).")]
        public float thirdPersonShoulder = 0.6f;
        public float thirdPersonHeight = 0.3f;

        /// <summary>
        /// Stand der Einstellungen im Prefab. Der Editor hebt ältere Prefabs automatisch an
        /// (z. B. höhere Tempo-Grenzen), siehe PlayerPrefabUpdater.
        /// </summary>
        [HideInInspector] public int settingsVersion;
        public const int CurrentSettingsVersion = 2;

        [Header("Anzeige")]
        public bool showCrosshair = true;
        public bool showSpeed = true;

        [Header("Aussehen")]
        public Renderer[] colorRenderers;
        public Color hostColor = new Color(0.2f, 0.5f, 1f);
        public Color clientColor = new Color(1f, 0.3f, 0.25f);

        // Ducken wird vom Besitzer geschrieben und von allen gelesen.
        private readonly NetworkVariable<bool> m_IsCrouching = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private CharacterController m_Controller;
        private Camera m_Camera;
        private Transform m_Body;
        private Transform m_Visor;
        private Vector3 m_Velocity;
        private float m_Pitch;
        private bool m_Grounded;
        private float m_LastGroundedTime = -10f;
        private float m_LastJumpPressedTime = -10f;
        private float m_LandTime = -10f;
        private int m_HopChain;
        private bool m_Sliding;
        private float m_LastSlideBoostTime = -10f;
        private bool m_WallRunning;
        private Vector3 m_WallNormal;
        private float m_WallRunTime;
        private float m_WallRunCooldownUntil;
        private float m_CamRoll;
        private Vector3 m_GroundNormal = Vector3.up;
        private bool m_ThirdPerson;
        private float m_CurrentCamDistance;
        private GameObject m_Dummy;
        private Vector3 m_LastWallHitNormal;
        private float m_LastWallHitTime = -10f;
        private float m_CurrentHeight;
        private float m_BobTimer;
        private float m_LandingDip;
        private Vector3 m_SpawnPosition;
        private bool m_TeleportToSpawnPending;
        /// <summary>Team 0 = Host (blau), Team 1 = Client (rot).</summary>
        public int Team => OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId ? 0 : 1;
        private Transform m_Model;

        // ---------- Für Waffen & Co. (PlayerCombat) ----------
        public Camera ViewCamera => m_Camera;
        public bool IsThirdPerson => m_ThirdPerson;
        public bool IsGrounded => m_Grounded;
        public bool IsCrouching => m_IsCrouching.Value;
        public float HorizontalSpeed => new Vector3(m_Velocity.x, 0f, m_Velocity.z).magnitude;
        public float CurrentHeight => m_CurrentHeight;
        /// <summary>Punkt in der rechten Hand des Modells, an dem die Waffe hängt.</summary>
        public Transform WeaponAnchor { get; private set; }
        /// <summary>Sichtfeld erzwingen (z. B. Zielfernrohr). 0 = normal.</summary>
        public float FovOverride { get; set; }
        /// <summary>Lauftempo-Faktor (z. B. mit schwerer Waffe langsamer).</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>Mausempfindlichkeit-Faktor (z. B. im Zielfernrohr kleiner).</summary>
        public float LookMultiplier { get; set; } = 1f;
        public bool HideCrosshair { get; set; }

        /// <summary>Rückstoß: Blick springt um 'degrees' nach oben.</summary>
        public void AddRecoil(float degrees) => m_Pitch = Mathf.Clamp(m_Pitch - degrees, -89f, 89f);
        public void RespawnAtSpawn() => Respawn();
        public void RefreshBodyVisibility() { if (IsOwner) SetOwnBodyVisible(m_ThirdPerson); }
        private Quaternion m_SpawnRotation;

        private void Awake()
        {
            m_Controller = GetComponent<CharacterController>();
            m_Body = transform.Find("Body");
            m_Visor = transform.Find("Visor");

            // Blockfigur statt Kapsel: alte Kapsel und Visier nur noch ausblenden.
            m_Model = PlayerModelBuilder.Build(transform, Color.gray);
            WeaponAnchor = m_Model.Find(PlayerModelBuilder.WeaponAnchorName);
            if (m_Body != null && m_Body.TryGetComponent<Renderer>(out var bodyR)) bodyR.enabled = false;
            if (m_Visor != null && m_Visor.TryGetComponent<Renderer>(out var visorR)) visorR.enabled = false;
            m_CurrentHeight = standingHeight;
            ApplyHeight(m_CurrentHeight);
        }

        public override void OnNetworkSpawn()
        {
            // Farbe: Host blau, Client rot (wird auf jedem PC gleich berechnet).
            var color = OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId ? hostColor : clientColor;
            foreach (var r in colorRenderers)
                if (r != null) r.material.color = color;
            BlockModel.ApplyTeamColor(m_Model, color);

            gameObject.name = IsOwner ? "Player (ich)" : $"Player {OwnerClientId}";

            // Fremde Spieler steuern wir nicht. Ihr CharacterController bleibt aber an,
            // damit man nicht durch sie hindurchlaufen kann.
            if (!IsOwner) return;

            m_SpawnPosition = transform.position;
            m_SpawnRotation = transform.rotation;
            // Team fest zuordnen (Host = blau/Team 0, Client = rot/Team 1) und den Spawnpunkt der Szene nehmen.
            // So landet man immer auf seiner Plattform, auch wenn der Server keine Position mitgeschickt hat.
            if (Project1v1.Network.SpawnPoints.TryGet(Team, out var spawnPos, out var spawnRot))
            {
                m_SpawnPosition = spawnPos;
                m_SpawnRotation = spawnRot;
                m_TeleportToSpawnPending = true;
            }

            // Die Szenenkamera wird zur Ego-Kamera.
            m_Camera = Camera.main;
            if (m_Camera != null)
            {
                m_Camera.fieldOfView = fieldOfView;
                m_Camera.nearClipPlane = 0.05f;
            }
            // Eigenen Körper in der Ego-Sicht nicht sehen, aber Schatten behalten.
            SetOwnBodyVisible(false);

            LockCursor(true);
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner) LockCursor(false);
            if (m_Dummy != null) Destroy(m_Dummy);
        }

        private void Update()
        {
            if (!IsSpawned) return;

            if (!IsOwner)
            {
                // Gegner: nur die Duck-Höhe weich nachziehen.
                UpdateHeight(m_IsCrouching.Value, false);
                return;
            }

            // Gleich nach dem Spawnen einmal auf den eigenen Spawnpunkt setzen.
            if (m_TeleportToSpawnPending)
            {
                m_TeleportToSpawnPending = false;
                Respawn();
            }

            // Mit Hauptmenü (ConnectionMenu) regelt das Menü ESC und Mausfang selbst.
            if (!Project1v1.UI.MenuState.Active)
            {
                if (EscapePressed()) LockCursor(false);
                else if (ClickPressed() && Cursor.lockState != CursorLockMode.Locked && !MouseOverMenu()) LockCursor(true);
            }

            bool hasControl = Cursor.lockState == CursorLockMode.Locked;
            float dt = Time.deltaTime;

            // ---- Ansicht wechseln und Test-Bot ----
            if (hasControl && ThirdPersonPressed())
            {
                m_ThirdPerson = !m_ThirdPerson;
                SetOwnBodyVisible(m_ThirdPerson);
            }
            if (hasControl && DummyPressed()) PlaceDummy();

            // ---- Umsehen ----
            if (hasControl)
            {
                Vector2 look = ReadLook() * (mouseSensitivity * LookMultiplier);
                transform.Rotate(0f, look.x, 0f);
                m_Pitch = Mathf.Clamp(m_Pitch - look.y, -89f, 89f);
            }

            // ---- Eingaben ----
            Vector2 move = hasControl ? ReadMove() : Vector2.zero;
            bool jumpHeld = hasControl && JumpHeld();
            if (hasControl && JumpPressed()) m_LastJumpPressedTime = Time.time;

            // ---- Ducken ----
            bool crouchHeld = hasControl && CrouchHeld();
            bool wantCrouch = crouchHeld || m_Sliding;
            if (!wantCrouch && m_IsCrouching.Value && !CanStandUp()) wantCrouch = true; // Decke über dem Kopf
            if (m_IsCrouching.Value != wantCrouch) m_IsCrouching.Value = wantCrouch;
            UpdateHeight(wantCrouch, true);

            // ---- Gewünschte Richtung (relativ zur Blickrichtung) ----
            Vector3 wishDir = transform.right * move.x + transform.forward * move.y;
            wishDir.y = 0f;
            if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();
            float inputAmount = wishDir.magnitude;
            if (inputAmount > 0.001f) wishDir /= inputAmount;

            float targetSpeed = wantCrouch ? crouchSpeed
                : (hasControl && SprintHeld() && move.y > 0.1f ? sprintSpeed : walkSpeed);
            targetSpeed *= SpeedMultiplier;
            float wishSpeed = targetSpeed * inputAmount;

            // ---- Springen (mit Coyote-Time, Sprung-Puffer und Bunnyhop) ----
            bool canJump = m_Grounded || Time.time - m_LastGroundedTime <= coyoteTime;
            // Wer beim Landen duckt und schnell ist, will sliden: dann zählt nur ein frisch
            // gedrückter Sprung, nicht die gehaltene Leertaste (Bunnyhop).
            bool wantsSlide = crouchHeld && new Vector3(m_Velocity.x, 0f, m_Velocity.z).magnitude >= slideMinStartSpeed;
            bool jumpRequested = Time.time - m_LastJumpPressedTime <= jumpBufferTime
                                 || (holdJumpToBunnyhop && jumpHeld && !wantsSlide && !m_Sliding);
            bool jumpNow = canJump && jumpRequested && m_Velocity.y <= 0.1f;

            Vector3 horizontal = new Vector3(m_Velocity.x, 0f, m_Velocity.z);

            // Zu lange am Boden geblieben: Bunnyhop-Kette ist vorbei.
            if (m_Grounded && !jumpNow && Time.time - m_LandTime > bunnyhopWindow) m_HopChain = 0;

            // ---- Wallrun ----
            bool wallJumped = false;
            if (m_WallRunning)
            {
                bool stillOnWall = FindWall(out var normal) && Vector3.Dot(normal, m_WallNormal) > 0.7f;
                if (stillOnWall) m_WallNormal = normal;
                m_WallRunTime += dt;

                if (Time.time - m_LastJumpPressedTime <= jumpBufferTime)
                {
                    // Absprung von der Wand: weg von der Wand und nach oben, Tempo bleibt.
                    horizontal += m_WallNormal * wallJumpPush;
                    m_Velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
                    m_LastJumpPressedTime = -10f;
                    StopWallRun(0.3f);
                    wallJumped = true;
                }
                else if (!stillOnWall || m_Grounded || inputAmount < 0.1f || m_WallRunTime > wallRunMaxTime)
                {
                    StopWallRun(0.4f);
                }
            }
            else if (enableWallrun && !m_Grounded && !m_Sliding && !crouchHeld && inputAmount > 0.1f
                     && Time.time >= m_WallRunCooldownUntil && horizontal.magnitude >= wallRunMinSpeed
                     && FindWall(out var wallNormal))
            {
                m_WallRunning = true;
                m_WallNormal = wallNormal;
                m_WallRunTime = 0f;
                m_HopChain = 0;
                // Kleiner Schwung nach oben, damit man nicht sofort absackt.
                m_Velocity.y = Mathf.Max(m_Velocity.y, 2.5f);
            }

            // ---- Sliden starten / beenden ----
            if (!m_Sliding && m_Grounded && !jumpNow && crouchHeld
                && horizontal.magnitude >= slideMinStartSpeed)
            {
                m_Sliding = true;
                m_HopChain = 0;
                if (Time.time - m_LastSlideBoostTime >= slideBoostCooldown)
                {
                    float sp = horizontal.magnitude;
                    if (sp < slideBoostMaxSpeed)
                        horizontal *= Mathf.Min(sp + slideBoost, slideBoostMaxSpeed) / sp;
                    m_LastSlideBoostTime = Time.time;
                }
            }
            if (m_Sliding && (!crouchHeld || jumpNow || horizontal.magnitude < slideEndSpeed))
                m_Sliding = false;
            if (m_Sliding && !m_Grounded && Time.time - m_LastGroundedTime > coyoteTime)
                m_Sliding = false;

            if (m_WallRunning)
            {
                // An der Wand entlang laufen, leicht in die Wand gedrückt.
                Vector3 along = Vector3.ProjectOnPlane(horizontal, m_WallNormal);
                along.y = 0f;
                if (along.sqrMagnitude < 0.01f) along = Vector3.ProjectOnPlane(transform.forward, m_WallNormal);
                along.y = 0f;
                float alongSpeed = Mathf.Max(along.magnitude, wallRunSpeed);
                horizontal = along.normalized * alongSpeed - m_WallNormal * 1.5f;
            }
            else if (m_Sliding)
            {
                // Sliden: kaum Reibung, bergab schneller, mit der Maus leicht lenkbar.
                float sp = horizontal.magnitude;
                sp = Mathf.Max(sp - slideDeceleration * dt, 0f);
                Vector3 dir = horizontal.sqrMagnitude > 0.0001f ? horizontal.normalized : transform.forward;
                if (Vector3.Dot(dir, transform.forward) > 0f)
                    dir = Vector3.RotateTowards(dir, transform.forward, slideSteering * Mathf.Deg2Rad * dt, 0f);
                horizontal = dir * sp;
                Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, m_GroundNormal);
                downhill.y = 0f;
                horizontal += downhill * (-gravity * dt);
            }
            else if (wallJumped)
            {
                // Absprung-Frame: nichts weiter.
            }
            else if (m_Grounded && !jumpNow)
            {
                // Am Boden: erst bremsen, dann beschleunigen.
                horizontal = ApplyFriction(horizontal, dt);
                horizontal = Accelerate(horizontal, wishDir, wishSpeed, groundAcceleration, dt);
            }
            else
            {
                // In der Luft (oder im Absprung-Frame: keine Reibung = Bunnyhop behält Tempo).
                horizontal = AirAccelerate(horizontal, wishDir, wishSpeed, dt);
            }

            if (horizontal.magnitude > maxSpeed) horizontal = horizontal.normalized * maxSpeed;

            if (m_WallRunning)
            {
                m_Velocity.y += gravity * wallRunGravityScale * dt;
                if (m_Velocity.y < -2f) m_Velocity.y = -2f;
            }
            else if (wallJumped)
            {
                // Sprunggeschwindigkeit wurde oben schon gesetzt.
            }
            else if (jumpNow)
            {
                // Bunnyhop: direkt nach der Landung wieder abgesprungen und am Laufen?
                // Dann gibt es etwas Tempo dazu (bis bunnyhopMaxSpeed).
                bool chained = Time.time - m_LandTime <= bunnyhopWindow;
                float hSpeed = horizontal.magnitude;
                if (chained && inputAmount > 0.1f && hSpeed > 1f)
                {
                    m_HopChain++;
                    if (hSpeed < bunnyhopMaxSpeed)
                        horizontal *= Mathf.Min(hSpeed + bunnyhopSpeedGain, bunnyhopMaxSpeed) / hSpeed;
                }
                else
                {
                    m_HopChain = 0;
                }

                m_Velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
                m_LastJumpPressedTime = -10f;
                m_LastGroundedTime = -10f;
                m_Grounded = false;
            }
            else if (m_Grounded)
            {
                // Leicht nach unten drücken, damit man auf Rampen am Boden bleibt.
                m_Velocity.y = -2f;
            }
            else
            {
                m_Velocity.y += gravity * dt;
            }

            m_Velocity.x = horizontal.x;
            m_Velocity.z = horizontal.z;

            // ---- Bewegen ----
            float fallSpeed = m_Velocity.y;
            bool wasGrounded = m_Grounded;
            CollisionFlags flags = m_Controller.Move(m_Velocity * dt);
            m_Grounded = m_Controller.isGrounded;
            if (m_Grounded) m_LastGroundedTime = Time.time;
            if (!wasGrounded && m_Grounded) m_LandTime = Time.time;

            // An Wand gestoßen: Tempo in die Wand hinein wegnehmen (sonst "klebt" man).
            if ((flags & CollisionFlags.Sides) != 0)
            {
                Vector3 actual = m_Controller.velocity;
                actual.y = 0f;
                if (actual.sqrMagnitude < horizontal.sqrMagnitude)
                {
                    m_Velocity.x = actual.x;
                    m_Velocity.z = actual.z;
                }
            }
            // Kopf an der Decke: nicht weiter nach oben.
            if ((flags & CollisionFlags.Above) != 0 && m_Velocity.y > 0f) m_Velocity.y = 0f;
            // Gelandet: Kamera kurz einfedern.
            if (!wasGrounded && m_Grounded && fallSpeed < -6f)
                m_LandingDip = Mathf.Clamp(-fallSpeed * 0.012f, 0f, 0.18f);

            // Aus der Welt gefallen? Zurück zum Spawn.
            if (transform.position.y < -20f) Respawn();
        }

        private void LateUpdate()
        {
            if (!IsSpawned || !IsOwner || m_Camera == null || cameraPivot == null) return;

            float dt = Time.deltaTime;
            float speed = new Vector3(m_Velocity.x, 0f, m_Velocity.z).magnitude;

            // Kamera-Wippen beim Laufen (nur am Boden).
            Vector3 bob = Vector3.zero;
            if (m_Grounded && !m_Sliding && speed > 0.5f && headBobAmount > 0f)
            {
                m_BobTimer += dt * Mathf.Lerp(6f, 11f, speed / sprintSpeed);
                float amount = headBobAmount * Mathf.Clamp01(speed / walkSpeed);
                bob = new Vector3(Mathf.Cos(m_BobTimer) * amount * 0.5f, Mathf.Abs(Mathf.Sin(m_BobTimer)) * amount, 0f);
            }
            else
            {
                m_BobTimer = 0f;
            }
            m_LandingDip = Mathf.MoveTowards(m_LandingDip, 0f, dt * 0.8f);

            // Kamera neigen: beim Wallrun weg von der Wand, beim Sliden ein bisschen.
            float targetRoll = 0f;
            if (m_WallRunning)
                targetRoll = Vector3.Dot(m_WallNormal, transform.right) < 0f ? 12f : -12f;
            else if (m_Sliding)
                targetRoll = 4f;
            m_CamRoll = Mathf.Lerp(m_CamRoll, targetRoll, dt * 8f);

            Quaternion rot = transform.rotation * Quaternion.Euler(m_Pitch, 0f, m_CamRoll);
            Vector3 pos = cameraPivot.position + transform.rotation * bob + Vector3.down * m_LandingDip;
            if (m_ThirdPerson)
            {
                // Kamera hinter und über dem Spieler. Stößt sie an eine Wand, rückt sie näher heran.
                Vector3 pivot = cameraPivot.position + Vector3.up * thirdPersonHeight;
                Vector3 offset = rot * new Vector3(thirdPersonShoulder, 0f, -thirdPersonDistance);
                float wanted = offset.magnitude;
                Vector3 dir = offset / wanted;
                float allowed = wanted;
                if (Physics.SphereCast(pivot, 0.2f, dir, out var camHit, wanted, ~0, QueryTriggerInteraction.Ignore)
                    && camHit.collider != m_Controller)
                    allowed = Mathf.Max(camHit.distance - 0.05f, 0.3f);
                // Schnell heranrücken, langsam wieder zurück (kein Ruckeln).
                m_CurrentCamDistance = allowed < m_CurrentCamDistance
                    ? allowed
                    : Mathf.Lerp(m_CurrentCamDistance, allowed, dt * 6f);
                pos = pivot + dir * m_CurrentCamDistance;
            }
            else
            {
                m_CurrentCamDistance = 0f;
            }
            m_Camera.transform.SetPositionAndRotation(pos, rot);

            // Sichtfeld etwas weiter, wenn man schnell ist.
            float extra = speedFovBoost * Mathf.Clamp01((speed - walkSpeed) / (maxSpeed - walkSpeed));
            m_Camera.fieldOfView = FovOverride > 0f
                ? FovOverride
                : Mathf.Lerp(m_Camera.fieldOfView, fieldOfView + extra, dt * 8f);
        }

        // ---------- Bewegungs-Mathematik ----------

        private Vector3 ApplyFriction(Vector3 vel, float dt)
        {
            float speed = vel.magnitude;
            if (speed < 0.01f) return Vector3.zero;
            float control = Mathf.Max(speed, stopSpeed);
            float newSpeed = Mathf.Max(speed - control * friction * dt, 0f);
            return vel * (newSpeed / speed);
        }

        private static Vector3 Accelerate(Vector3 vel, Vector3 wishDir, float wishSpeed, float accel, float dt)
        {
            if (wishSpeed <= 0f) return vel;
            float current = Vector3.Dot(vel, wishDir);
            float add = wishSpeed - current;
            if (add <= 0f) return vel;
            float step = Mathf.Min(accel * wishSpeed * dt, add);
            return vel + wishDir * step;
        }

        private Vector3 AirAccelerate(Vector3 vel, Vector3 wishDir, float wishSpeed, float dt)
        {
            if (wishSpeed <= 0f) return vel;
            // Der Trick beim Air-Strafe: nur der Anteil in Wunschrichtung wird begrenzt.
            // Seitlich zur Flugrichtung kann man daher immer etwas dazugewinnen.
            float capped = Mathf.Min(wishSpeed, airSpeedCap);
            float current = Vector3.Dot(vel, wishDir);
            float add = capped - current;
            if (add <= 0f) return vel;
            float step = Mathf.Min(airAcceleration * wishSpeed * dt, add);
            return vel + wishDir * step;
        }

        // ---------- Third Person und Test-Bot ----------

        private void SetOwnBodyVisible(bool visible)
        {
            var mode = visible ? UnityEngine.Rendering.ShadowCastingMode.On
                               : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            foreach (var r in GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = mode;
        }

        /// <summary>
        /// Stellt einen stehenden Test-Bot 4 m vor den Spieler (nochmal drücken = versetzen).
        /// Er sieht aus wie das Spielermodell, ist aber nur auf dem eigenen PC zu sehen.
        /// </summary>
        private void PlaceDummy()
        {
            if (m_Dummy == null)
            {
                m_Dummy = new GameObject("Bot (Testpuppe)");
                var cc = m_Dummy.AddComponent<CharacterController>();
                cc.height = standingHeight;
                cc.radius = m_Controller.radius;
                cc.center = new Vector3(0f, standingHeight * 0.5f, 0f);

                // Das Aussehen vom eigenen Spielermodell kopieren (alle sichtbaren Teile).
                foreach (Transform child in transform)
                {
                    if (child.GetComponentInChildren<Renderer>() == null) continue;
                    var copy = Instantiate(child.gameObject, m_Dummy.transform);
                    copy.name = child.name;
                    copy.transform.localPosition = child.localPosition;
                    copy.transform.localRotation = child.localRotation;
                    copy.transform.localScale = child.localScale;
                }
                // Stehende Pose, auch wenn man gerade geduckt ist.
                var body = m_Dummy.transform.Find("Body");
                if (body != null)
                {
                    body.localPosition = new Vector3(0f, standingHeight * 0.5f, 0f);
                    body.localScale = new Vector3(body.localScale.x, standingHeight * 0.5f, body.localScale.z);
                }
                var visor = m_Dummy.transform.Find("Visor");
                if (visor != null)
                    visor.localPosition = new Vector3(visor.localPosition.x, standingHeight - 0.45f, visor.localPosition.z);

                foreach (var r in m_Dummy.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                // Gelbe Weste = Bot. Stehende Pose für das Modell.
                var dummyModel = m_Dummy.transform.Find(PlayerModelBuilder.RootName);
                if (dummyModel != null)
                {
                    dummyModel.localScale = Vector3.one;
                    var anchor = dummyModel.Find(PlayerModelBuilder.WeaponAnchorName);
                    if (anchor != null) anchor.localScale = Vector3.one;
                    BlockModel.ApplyTeamColor(dummyModel, new Color(1f, 0.8f, 0.2f));
                }
                m_Dummy.AddComponent<TrainingDummy>();
            }

            // 4 m vor dem Spieler auf den Boden stellen, Blick zum Spieler.
            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            flatForward.Normalize();
            Vector3 spot = transform.position + flatForward * 4f;
            if (Physics.Raycast(spot + Vector3.up * 3f, Vector3.down, out var groundHit, 50f, ~0, QueryTriggerInteraction.Ignore)
                && groundHit.collider != m_Controller && groundHit.collider.gameObject != m_Dummy)
                spot = groundHit.point;

            var dummyCc = m_Dummy.GetComponent<CharacterController>();
            dummyCc.enabled = false; // sonst blockiert der eigene Collider das Versetzen
            m_Dummy.transform.SetPositionAndRotation(spot, Quaternion.LookRotation(-flatForward, Vector3.up));
            dummyCc.enabled = true;
        }

        // ---------- Wallrun ----------

        /// <summary>Sucht links oder rechts eine senkrechte Wand dicht neben dem Spieler.</summary>
        private bool FindWall(out Vector3 normal)
        {
            normal = Vector3.zero;
            float distance = m_Controller.radius + 0.6f;
            bool found = false;
            float best = float.MaxValue;
            Vector3 right = transform.right, fwd = transform.forward;
            Vector3[] dirs = { right, -right, (right + fwd).normalized, (-right + fwd).normalized,
                               (right - fwd).normalized, (-right - fwd).normalized };
            // In zwei Höhen prüfen (Hüfte und Brust), damit auch halbhohe Kanten zählen.
            for (int h = 0; h < 2; h++)
            {
                Vector3 origin = transform.position + Vector3.up * (m_CurrentHeight * (h == 0 ? 0.4f : 0.75f));
                foreach (var dir in dirs)
                {
                    if (Physics.Raycast(origin, dir, out var hit, distance, ~0, QueryTriggerInteraction.Ignore)
                        && hit.collider != m_Controller && Mathf.Abs(hit.normal.y) < 0.3f
                        && hit.collider.GetComponentInParent<NetworkPlayer>() == null
                        && hit.distance < best)
                    {
                        best = hit.distance;
                        normal = hit.normal;
                        found = true;
                    }
                }
            }
            // Zusätzlich: gerade in der Luft seitlich gegen eine Wand gestoßen?
            if (!found && Time.time - m_LastWallHitTime < 0.1f)
            {
                normal = m_LastWallHitNormal;
                found = true;
            }
            if (found) { normal.y = 0f; normal = normal.normalized; }
            return found;
        }

        private void StopWallRun(float cooldown)
        {
            m_WallRunning = false;
            m_WallRunCooldownUntil = Time.time + cooldown;
        }

        // Bodenneigung merken (für Sliden bergab).
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > 0.5f) m_GroundNormal = hit.normal;
            else if (Mathf.Abs(hit.normal.y) < 0.3f && hit.collider.GetComponentInParent<NetworkPlayer>() == null)
            {
                m_LastWallHitNormal = hit.normal;
                m_LastWallHitTime = Time.time;
            }
        }

        // ---------- Ducken ----------

        private void UpdateHeight(bool crouch, bool isOwner)
        {
            float target = crouch ? crouchingHeight : standingHeight;
            if (Mathf.Approximately(m_CurrentHeight, target)) return;

            float previous = m_CurrentHeight;
            m_CurrentHeight = Mathf.MoveTowards(m_CurrentHeight, target, crouchTransitionSpeed * Time.deltaTime);
            ApplyHeight(m_CurrentHeight);

            // In der Luft die Beine anziehen statt den Kopf einzuziehen (Crouch-Jump).
            if (isOwner && !m_Grounded)
                m_Controller.Move(Vector3.up * (previous - m_CurrentHeight));
        }

        private void ApplyHeight(float height)
        {
            m_Controller.height = height;
            m_Controller.center = new Vector3(0f, height * 0.5f, 0f);

            if (cameraPivot != null)
                cameraPivot.localPosition = new Vector3(0f, height - eyeOffsetFromTop, 0f);
            if (m_Body != null)
            {
                m_Body.localPosition = new Vector3(0f, height * 0.5f, 0f);
                var s = m_Body.localScale;
                m_Body.localScale = new Vector3(s.x, height * 0.5f, s.z);
            }
            if (m_Visor != null)
            {
                var p = m_Visor.localPosition;
                m_Visor.localPosition = new Vector3(p.x, height - 0.45f, p.z);
            }
            if (m_Model != null)
            {
                // Figur beim Ducken stauchen, die Waffe in der Hand aber nicht.
                float k = height / standingHeight;
                m_Model.localScale = new Vector3(1f, k, 1f);
                if (WeaponAnchor != null) WeaponAnchor.localScale = new Vector3(1f, 1f / k, 1f);
            }
        }

        private bool CanStandUp()
        {
            float radius = m_Controller.radius * 0.95f;
            // Nur den Bereich über dem geduckten Körper prüfen.
            Vector3 bottom = transform.position + Vector3.up * Mathf.Max(radius + 0.05f, crouchingHeight * 0.5f);
            Vector3 top = transform.position + Vector3.up * (standingHeight - radius);
            foreach (var hit in Physics.OverlapCapsule(bottom, top, radius, ~0, QueryTriggerInteraction.Ignore))
                if (hit != m_Controller) return false;
            return true;
        }

        private void Respawn()
        {
            m_Controller.enabled = false;
            // Teleport statt normaler Bewegung, damit der andere Spieler uns nicht quer über die Map gleiten sieht.
            var netTransform = GetComponent<Unity.Netcode.Components.NetworkTransform>();
            if (IsSpawned && netTransform != null && netTransform.CanCommitToTransform)
                netTransform.Teleport(m_SpawnPosition, m_SpawnRotation, transform.localScale);
            else
                transform.SetPositionAndRotation(m_SpawnPosition, m_SpawnRotation);
            m_Controller.enabled = true;
            m_Velocity = Vector3.zero;
            m_Pitch = 0f;
            m_Sliding = false;
            m_WallRunning = false;
        }

        // ---------- Anzeige: Fadenkreuz und Tempo ----------

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || Cursor.lockState != CursorLockMode.Locked) return;

            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            if (showCrosshair && !HideCrosshair)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(cx - 1f, cy - 9f, 2f, 6f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 1f, cy + 3f, 2f, 6f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 9f, cy - 1f, 6f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx + 3f, cy - 1f, 6f, 2f), Texture2D.whiteTexture);
                GUI.color = old;
            }
            GUI.Label(new Rect(10f, Screen.height - 30f, 400f, 25f),
                (m_ThirdPerson ? "V: Ego-Sicht" : "V: Third Person") + "   B: Bot   1/2: Waffe   R: Nachladen   Rechtsklick: Zielfernrohr");

            if (showSpeed)
            {
                float speed = new Vector3(m_Velocity.x, 0f, m_Velocity.z).magnitude;
                var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
                GUI.Label(new Rect(cx - 100f, Screen.height - 60f, 200f, 30f), $"{speed:0.0} m/s", style);
                if (m_WallRunning)
                    GUI.Label(new Rect(cx - 100f, Screen.height - 85f, 200f, 30f), "Wallrun", style);
                else if (m_Sliding)
                    GUI.Label(new Rect(cx - 100f, Screen.height - 85f, 200f, 30f), "Slide", style);
                else if (m_HopChain > 0)
                    GUI.Label(new Rect(cx - 100f, Screen.height - 85f, 200f, 30f), $"Bunnyhop x{m_HopChain}", style);
            }
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // Das Menü oben links soll klickbar bleiben.
        private static bool MouseOverMenu()
        {
            Vector2 mouse = MousePosition();
            float guiY = Screen.height - mouse.y;
            return mouse.x < 360f && guiY < 420f;
        }

        // ---------- Eingabe (neues Input System, sonst altes Input) ----------
#if ENABLE_INPUT_SYSTEM
        private static Vector2 ReadMove()
        {
            var k = Keyboard.current;
            if (k == null) return Vector2.zero;
            float x = (k.dKey.isPressed ? 1f : 0f) - (k.aKey.isPressed ? 1f : 0f);
            float y = (k.wKey.isPressed ? 1f : 0f) - (k.sKey.isPressed ? 1f : 0f);
            return new Vector2(x, y);
        }
        private static Vector2 ReadLook() => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        private static bool JumpPressed() => Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
        private static bool JumpHeld() => Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
        private static bool SprintHeld() => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        private static bool CrouchHeld() => Keyboard.current != null &&
            (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.cKey.isPressed);
        private static bool EscapePressed() => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        private static bool ThirdPersonPressed() => Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame;
        private static bool DummyPressed() => Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame;
        private static bool ClickPressed() => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        private static Vector2 MousePosition() => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
        private static Vector2 ReadMove() => new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        private static Vector2 ReadLook() => new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 20f;
        private static bool JumpPressed() => Input.GetKeyDown(KeyCode.Space);
        private static bool JumpHeld() => Input.GetKey(KeyCode.Space);
        private static bool SprintHeld() => Input.GetKey(KeyCode.LeftShift);
        private static bool CrouchHeld() => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        private static bool EscapePressed() => Input.GetKeyDown(KeyCode.Escape);
        private static bool ThirdPersonPressed() => Input.GetKeyDown(KeyCode.V);
        private static bool DummyPressed() => Input.GetKeyDown(KeyCode.B);
        private static bool ClickPressed() => Input.GetMouseButtonDown(0);
        private static Vector2 MousePosition() => Input.mousePosition;
#endif
    }
}
