using UnityEngine;

namespace Project1v1.Player
{
    /// <summary>
    /// Test-Bot (Taste B): steht nur rum, nimmt Treffer an und zeigt den Schaden.
    /// Nur lokal auf dem eigenen PC (nicht vernetzt). Bei 0 HP kippt er um und steht nach 2 s wieder auf.
    /// </summary>
    public class TrainingDummy : MonoBehaviour
    {
        public int maxHealth = 100;

        private int m_Health;
        private float m_FlashUntil;
        private float m_DeadUntil;
        private string m_LastHitText = "";
        private float m_LastHitTime = -10f;
        private Transform m_Model;
        private Renderer[] m_Renderers;
        private Material[] m_OriginalMaterials;

        public bool IsDown => Time.time < m_DeadUntil;

        private void Awake()
        {
            m_Health = maxHealth;
            m_Model = transform.Find(PlayerModelBuilder.RootName);
            m_Renderers = GetComponentsInChildren<Renderer>();
            m_OriginalMaterials = new Material[m_Renderers.Length];
            for (int i = 0; i < m_Renderers.Length; i++) m_OriginalMaterials[i] = m_Renderers[i].sharedMaterial;
        }

        /// <summary>Wird vom Schützen aufgerufen (nur auf dessen PC).</summary>
        public void OnHit(int damage, bool headshot)
        {
            if (IsDown) return;
            m_Health -= damage;
            m_FlashUntil = Time.time + 0.1f;
            m_LastHitTime = Time.time;
            m_LastHitText = headshot ? $"-{damage} KOPF" : $"-{damage}";
            SetFlash(true);

            if (m_Health <= 0)
            {
                m_LastHitText += "  (tot)";
                m_DeadUntil = Time.time + 2f;
                if (m_Model != null) m_Model.localRotation = Quaternion.Euler(-80f, 0f, 0f);
            }
        }

        private void Update()
        {
            if (m_FlashUntil > 0f && Time.time >= m_FlashUntil)
            {
                m_FlashUntil = 0f;
                SetFlash(false);
            }
            if (m_DeadUntil > 0f && Time.time >= m_DeadUntil)
            {
                m_DeadUntil = 0f;
                m_Health = maxHealth;
                if (m_Model != null) m_Model.localRotation = Quaternion.identity;
            }
        }

        private void SetFlash(bool on)
        {
            var red = BlockModel.GetMaterial(new Color(0.9f, 0.1f, 0.1f));
            for (int i = 0; i < m_Renderers.Length; i++)
                if (m_Renderers[i] != null)
                    m_Renderers[i].sharedMaterial = on ? red : m_OriginalMaterials[i];
        }

        private void OnGUI()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.3f);
            if (screen.z <= 0f) return;

            float y = Screen.height - screen.y;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
            GUI.Label(new Rect(screen.x - 80f, y - 12f, 160f, 24f), $"Bot  {Mathf.Max(m_Health, 0)} HP", style);
            if (Time.time - m_LastHitTime < 1.2f)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 0.85f, 0.2f);
                GUI.Label(new Rect(screen.x - 80f, y - 36f, 160f, 24f), m_LastHitText, style);
                GUI.color = old;
            }
        }
    }
}
