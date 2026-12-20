using Project1v1.Player;
using UnityEngine;

namespace Project1v1.Weapons
{
    /// <summary>
    /// Baut die Waffenmodelle aus Blöcken. Der Griff liegt bei (0,0,0), der Lauf zeigt nach +Z.
    /// Jede Waffe hat ein Kind-Objekt "Muzzle" an der Laufmündung (für Mündungsfeuer und Leuchtspur).
    /// </summary>
    public static class WeaponModelBuilder
    {
        public const string MuzzleName = "Muzzle";

        private static readonly Color Olive = new Color(0.3f, 0.36f, 0.22f);
        private static readonly Color OliveDark = new Color(0.22f, 0.27f, 0.16f);
        private static readonly Color Metal = new Color(0.18f, 0.18f, 0.19f);
        private static readonly Color MetalLight = new Color(0.62f, 0.63f, 0.65f);
        private static readonly Color Black = new Color(0.06f, 0.06f, 0.06f);
        private static readonly Color Lens = new Color(0.25f, 0.45f, 0.55f);

        public static Transform Build(WeaponKind kind, Transform parent)
        {
            switch (kind)
            {
                case WeaponKind.Sniper: return BuildSniper(parent);
                case WeaponKind.Knife: return BuildKnife(parent);
                default: return BuildPistol(parent);
            }
        }

        /// <summary>Schweres Repetier-Scharfschützengewehr mit Zielfernrohr (ca. 1,15 m lang).</summary>
        public static Transform BuildSniper(Transform parent)
        {
            var root = new GameObject("Sniper").transform;
            root.SetParent(parent, false);

            BlockModel.Box(root, "Griff", new Vector3(0f, -0.07f, -0.02f), new Vector3(0.04f, 0.12f, 0.05f), Black, new Vector3(-15f, 0f, 0f));
            BlockModel.Box(root, "Abzugbuegel", new Vector3(0f, -0.04f, 0.05f), new Vector3(0.02f, 0.02f, 0.07f), Black);
            BlockModel.Box(root, "Schaft", new Vector3(0f, 0f, -0.25f), new Vector3(0.065f, 0.11f, 0.32f), Olive);
            BlockModel.Box(root, "Schaft_Kappe", new Vector3(0f, 0f, -0.42f), new Vector3(0.07f, 0.13f, 0.03f), Black);
            BlockModel.Box(root, "Wangenauflage", new Vector3(0f, 0.065f, -0.22f), new Vector3(0.055f, 0.03f, 0.18f), OliveDark);
            BlockModel.Box(root, "Gehaeuse", new Vector3(0f, 0.02f, 0.12f), new Vector3(0.075f, 0.1f, 0.4f), Olive);
            BlockModel.Box(root, "Magazin", new Vector3(0f, -0.06f, 0.1f), new Vector3(0.05f, 0.08f, 0.09f), Black);
            BlockModel.Box(root, "Verschluss", new Vector3(0.05f, 0.04f, -0.02f), new Vector3(0.07f, 0.02f, 0.02f), Metal);
            BlockModel.Box(root, "Verschluss_Knopf", new Vector3(0.085f, 0.03f, -0.02f), new Vector3(0.025f, 0.025f, 0.025f), Metal);
            BlockModel.Box(root, "Lauf", new Vector3(0f, 0.035f, 0.6f), new Vector3(0.03f, 0.03f, 0.6f), Metal);
            BlockModel.Box(root, "Muendungsbremse", new Vector3(0f, 0.035f, 0.92f), new Vector3(0.05f, 0.045f, 0.08f), Metal);

            // Zielfernrohr
            BlockModel.Box(root, "ZF_Rohr", new Vector3(0f, 0.12f, 0.1f), new Vector3(0.045f, 0.045f, 0.32f), Black);
            BlockModel.Box(root, "ZF_Okular", new Vector3(0f, 0.12f, -0.07f), new Vector3(0.06f, 0.06f, 0.06f), Black);
            BlockModel.Box(root, "ZF_Objektiv", new Vector3(0f, 0.12f, 0.28f), new Vector3(0.07f, 0.07f, 0.07f), Black);
            BlockModel.Box(root, "ZF_Glas", new Vector3(0f, 0.12f, 0.316f), new Vector3(0.05f, 0.05f, 0.005f), Lens);
            BlockModel.Box(root, "ZF_Montage_A", new Vector3(0f, 0.08f, 0.02f), new Vector3(0.03f, 0.04f, 0.03f), Metal);
            BlockModel.Box(root, "ZF_Montage_B", new Vector3(0f, 0.08f, 0.2f), new Vector3(0.03f, 0.04f, 0.03f), Metal);

            AddMuzzle(root, new Vector3(0f, 0.035f, 0.97f));
            return root;
        }

        /// <summary>Schwere halbautomatische Pistole (ca. 0,27 m lang).</summary>
        public static Transform BuildPistol(Transform parent)
        {
            var root = new GameObject("Pistole").transform;
            root.SetParent(parent, false);

            BlockModel.Box(root, "Griff", new Vector3(0f, -0.04f, -0.01f), new Vector3(0.036f, 0.11f, 0.05f), Black, new Vector3(-12f, 0f, 0f));
            BlockModel.Box(root, "Griffschalen", new Vector3(0f, -0.04f, -0.01f), new Vector3(0.04f, 0.08f, 0.035f), new Color(0.25f, 0.2f, 0.15f), new Vector3(-12f, 0f, 0f));
            BlockModel.Box(root, "Rahmen", new Vector3(0f, 0.025f, 0.06f), new Vector3(0.034f, 0.03f, 0.2f), Metal);
            BlockModel.Box(root, "Abzugbuegel", new Vector3(0f, 0f, 0.04f), new Vector3(0.012f, 0.03f, 0.05f), Metal);
            BlockModel.Box(root, "Schlitten", new Vector3(0f, 0.06f, 0.07f), new Vector3(0.038f, 0.045f, 0.25f), MetalLight);
            BlockModel.Box(root, "Hahn", new Vector3(0f, 0.065f, -0.06f), new Vector3(0.012f, 0.025f, 0.015f), Metal);
            BlockModel.Box(root, "Kimme", new Vector3(0f, 0.088f, -0.04f), new Vector3(0.03f, 0.01f, 0.01f), Black);
            BlockModel.Box(root, "Korn", new Vector3(0f, 0.088f, 0.18f), new Vector3(0.008f, 0.012f, 0.01f), Black);
            BlockModel.Box(root, "Laufmuendung", new Vector3(0f, 0.055f, 0.196f), new Vector3(0.02f, 0.02f, 0.01f), Black);

            AddMuzzle(root, new Vector3(0f, 0.055f, 0.2f));
            return root;
        }

        /// <summary>Kampfmesser (ca. 0,3 m), Klinge zeigt nach vorne.</summary>
        public static Transform BuildKnife(Transform parent)
        {
            var root = new GameObject("Messer").transform;
            root.SetParent(parent, false);

            BlockModel.Box(root, "Griff", new Vector3(0f, 0f, 0f), new Vector3(0.03f, 0.035f, 0.12f), Black);
            BlockModel.Box(root, "Griff_Rillen", new Vector3(0f, 0f, 0f), new Vector3(0.034f, 0.025f, 0.08f), new Color(0.15f, 0.15f, 0.15f));
            BlockModel.Box(root, "Knauf", new Vector3(0f, 0f, -0.065f), new Vector3(0.035f, 0.04f, 0.015f), Metal);
            BlockModel.Box(root, "Parierstange", new Vector3(0f, 0f, 0.065f), new Vector3(0.03f, 0.075f, 0.012f), Metal);
            BlockModel.Box(root, "Klinge", new Vector3(0f, 0.008f, 0.15f), new Vector3(0.006f, 0.035f, 0.16f), MetalLight);
            BlockModel.Box(root, "Klinge_Ruecken", new Vector3(0f, 0.026f, 0.13f), new Vector3(0.008f, 0.006f, 0.12f), Metal);
            BlockModel.Box(root, "Spitze", new Vector3(0f, 0.0f, 0.235f), new Vector3(0.005f, 0.02f, 0.025f), MetalLight, new Vector3(20f, 0f, 0f));

            AddMuzzle(root, new Vector3(0f, 0.005f, 0.24f));
            return root;
        }

        private static void AddMuzzle(Transform root, Vector3 localPos)
        {
            var muzzle = new GameObject(MuzzleName).transform;
            muzzle.SetParent(root, false);
            muzzle.localPosition = localPos;
        }
    }
}
