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
        public float maxSpeed = 16f;
        [Tooltip("Leertaste halten = bei jeder Landung sofort wieder springen.")]
        public bool holdJumpToBunnyhop = true;
        [Tooltip("Tempo-Bonus pro Bunnyhop (m/s), wenn man direkt nach der Landung wieder abspringt und dabei läuft.")]
        public float bunnyhopSpeedGain = 0.8f;
        [Tooltip("Bis zu diesem Tempo bringt der Bunnyhop-Bonus etwas (m/s).")]
        public float bunnyhopMaxSpeed = 13f;
        [Tooltip("So kurz nach der Landung muss man wieder abspringen, damit es als Bunnyhop zählt (Sekunden).")]
        public float bunnyhopWindow = 0.15f;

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
        private float m_CurrentHeight;
        private float m_BobTimer;
        private float m_LandingDip;
        private Vector3 m_SpawnPosition;
        private Quaternion m_SpawnRotation;

        private void Awake()
        {
            m_Controller = GetComponent<CharacterController>();
            m_Body = transform.Find("Body");
            m_Visor = transform.Find("Visor");
            m_CurrentHeight = standingHeight;
            ApplyHeight(m_CurrentHeight);
        }

        public override void OnNetworkSpawn()
        {
            // Farbe: Host blau, Client rot (wird auf jedem PC gleich berechnet).
            var color = OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId ? hostColor : clientColor;
            foreach (var r in colorRenderers)
                if (r != null) r.material.color = color;

            gameObject.name = IsOwner ? "Player (ich)" : $"Player {OwnerClientId}";

            // Fremde Spieler steuern wir nicht. Ihr CharacterController bleibt aber an,
            // damit man nicht durch sie hindurchlaufen kann.
            if (!IsOwner) return;

            m_SpawnPosition = transform.position;
            m_SpawnRotation = transform.rotation;

            // Die Szenenkamera wird zur Ego-Kamera.
            m_Camera = Camera.main;
            if (m_Camera != null)
            {
                m_Camera.fieldOfView = fieldOfView;
                m_Camera.nearClipPlane = 0.05f;
            }
            // Eigenen Körper nicht sehen, aber Schatten behalten.
            foreach (var r in GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;

            LockCursor(true);
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner) LockCursor(false);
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

            if (EscapePressed()) LockCursor(false);
            else if (ClickPressed() && Cursor.lockState != CursorLockMode.Locked && !MouseOverMenu()) LockCursor(true);

            bool hasControl = Cursor.lockState == CursorLockMode.Locked;
            float dt = Time.deltaTime;

            // ---- Umsehen ----
            if (hasControl)
            {
                Vector2 look = ReadLook() * mouseSensitivity;
                transform.Rotate(0f, look.x, 0f);
                m_Pitch = Mathf.Clamp(m_Pitch - look.y, -89f, 89f);
            }

            // ---- Eingaben ----
            Vector2 move = hasControl ? ReadMove() : Vector2.zero;
            bool jumpHeld = hasControl && JumpHeld();
            if (hasControl && JumpPressed()) m_LastJumpPressedTime = Time.time;

            // ---- Ducken ----
            bool wantCrouch = hasControl && CrouchHeld();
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
            float wishSpeed = targetSpeed * inputAmount;

            // ---- Springen (mit Coyote-Time, Sprung-Puffer und Bunnyhop) ----
            bool canJump = m_Grounded || Time.time - m_LastGroundedTime <= coyoteTime;
            bool jumpRequested = Time.time - m_LastJumpPressedTime <= jumpBufferTime
                                 || (holdJumpToBunnyhop && jumpHeld);
            bool jumpNow = canJump && jumpRequested && m_Velocity.y <= 0.1f;

            Vector3 horizontal = new Vector3(m_Velocity.x, 0f, m_Velocity.z);

            // Zu lange am Boden geblieben: Bunnyhop-Kette ist vorbei.
            if (m_Grounded && !jumpNow && Time.time - m_LandTime > bunnyhopWindow) m_HopChain = 0;

            if (m_Grounded && !jumpNow)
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

            if (jumpNow)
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
            if (m_Grounded && speed > 0.5f && headBobAmount > 0f)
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

            Quaternion rot = transform.rotation * Quaternion.Euler(m_Pitch, 0f, 0f);
            Vector3 pos = cameraPivot.position + transform.rotation * bob + Vector3.down * m_LandingDip;
            m_Camera.transform.SetPositionAndRotation(pos, rot);

            // Sichtfeld etwas weiter, wenn man schnell ist.
            float extra = speedFovBoost * Mathf.Clamp01((speed - walkSpeed) / (maxSpeed - walkSpeed));
            m_Camera.fieldOfView = Mathf.Lerp(m_Camera.fieldOfView, fieldOfView + extra, dt * 8f);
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
            transform.SetPositionAndRotation(m_SpawnPosition, m_SpawnRotation);
            m_Controller.enabled = true;
            m_Velocity = Vector3.zero;
            m_Pitch = 0f;
        }

        // ---------- Anzeige: Fadenkreuz und Tempo ----------

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || Cursor.lockState != CursorLockMode.Locked) return;

            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            if (showCrosshair)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(cx - 1f, cy - 9f, 2f, 6f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 1f, cy + 3f, 2f, 6f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 9f, cy - 1f, 6f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx + 3f, cy - 1f, 6f, 2f), Texture2D.whiteTexture);
                GUI.color = old;
            }
            if (showSpeed)
            {
                float speed = new Vector3(m_Velocity.x, 0f, m_Velocity.z).magnitude;
                var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
                GUI.Label(new Rect(cx - 100f, Screen.height - 60f, 200f, 30f), $"{speed:0.0} m/s", style);
                if (m_HopChain > 0)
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
        private static bool ClickPressed() => Input.GetMouseButtonDown(0);
        private static Vector2 MousePosition() => Input.mousePosition;
#endif
    }
}
