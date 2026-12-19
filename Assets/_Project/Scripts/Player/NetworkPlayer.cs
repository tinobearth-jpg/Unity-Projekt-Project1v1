using Unity.Netcode;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project1v1.Player
{
    /// <summary>
    /// Einfache First-Person-Steuerung für den Multiplayer-Test.
    /// Nur der Besitzer steuert seine Figur; die Position wird über
    /// ClientNetworkTransform an den anderen Spieler übertragen.
    /// WASD = laufen, Maus = umsehen, Leertaste = springen, Shift = sprinten, ESC = Maus frei.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class NetworkPlayer : NetworkBehaviour
    {
        [Header("Bewegung")]
        public float walkSpeed = 6f;
        public float sprintSpeed = 9f;
        public float jumpHeight = 1.2f;
        public float gravity = -20f;

        [Header("Kamera")]
        [Tooltip("Punkt auf Augenhöhe, an dem die Kamera sitzt.")]
        public Transform cameraPivot;
        public float mouseSensitivity = 0.12f;

        [Header("Aussehen")]
        public Renderer[] colorRenderers;
        public Color hostColor = new Color(0.2f, 0.5f, 1f);
        public Color clientColor = new Color(1f, 0.3f, 0.25f);

        private CharacterController m_Controller;
        private Camera m_Camera;
        private float m_Pitch;
        private float m_VerticalVelocity;
        private Vector3 m_SpawnPosition;
        private Quaternion m_SpawnRotation;

        private void Awake()
        {
            m_Controller = GetComponent<CharacterController>();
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
            if (!IsSpawned || !IsOwner) return;

            if (EscapePressed()) LockCursor(false);
            else if (ClickPressed() && Cursor.lockState != CursorLockMode.Locked && !MouseOverMenu()) LockCursor(true);

            bool hasControl = Cursor.lockState == CursorLockMode.Locked;

            // Umsehen
            if (hasControl)
            {
                Vector2 look = ReadLook() * mouseSensitivity;
                transform.Rotate(0f, look.x, 0f);
                m_Pitch = Mathf.Clamp(m_Pitch - look.y, -89f, 89f);
            }

            // Laufen
            Vector2 move = hasControl ? ReadMove() : Vector2.zero;
            float speed = hasControl && SprintHeld() ? sprintSpeed : walkSpeed;
            Vector3 horizontal = (transform.right * move.x + transform.forward * move.y);
            if (horizontal.sqrMagnitude > 1f) horizontal.Normalize();
            horizontal *= speed;

            // Springen und Schwerkraft
            if (m_Controller.isGrounded)
            {
                m_VerticalVelocity = -2f;
                if (hasControl && JumpPressed())
                    m_VerticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }
            m_VerticalVelocity += gravity * Time.deltaTime;

            m_Controller.Move((horizontal + Vector3.up * m_VerticalVelocity) * Time.deltaTime);

            // Aus der Welt gefallen? Zurück zum Spawn.
            if (transform.position.y < -20f) Respawn();
        }

        private void LateUpdate()
        {
            if (!IsSpawned || !IsOwner || m_Camera == null || cameraPivot == null) return;
            m_Camera.transform.SetPositionAndRotation(
                cameraPivot.position,
                transform.rotation * Quaternion.Euler(m_Pitch, 0f, 0f));
        }

        private void Respawn()
        {
            m_Controller.enabled = false;
            transform.SetPositionAndRotation(m_SpawnPosition, m_SpawnRotation);
            m_Controller.enabled = true;
            m_VerticalVelocity = 0f;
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
        private static bool SprintHeld() => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        private static bool EscapePressed() => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        private static bool ClickPressed() => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        private static Vector2 MousePosition() => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
        private static Vector2 ReadMove() => new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        private static Vector2 ReadLook() => new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 20f;
        private static bool JumpPressed() => Input.GetKeyDown(KeyCode.Space);
        private static bool SprintHeld() => Input.GetKey(KeyCode.LeftShift);
        private static bool EscapePressed() => Input.GetKeyDown(KeyCode.Escape);
        private static bool ClickPressed() => Input.GetMouseButtonDown(0);
        private static Vector2 MousePosition() => Input.mousePosition;
#endif
    }
}
