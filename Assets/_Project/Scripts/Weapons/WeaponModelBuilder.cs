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
        private static readonly Color Wood = new Color(0.45f, 0.27f, 0.14f);
        private static readonly Color WoodDark = new Color(0.32f, 0.19f, 0.1f);
        private static readonly Color Sand = new Color(0.62f, 0.55f, 0.4f);
        private static readonly Color Steel = new Color(0.8f, 0.82f, 0.85f);
        private static readonly Color Wrap = new Color(0.45f, 0.08f, 0.1f);
        private static readonly Color Gold = new Color(0.75f, 0.6f, 0.2f);
        private static readonly Color White = new Color(0.85f, 0.86f, 0.88f);
        private static readonly Color Glow = new Color(0.3f, 0.75f, 1f);

        public static Transform Build(WeaponKind kind, Transform parent)
        {
            switch (kind)
            {
                case WeaponKind.Sniper: return BuildSniper(parent);
                case WeaponKind.Knife: return BuildKnife(parent);
                case WeaponKind.Scout: return BuildScout(parent);
                case WeaponKind.Rifle: return BuildRifle(parent);
                case WeaponKind.Katana: return BuildKatana(parent);
                case WeaponKind.Shotgun: return BuildShotgun(parent);
                case WeaponKind.Smg: return BuildSmg(parent);
                case WeaponKind.Railgun: return BuildRailgun(parent);
                default: return BuildPistol(parent);
            }
        }

        // ================= Detaillierte 3D-Modelle (Poly Haven, CC0) =================
        // Fehlen die Dateien, wird automatisch das Blockmodell gebaut.

        /// <summary>Teil eines Waffenmodells, das sich beim Repetieren bewegt (Kammerstängel).</summary>
        public const string BoltName = "bolt";
        /// <summary>Schlitten der Pistole, der beim Schuss nach hinten springt.</summary>
        public const string SlideName = "slide";

        /// <summary>Schweres Repetiergewehr: detailliertes Gewehr mit großem Zielfernrohr und Mündungsbremse.</summary>
        public static Transform BuildSniper(Transform parent)
        {
            var root = ImportedWeaponModels.Build("rifle", parent, "Sniper");
            if (root == null) return BuildSniperBlocks(parent);
            var scope = root.Find("scope");
            if (scope != null)
            {
                // Großes Zielfernrohr: Original länger und dicker machen, etwas höher setzen.
                scope.localScale = new Vector3(1.5f, 1.5f, 1.9f);
                scope.localPosition += new Vector3(0f, 0.012f, 0f);
            }
            Part(root, "Muendungsbremse", new Vector3(0f, 0.075f, 0.95f), new Vector3(0.032f, 0.032f, 0.07f), Metal);
            Part(root, "Muendungsbremse_Schlitz", new Vector3(0f, 0.075f, 0.95f), new Vector3(0.04f, 0.01f, 0.03f), Black);
            AddMuzzle(root, new Vector3(0f, 0.075f, 0.99f));
            return root;
        }

        /// <summary>Leichtes Repetiergewehr: dasselbe Gewehr, etwas kürzer, mit dem kleinen Original-Zielfernrohr.</summary>
        public static Transform BuildScout(Transform parent)
        {
            if (!ImportedWeaponModels.Has("rifle")) return BuildScoutBlocks(parent);
            var holder = new GameObject("Scout").transform;
            holder.SetParent(parent, false);
            var root = ImportedWeaponModels.Build("rifle", holder, "Scout_Modell");
            root.localScale = new Vector3(0.95f, 0.95f, 0.85f);
            var scope = root.Find("scope");
            if (scope != null) scope.localScale = new Vector3(1.15f, 1.15f, 1.3f);
            AddMuzzle(holder, new Vector3(0f, 0.074f, 0.8f));
            return holder;
        }

        /// <summary>Halbautomatische Pistole mit beweglichem Schlitten.</summary>
        public static Transform BuildPistol(Transform parent)
        {
            var root = ImportedWeaponModels.Build("pistol", parent, "Pistole");
            if (root == null) return BuildPistolBlocks(parent);
            AddMuzzle(root, new Vector3(0f, 0.066f, 0.185f));
            return root;
        }

        /// <summary>Katana mit gewickeltem Griff und gebogener Klinge.</summary>
        public static Transform BuildKatana(Transform parent)
        {
            var root = ImportedWeaponModels.Build("katana", parent, "Katana");
            if (root == null) return BuildKatanaBlocks(parent);
            AddMuzzle(root, new Vector3(0f, 0.03f, 0.85f));
            return root;
        }

        /// <summary>Schweres Repetier-Scharfschützengewehr mit Zielfernrohr (ca. 1,15 m lang).</summary>
        private static Transform BuildSniperBlocks(Transform parent)
        {
            var root = new GameObject("Sniper").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, -0.07f, -0.02f), new Vector3(0.04f, 0.12f, 0.05f), Black, new Vector3(-15f, 0f, 0f));
            Part(root, "Abzugbuegel", new Vector3(0f, -0.04f, 0.05f), new Vector3(0.02f, 0.02f, 0.07f), Black);
            Part(root, "Schaft", new Vector3(0f, 0f, -0.25f), new Vector3(0.065f, 0.11f, 0.32f), Olive);
            Part(root, "Schaft_Kappe", new Vector3(0f, 0f, -0.42f), new Vector3(0.07f, 0.13f, 0.03f), Black);
            Part(root, "Wangenauflage", new Vector3(0f, 0.065f, -0.22f), new Vector3(0.055f, 0.03f, 0.18f), OliveDark);
            Part(root, "Gehaeuse", new Vector3(0f, 0.02f, 0.12f), new Vector3(0.075f, 0.1f, 0.4f), Olive);
            Part(root, "Magazin", new Vector3(0f, -0.06f, 0.1f), new Vector3(0.05f, 0.08f, 0.09f), Black);
            Part(root, BoltName, new Vector3(0.05f, 0.04f, -0.02f), new Vector3(0.07f, 0.02f, 0.02f), Metal);
            Part(root, "Verschluss_Knopf", new Vector3(0.085f, 0.03f, -0.02f), new Vector3(0.025f, 0.025f, 0.025f), Metal);
            Part(root, "Lauf", new Vector3(0f, 0.035f, 0.6f), new Vector3(0.03f, 0.03f, 0.6f), Metal);
            Part(root, "Muendungsbremse", new Vector3(0f, 0.035f, 0.92f), new Vector3(0.05f, 0.045f, 0.08f), Metal);

            // Zielfernrohr
            Part(root, "ZF_Rohr", new Vector3(0f, 0.12f, 0.1f), new Vector3(0.045f, 0.045f, 0.32f), Black);
            Part(root, "ZF_Okular", new Vector3(0f, 0.12f, -0.07f), new Vector3(0.06f, 0.06f, 0.06f), Black);
            Part(root, "ZF_Objektiv", new Vector3(0f, 0.12f, 0.28f), new Vector3(0.07f, 0.07f, 0.07f), Black);
            Part(root, "ZF_Glas", new Vector3(0f, 0.12f, 0.316f), new Vector3(0.05f, 0.05f, 0.005f), Lens);
            Part(root, "ZF_Montage_A", new Vector3(0f, 0.08f, 0.02f), new Vector3(0.03f, 0.04f, 0.03f), Metal);
            Part(root, "ZF_Montage_B", new Vector3(0f, 0.08f, 0.2f), new Vector3(0.03f, 0.04f, 0.03f), Metal);

            AddMuzzle(root, new Vector3(0f, 0.035f, 0.97f));
            return root;
        }

        /// <summary>Schwere halbautomatische Pistole (ca. 0,27 m lang).</summary>
        private static Transform BuildPistolBlocks(Transform parent)
        {
            var root = new GameObject("Pistole").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, -0.04f, -0.01f), new Vector3(0.036f, 0.11f, 0.05f), Black, new Vector3(-12f, 0f, 0f));
            Part(root, "Griffschalen", new Vector3(0f, -0.04f, -0.01f), new Vector3(0.04f, 0.08f, 0.035f), new Color(0.25f, 0.2f, 0.15f), new Vector3(-12f, 0f, 0f));
            Part(root, "Rahmen", new Vector3(0f, 0.025f, 0.06f), new Vector3(0.034f, 0.03f, 0.2f), Metal);
            Part(root, "Abzugbuegel", new Vector3(0f, 0f, 0.04f), new Vector3(0.012f, 0.03f, 0.05f), Metal);
            Part(root, SlideName, new Vector3(0f, 0.06f, 0.07f), new Vector3(0.038f, 0.045f, 0.25f), MetalLight);
            Part(root, "Hahn", new Vector3(0f, 0.065f, -0.06f), new Vector3(0.012f, 0.025f, 0.015f), Metal);
            Part(root, "Kimme", new Vector3(0f, 0.088f, -0.04f), new Vector3(0.03f, 0.01f, 0.01f), Black);
            Part(root, "Korn", new Vector3(0f, 0.088f, 0.18f), new Vector3(0.008f, 0.012f, 0.01f), Black);
            Part(root, "Laufmuendung", new Vector3(0f, 0.055f, 0.196f), new Vector3(0.02f, 0.02f, 0.01f), Black);

            AddMuzzle(root, new Vector3(0f, 0.055f, 0.2f));
            return root;
        }

        /// <summary>
        /// Modernes taktisches Kampfmesser (ca. 0,32 m, eigenes Design): gummierter Griff mit Fingermulden,
        /// schmale Parierstange, Klinge mit Hohlkehle, heller Schneidenfase, Sägerücken und schräger Spitze.
        /// Die Klinge zeigt nach vorne (+Z), die Schneide nach unten.
        /// </summary>
        public static Transform BuildKnife(Transform parent)
        {
            var root = new GameObject("Messer").transform;
            root.SetParent(parent, false);

            var grip = new Color(0.12f, 0.13f, 0.12f);
            var gripTex = new Color(0.2f, 0.22f, 0.2f);
            var accent = new Color(0.85f, 0.45f, 0.1f);
            var bladeDark = new Color(0.32f, 0.33f, 0.35f);
            var edge = new Color(0.88f, 0.9f, 0.93f);

            // Griff: Grundkörper, Mulden, Struktur, Knauf mit Fangriemen-Öse
            Part(root, "Griff", new Vector3(0f, -0.003f, -0.005f), new Vector3(0.028f, 0.032f, 0.125f), grip);
            Part(root, "Griff_Bauch", new Vector3(0f, -0.016f, -0.01f), new Vector3(0.03f, 0.014f, 0.06f), grip);
            for (int i = 0; i < 4; i++)
                Part(root, "Fingermulde", new Vector3(0f, -0.022f, 0.035f - i * 0.025f), new Vector3(0.031f, 0.006f, 0.012f), Black);
            for (int i = 0; i < 6; i++)
                Part(root, "Griff_Struktur", new Vector3(0f, 0.012f, 0.045f - i * 0.018f), new Vector3(0.031f, 0.005f, 0.008f), gripTex);
            Part(root, "Griff_Akzent", new Vector3(0f, 0.002f, -0.005f), new Vector3(0.032f, 0.004f, 0.1f), accent);
            Part(root, "Knauf", new Vector3(0f, -0.002f, -0.075f), new Vector3(0.03f, 0.036f, 0.022f), Metal);
            Part(root, "Knauf_Spitze", new Vector3(0f, -0.004f, -0.089f), new Vector3(0.018f, 0.022f, 0.012f), Metal, new Vector3(0f, 0f, 45f));
            Part(root, "Oese", new Vector3(0f, 0.014f, -0.08f), new Vector3(0.033f, 0.008f, 0.008f), Black);

            // Parierstange (unten länger als oben, leicht nach vorne geneigt)
            Part(root, "Parierstange", new Vector3(0f, -0.004f, 0.062f), new Vector3(0.034f, 0.062f, 0.01f), Metal, new Vector3(-8f, 0f, 0f));
            Part(root, "Parier_Unten", new Vector3(0f, -0.036f, 0.066f), new Vector3(0.022f, 0.012f, 0.012f), Metal, new Vector3(-25f, 0f, 0f));
            Part(root, "Ricasso", new Vector3(0f, 0.004f, 0.078f), new Vector3(0.008f, 0.03f, 0.022f), bladeDark);

            // Klinge
            Part(root, "Klinge", new Vector3(0f, 0.006f, 0.15f), new Vector3(0.0065f, 0.034f, 0.13f), bladeDark);
            Part(root, "Schneide", new Vector3(0f, -0.0125f, 0.152f), new Vector3(0.005f, 0.007f, 0.132f), edge);
            Part(root, "Hohlkehle_L", new Vector3(0.0034f, 0.009f, 0.135f), new Vector3(0.001f, 0.006f, 0.08f), Black);
            Part(root, "Hohlkehle_R", new Vector3(-0.0034f, 0.009f, 0.135f), new Vector3(0.001f, 0.006f, 0.08f), Black);
            Part(root, "Ruecken", new Vector3(0f, 0.0235f, 0.135f), new Vector3(0.0075f, 0.004f, 0.1f), Metal);
            for (int i = 0; i < 6; i++)
                Part(root, "Saegezahn", new Vector3(0f, 0.0265f, 0.098f + i * 0.012f), new Vector3(0.006f, 0.006f, 0.006f), Metal, new Vector3(45f, 0f, 0f));

            // Spitze: schräger Rücken (Clip-Point) und leicht hochgezogene Schneide
            Part(root, "Spitze_Ruecken", new Vector3(0f, 0.012f, 0.232f), new Vector3(0.006f, 0.008f, 0.05f), bladeDark, new Vector3(22f, 0f, 0f));
            Part(root, "Spitze_Klinge", new Vector3(0f, 0.0f, 0.232f), new Vector3(0.0055f, 0.02f, 0.04f), bladeDark, new Vector3(-12f, 0f, 0f));
            Part(root, "Spitze_Schneide", new Vector3(0f, -0.007f, 0.236f), new Vector3(0.0045f, 0.006f, 0.045f), edge, new Vector3(-18f, 0f, 0f));
            Part(root, "Spitze_Ende", new Vector3(0f, 0.003f, 0.257f), new Vector3(0.004f, 0.008f, 0.012f), edge, new Vector3(20f, 0f, 0f));

            AddMuzzle(root, new Vector3(0f, 0.003f, 0.26f));
            return root;
        }

        /// <summary>Leichtes Repetiergewehr mit kurzem Zielfernrohr (ca. 1 m), sandfarben.</summary>
        private static Transform BuildScoutBlocks(Transform parent)
        {
            var root = new GameObject("Scout").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, -0.06f, -0.02f), new Vector3(0.035f, 0.1f, 0.045f), Black, new Vector3(-18f, 0f, 0f));
            Part(root, "Schaft", new Vector3(0f, -0.005f, -0.24f), new Vector3(0.045f, 0.08f, 0.3f), Sand);
            Part(root, "Schaft_Loch", new Vector3(0f, -0.005f, -0.24f), new Vector3(0.05f, 0.03f, 0.14f), Black);
            Part(root, "Gehaeuse", new Vector3(0f, 0.02f, 0.1f), new Vector3(0.055f, 0.075f, 0.34f), Sand);
            Part(root, "Magazin", new Vector3(0f, -0.04f, 0.07f), new Vector3(0.035f, 0.06f, 0.06f), Black);
            Part(root, BoltName, new Vector3(0.04f, 0.035f, -0.01f), new Vector3(0.05f, 0.015f, 0.015f), Metal);
            Part(root, "Lauf", new Vector3(0f, 0.03f, 0.5f), new Vector3(0.022f, 0.022f, 0.5f), Metal);
            Part(root, "Zweibein", new Vector3(0f, 0.005f, 0.34f), new Vector3(0.05f, 0.02f, 0.03f), Black);

            Part(root, "ZF_Rohr", new Vector3(0f, 0.1f, 0.08f), new Vector3(0.035f, 0.035f, 0.22f), Black);
            Part(root, "ZF_Okular", new Vector3(0f, 0.1f, -0.04f), new Vector3(0.045f, 0.045f, 0.04f), Black);
            Part(root, "ZF_Objektiv", new Vector3(0f, 0.1f, 0.2f), new Vector3(0.05f, 0.05f, 0.04f), Black);
            Part(root, "ZF_Glas", new Vector3(0f, 0.1f, 0.221f), new Vector3(0.036f, 0.036f, 0.004f), Lens);
            Part(root, "ZF_Montage", new Vector3(0f, 0.067f, 0.08f), new Vector3(0.025f, 0.03f, 0.12f), Metal);

            AddMuzzle(root, new Vector3(0f, 0.03f, 0.76f));
            return root;
        }

        /// <summary>Sturmgewehr mit Holzschaft und gebogenem Magazin (ca. 0,9 m).</summary>
        public static Transform BuildRifle(Transform parent)
        {
            var root = new GameObject("Sturmgewehr").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, -0.065f, -0.02f), new Vector3(0.035f, 0.1f, 0.045f), WoodDark, new Vector3(-15f, 0f, 0f));
            Part(root, "Schaft", new Vector3(0f, -0.02f, -0.25f), new Vector3(0.045f, 0.085f, 0.3f), Wood, new Vector3(4f, 0f, 0f));
            Part(root, "Gehaeuse", new Vector3(0f, 0.02f, 0.08f), new Vector3(0.055f, 0.075f, 0.3f), Metal);
            Part(root, "Deckel", new Vector3(0f, 0.062f, 0.06f), new Vector3(0.05f, 0.015f, 0.24f), Metal);
            Part(root, "Handschutz", new Vector3(0f, 0.015f, 0.32f), new Vector3(0.05f, 0.06f, 0.18f), Wood);
            Part(root, "Gasrohr", new Vector3(0f, 0.06f, 0.36f), new Vector3(0.025f, 0.025f, 0.2f), Metal);
            Part(root, "Lauf", new Vector3(0f, 0.025f, 0.52f), new Vector3(0.02f, 0.02f, 0.26f), Black);
            Part(root, "Korn", new Vector3(0f, 0.065f, 0.6f), new Vector3(0.01f, 0.035f, 0.01f), Black);
            Part(root, "Magazin_Oben", new Vector3(0f, -0.05f, 0.14f), new Vector3(0.03f, 0.08f, 0.06f), Black, new Vector3(10f, 0f, 0f));
            Part(root, "Magazin_Unten", new Vector3(0f, -0.12f, 0.17f), new Vector3(0.03f, 0.08f, 0.06f), Black, new Vector3(25f, 0f, 0f));

            AddMuzzle(root, new Vector3(0f, 0.025f, 0.66f));
            return root;
        }

        /// <summary>Langes Schwert mit rotem Griffband (ca. 1 m), Klinge zeigt nach vorne.</summary>
        private static Transform BuildKatanaBlocks(Transform parent)
        {
            var root = new GameObject("Katana").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, 0f, -0.05f), new Vector3(0.03f, 0.035f, 0.24f), Black);
            for (int i = 0; i < 5; i++)
                Part(root, "Griffband", new Vector3(0f, 0f, -0.15f + i * 0.045f), new Vector3(0.034f, 0.039f, 0.02f), Wrap, new Vector3(0f, 0f, 45f));
            Part(root, "Knauf", new Vector3(0f, 0f, -0.175f), new Vector3(0.036f, 0.041f, 0.015f), Gold);
            Part(root, "Stichblatt", new Vector3(0f, 0f, 0.075f), new Vector3(0.075f, 0.085f, 0.012f), Gold);
            Part(root, "Klinge", new Vector3(0f, 0.01f, 0.43f), new Vector3(0.008f, 0.032f, 0.7f), Steel, new Vector3(-2f, 0f, 0f));
            Part(root, "Klinge_Ruecken", new Vector3(0f, 0.03f, 0.42f), new Vector3(0.01f, 0.008f, 0.66f), MetalLight, new Vector3(-2f, 0f, 0f));
            Part(root, "Spitze", new Vector3(0f, 0.025f, 0.79f), new Vector3(0.007f, 0.022f, 0.04f), Steel, new Vector3(25f, 0f, 0f));

            AddMuzzle(root, new Vector3(0f, 0.025f, 0.8f));
            return root;
        }

        /// <summary>Pump-Schrotflinte mit dickem Lauf und Holzpumpe (ca. 0,9 m).</summary>
        public static Transform BuildShotgun(Transform parent)
        {
            var root = new GameObject("Schrotflinte").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, -0.06f, -0.03f), new Vector3(0.035f, 0.09f, 0.045f), Black, new Vector3(-20f, 0f, 0f));
            Part(root, "Schaft", new Vector3(0f, -0.02f, -0.25f), new Vector3(0.05f, 0.09f, 0.3f), Black, new Vector3(5f, 0f, 0f));
            Part(root, "Gehaeuse", new Vector3(0f, 0.02f, 0.06f), new Vector3(0.06f, 0.08f, 0.24f), Metal);
            Part(root, "Lauf", new Vector3(0f, 0.045f, 0.4f), new Vector3(0.04f, 0.04f, 0.5f), Black);
            Part(root, "Roehrenmagazin", new Vector3(0f, -0.005f, 0.36f), new Vector3(0.032f, 0.032f, 0.42f), Metal);
            Part(root, "Pumpe", new Vector3(0f, -0.005f, 0.34f), new Vector3(0.05f, 0.05f, 0.16f), Wood);
            Part(root, "Korn", new Vector3(0f, 0.07f, 0.63f), new Vector3(0.012f, 0.012f, 0.012f), Gold);

            AddMuzzle(root, new Vector3(0f, 0.045f, 0.66f));
            return root;
        }

        /// <summary>Kompakte Maschinenpistole mit langem Magazin (ca. 0,45 m).</summary>
        public static Transform BuildSmg(Transform parent)
        {
            var root = new GameObject("MP").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, -0.055f, -0.01f), new Vector3(0.034f, 0.09f, 0.045f), Black, new Vector3(-12f, 0f, 0f));
            Part(root, "Gehaeuse", new Vector3(0f, 0.025f, 0.06f), new Vector3(0.05f, 0.07f, 0.28f), Metal);
            Part(root, "Schulterstuetze", new Vector3(0f, 0.01f, -0.16f), new Vector3(0.02f, 0.05f, 0.18f), Black);
            Part(root, "Schulterplatte", new Vector3(0f, 0.0f, -0.25f), new Vector3(0.04f, 0.08f, 0.015f), Black);
            Part(root, "Magazin", new Vector3(0f, -0.08f, 0.1f), new Vector3(0.028f, 0.15f, 0.04f), Black);
            Part(root, "Vordergriff", new Vector3(0f, -0.04f, 0.18f), new Vector3(0.03f, 0.06f, 0.03f), Black);
            Part(root, "Lauf", new Vector3(0f, 0.035f, 0.25f), new Vector3(0.022f, 0.022f, 0.12f), Black);
            Part(root, "Visier", new Vector3(0f, 0.07f, 0.0f), new Vector3(0.03f, 0.02f, 0.04f), Black);

            AddMuzzle(root, new Vector3(0f, 0.035f, 0.31f));
            return root;
        }

        /// <summary>Futuristische Railgun: weißes Gehäuse mit blau leuchtenden Spulen (ca. 0,85 m).</summary>
        public static Transform BuildRailgun(Transform parent)
        {
            var root = new GameObject("Railgun").transform;
            root.SetParent(parent, false);

            Part(root, "Griff", new Vector3(0f, -0.06f, -0.02f), new Vector3(0.036f, 0.1f, 0.045f), Black, new Vector3(-15f, 0f, 0f));
            Part(root, "Schaft", new Vector3(0f, 0.0f, -0.2f), new Vector3(0.05f, 0.08f, 0.22f), White);
            Part(root, "Gehaeuse", new Vector3(0f, 0.025f, 0.1f), new Vector3(0.07f, 0.09f, 0.32f), White);
            Part(root, "Batterie", new Vector3(0f, -0.05f, 0.12f), new Vector3(0.045f, 0.06f, 0.1f), Metal);
            Part(root, "Schiene_Oben", new Vector3(0f, 0.06f, 0.45f), new Vector3(0.05f, 0.015f, 0.4f), Metal);
            Part(root, "Schiene_Unten", new Vector3(0f, 0.0f, 0.45f), new Vector3(0.05f, 0.015f, 0.4f), Metal);
            for (int i = 0; i < 4; i++)
                Part(root, "Spule", new Vector3(0f, 0.03f, 0.3f + i * 0.09f), new Vector3(0.065f, 0.075f, 0.025f), Glow);
            Part(root, "Kern", new Vector3(0f, 0.03f, 0.45f), new Vector3(0.012f, 0.012f, 0.4f), Glow);
            Part(root, "Anzeige", new Vector3(0.037f, 0.04f, 0.05f), new Vector3(0.005f, 0.03f, 0.08f), Glow);

            AddMuzzle(root, new Vector3(0f, 0.03f, 0.66f));
            return root;
        }

        // ================= Teile mit passender Oberfläche =================

        /// <summary>Namen von Teilen, die rund gebaut werden (Zylinder entlang Z).</summary>
        private static readonly string[] s_RoundParts =
        {
            "Lauf", "Muendungsbremse", "ZF_Rohr", "ZF_Okular", "ZF_Objektiv", "Gasrohr", "Roehrenmagazin", "Kern", "Pumpe",
        };

        /// <summary>
        /// Baut ein Teil der Waffe. Die Oberfläche (Metall, Gummi, Holz ...) ergibt sich aus Farbe und Name,
        /// Läufe und Zielfernrohre werden automatisch rund.
        /// </summary>
        private static Transform Part(Transform root, string name, Vector3 center, Vector3 size, Color color,
                                      Vector3? euler = null)
        {
            var surface = SurfaceFor(name, color);
            if (euler == null)
            {
                foreach (var prefix in s_RoundParts)
                    if (name.StartsWith(prefix))
                        return BlockModel.Cylinder(root, name, center, new Vector2(size.x, size.y), size.z, color, surface);
            }
            return BlockModel.Box(root, name, center, size, color, surface, euler);
        }

        private static Surface SurfaceFor(string name, Color color)
        {
            if (name.Contains("Glas")) return Surface.Glass;
            if (color == Glow) return Surface.Glow;
            if (name.StartsWith("Klinge") || name.StartsWith("Schneide") || name.StartsWith("Spitze")
                || name.StartsWith("Saegezahn") || name.StartsWith("Ricasso")) return Surface.Polished;
            if (color == Metal) return Surface.Metal;
            if (color == MetalLight || color == Steel || color == Gold) return Surface.Polished;
            if (color == Wood || color == WoodDark) return Surface.Wood;
            if (color == Wrap) return Surface.Cloth;
            if (color == Olive || color == OliveDark || color == Sand || color == White) return Surface.Plastic;
            if (name.StartsWith("Parier") || name.StartsWith("Knauf")) return Surface.Metal;
            if (name.Contains("Akzent")) return Surface.Plastic;
            return Surface.Rubber; // Griffe, Magazine, schwarze Teile
        }

        private static void AddMuzzle(Transform root, Vector3 localPos)
        {
            var muzzle = new GameObject(MuzzleName).transform;
            muzzle.SetParent(root, false);
            muzzle.localPosition = localPos;
        }
    }
}
