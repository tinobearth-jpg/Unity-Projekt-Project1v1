using UnityEngine;

namespace Project1v1.Player
{
    /// <summary>
    /// Baut die Spielerfigur aus Blöcken: Soldat im Retro-Look der frühen 2000er
    /// (Helm, Gesicht, Weste in Teamfarbe, Hose, Stiefel, Arme halten die Waffe).
    /// Füße bei y = 0, Blick nach +Z, ca. 1,95 m groß.
    /// </summary>
    public static class PlayerModelBuilder
    {
        public const string RootName = "Model";
        public const string WeaponAnchorName = "WeaponAnchor";

        // Farben
        private static readonly Color Skin = new Color(0.86f, 0.67f, 0.52f);
        private static readonly Color SkinDark = new Color(0.74f, 0.55f, 0.42f);
        private static readonly Color Pants = new Color(0.27f, 0.3f, 0.24f);
        private static readonly Color Shirt = new Color(0.33f, 0.36f, 0.3f);
        private static readonly Color Boots = new Color(0.12f, 0.1f, 0.08f);
        private static readonly Color Black = new Color(0.07f, 0.07f, 0.07f);
        private static readonly Color Helmet = new Color(0.22f, 0.26f, 0.2f);
        private static readonly Color Gloves = new Color(0.1f, 0.1f, 0.1f);
        private static readonly Color EyeWhite = new Color(0.95f, 0.95f, 0.92f);
        private static readonly Color Mouth = new Color(0.45f, 0.18f, 0.16f);
        private static readonly Color Hair = new Color(0.2f, 0.14f, 0.09f);

        public static Transform Build(Transform player, Color teamColor)
        {
            var root = new GameObject(RootName).transform;
            root.SetParent(player, false);

            // Beine und Stiefel
            for (int s = -1; s <= 1; s += 2)
            {
                string side = s < 0 ? "L" : "R";
                BlockModel.Box(root, "Stiefel_" + side, new Vector3(0.12f * s, 0.07f, 0.03f), new Vector3(0.2f, 0.14f, 0.32f), Boots);
                BlockModel.Box(root, "Bein_" + side, new Vector3(0.12f * s, 0.53f, 0f), new Vector3(0.19f, 0.8f, 0.21f), Pants);
                BlockModel.Box(root, "Knieschoner_" + side, new Vector3(0.12f * s, 0.5f, 0.11f), new Vector3(0.17f, 0.13f, 0.03f), Black);
                BlockModel.Box(root, "Beintasche_" + side, new Vector3(0.22f * s, 0.7f, 0f), new Vector3(0.05f, 0.16f, 0.14f), Pants * 0.85f);
            }

            // Oberkörper
            BlockModel.Box(root, "Guertel", new Vector3(0f, 0.95f, 0f), new Vector3(0.48f, 0.08f, 0.26f), Black);
            BlockModel.Box(root, "Torso", new Vector3(0f, 1.22f, 0f), new Vector3(0.46f, 0.5f, 0.25f), Shirt);
            BlockModel.Box(root, "Team_Weste", new Vector3(0f, 1.24f, 0f), new Vector3(0.5f, 0.4f, 0.31f), teamColor);
            BlockModel.Box(root, "Westentasche_L", new Vector3(-0.12f, 1.12f, 0.165f), new Vector3(0.12f, 0.12f, 0.04f), Black);
            BlockModel.Box(root, "Westentasche_R", new Vector3(0.12f, 1.12f, 0.165f), new Vector3(0.12f, 0.12f, 0.04f), Black);
            BlockModel.Box(root, "Schulter_L", new Vector3(-0.29f, 1.43f, 0f), new Vector3(0.14f, 0.12f, 0.22f), Shirt);
            BlockModel.Box(root, "Schulter_R", new Vector3(0.29f, 1.43f, 0f), new Vector3(0.14f, 0.12f, 0.22f), Shirt);

            // Hals und Kopf
            BlockModel.Box(root, "Hals", new Vector3(0f, 1.53f, 0f), new Vector3(0.13f, 0.08f, 0.13f), Skin);
            var head = new GameObject("Kopf").transform;
            head.SetParent(root, false);
            head.localPosition = new Vector3(0f, 1.72f, 0f);
            BuildHead(head);

            // Arme: halten die Waffe vor dem Körper (rechte Hand am Griff, linke vorne).
            Vector3 shoulderR = new Vector3(0.29f, 1.42f, 0f), elbowR = new Vector3(0.3f, 1.17f, 0.18f), handR = new Vector3(0.12f, 1.27f, 0.4f);
            Vector3 shoulderL = new Vector3(-0.29f, 1.42f, 0f), elbowL = new Vector3(-0.27f, 1.18f, 0.26f), handL = new Vector3(-0.03f, 1.3f, 0.6f);
            BlockModel.Limb(root, "Oberarm_R", shoulderR, elbowR, 0.12f, Shirt);
            BlockModel.Limb(root, "Unterarm_R", elbowR, handR, 0.1f, Shirt);
            BlockModel.Box(root, "Hand_R", handR, Vector3.one * 0.09f, Gloves);
            BlockModel.Limb(root, "Oberarm_L", shoulderL, elbowL, 0.12f, Shirt);
            BlockModel.Limb(root, "Unterarm_L", elbowL, handL, 0.1f, Shirt);
            BlockModel.Box(root, "Hand_L", handL, Vector3.one * 0.09f, Gloves);

            // Hier wird die Waffe in die rechte Hand gesetzt.
            var anchor = new GameObject(WeaponAnchorName).transform;
            anchor.SetParent(root, false);
            anchor.localPosition = handR;
            return root;
        }

        private static void BuildHead(Transform head)
        {
            // Kopf ca. 0,26 x 0,3 x 0,27; Gesicht zeigt nach +Z (z = 0.135).
            BlockModel.Box(head, "Schaedel", Vector3.zero, new Vector3(0.26f, 0.3f, 0.27f), Skin);
            BlockModel.Box(head, "Ohr_L", new Vector3(-0.14f, 0.01f, 0f), new Vector3(0.03f, 0.07f, 0.05f), SkinDark);
            BlockModel.Box(head, "Ohr_R", new Vector3(0.14f, 0.01f, 0f), new Vector3(0.03f, 0.07f, 0.05f), SkinDark);
            BlockModel.Box(head, "Haare_Nacken", new Vector3(0f, 0.02f, -0.13f), new Vector3(0.25f, 0.12f, 0.03f), Hair);

            // Gesicht
            const float front = 0.137f;
            for (int s = -1; s <= 1; s += 2)
            {
                string side = s < 0 ? "L" : "R";
                BlockModel.Box(head, "Auge_" + side, new Vector3(0.06f * s, 0.035f, front), new Vector3(0.065f, 0.035f, 0.01f), EyeWhite);
                BlockModel.Box(head, "Pupille_" + side, new Vector3(0.055f * s, 0.033f, front + 0.005f), new Vector3(0.028f, 0.03f, 0.01f), Black);
                BlockModel.Box(head, "Augenbraue_" + side, new Vector3(0.06f * s, 0.07f, front + 0.002f), new Vector3(0.075f, 0.018f, 0.012f), Hair);
            }
            BlockModel.Box(head, "Nase", new Vector3(0f, -0.01f, front + 0.015f), new Vector3(0.04f, 0.07f, 0.04f), SkinDark);
            BlockModel.Box(head, "Mund", new Vector3(0f, -0.075f, front), new Vector3(0.09f, 0.02f, 0.012f), Mouth);
            BlockModel.Box(head, "Kinn", new Vector3(0f, -0.13f, 0.01f), new Vector3(0.2f, 0.05f, 0.24f), SkinDark);

            // Helm mit Rand und Brille obendrauf
            BlockModel.Box(head, "Helm", new Vector3(0f, 0.15f, -0.005f), new Vector3(0.3f, 0.11f, 0.31f), Helmet);
            BlockModel.Box(head, "Helm_Rand", new Vector3(0f, 0.105f, 0f), new Vector3(0.32f, 0.03f, 0.33f), Helmet * 0.85f);
            BlockModel.Box(head, "Brille", new Vector3(0f, 0.15f, 0.16f), new Vector3(0.2f, 0.05f, 0.03f), Black);
            BlockModel.Box(head, "Brille_Glas", new Vector3(0f, 0.15f, 0.176f), new Vector3(0.16f, 0.03f, 0.01f), new Color(0.35f, 0.55f, 0.6f));
        }
    }
}
