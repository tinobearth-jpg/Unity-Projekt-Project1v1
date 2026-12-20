using UnityEngine;

namespace Project1v1.Player
{
    /// <summary>
    /// Baut die Spielerfigur aus Grundkörpern: moderner Soldat mit Helm, Headset, Schutzbrille,
    /// Plattenträger-Weste in Teamfarbe, Taschen, Funkgerät, Knie- und Ellbogenschonern.
    /// Jedes Teil hat eine passende Oberfläche (Stoff, Gummi, Kunststoff, Metall, Haut).
    /// Füße bei y = 0, Blick nach +Z, ca. 1,95 m groß. Teile mit "Team_" im Namen bekommen die Teamfarbe.
    /// </summary>
    public static class PlayerModelBuilder
    {
        public const string RootName = "Model";
        public const string WeaponAnchorName = "WeaponAnchor";

        // Farben
        private static readonly Color Skin = new Color(0.86f, 0.67f, 0.52f);
        private static readonly Color SkinDark = new Color(0.76f, 0.57f, 0.44f);
        private static readonly Color Pants = new Color(0.27f, 0.29f, 0.25f);
        private static readonly Color Shirt = new Color(0.32f, 0.34f, 0.3f);
        private static readonly Color Gear = new Color(0.17f, 0.18f, 0.16f);
        private static readonly Color Boots = new Color(0.14f, 0.11f, 0.09f);
        private static readonly Color Sole = new Color(0.06f, 0.06f, 0.06f);
        private static readonly Color Black = new Color(0.07f, 0.07f, 0.07f);
        private static readonly Color Helmet = new Color(0.24f, 0.27f, 0.22f);
        private static readonly Color Gloves = new Color(0.11f, 0.11f, 0.11f);
        private static readonly Color Metal = new Color(0.35f, 0.36f, 0.38f);
        private static readonly Color EyeWhite = new Color(0.95f, 0.95f, 0.92f);
        private static readonly Color Iris = new Color(0.2f, 0.25f, 0.3f);
        private static readonly Color Mouth = new Color(0.5f, 0.24f, 0.22f);
        private static readonly Color Hair = new Color(0.2f, 0.14f, 0.09f);
        private static readonly Color Lens = new Color(0.18f, 0.3f, 0.35f);

        public static Transform Build(Transform player, Color teamColor)
        {
            var root = new GameObject(RootName).transform;
            root.SetParent(player, false);

            BuildLegs(root);
            BuildTorso(root, teamColor);

            // Hals und Kopf
            BlockModel.Cylinder(root, "Hals", new Vector3(0f, 1.54f, 0f), 0.12f, 0.1f, Skin, Surface.Skin, new Vector3(90f, 0f, 0f));
            var head = new GameObject("Kopf").transform;
            head.SetParent(root, false);
            head.localPosition = new Vector3(0f, 1.72f, 0f);
            BuildHead(head);

            // Arme: halten die Waffe vor dem Körper (rechte Hand am Griff, linke vorne).
            Vector3 shoulderR = new Vector3(0.29f, 1.42f, 0f), elbowR = new Vector3(0.3f, 1.17f, 0.18f), handR = new Vector3(0.12f, 1.27f, 0.4f);
            Vector3 shoulderL = new Vector3(-0.29f, 1.42f, 0f), elbowL = new Vector3(-0.27f, 1.18f, 0.26f), handL = new Vector3(-0.03f, 1.3f, 0.6f);
            BuildArm(root, "R", shoulderR, elbowR, handR);
            BuildArm(root, "L", shoulderL, elbowL, handL);

            // Hier wird die Waffe in die rechte Hand gesetzt.
            var anchor = new GameObject(WeaponAnchorName).transform;
            anchor.SetParent(root, false);
            anchor.localPosition = handR;
            return root;
        }

        private static void BuildLegs(Transform root)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                string side = s < 0 ? "L" : "R";
                float x = 0.12f * s;

                // Stiefel mit Sohle und Schnürung
                BlockModel.Box(root, "Sohle_" + side, new Vector3(x, 0.02f, 0.035f), new Vector3(0.18f, 0.04f, 0.31f), Sole, Surface.Rubber);
                BlockModel.Box(root, "Stiefel_" + side, new Vector3(x, 0.09f, 0.03f), new Vector3(0.17f, 0.12f, 0.28f), Boots, Surface.Rubber);
                BlockModel.Box(root, "Stiefelschaft_" + side, new Vector3(x, 0.19f, -0.005f), new Vector3(0.16f, 0.14f, 0.18f), Boots, Surface.Rubber);
                BlockModel.Box(root, "Schnuerung_" + side, new Vector3(x, 0.16f, 0.09f), new Vector3(0.06f, 0.12f, 0.02f), Sole, Surface.Cloth, new Vector3(-20f, 0f, 0f));

                // Bein: Unterschenkel und Oberschenkel rund
                BlockModel.RoundLimb(root, "Schienbein_" + side, new Vector3(x, 0.26f, 0f), new Vector3(x, 0.5f, 0.01f), 0.16f, Pants, Surface.Cloth);
                BlockModel.RoundLimb(root, "Oberschenkel_" + side, new Vector3(x, 0.55f, 0.01f), new Vector3(x * 0.95f, 0.88f, 0f), 0.19f, Pants, Surface.Cloth);
                BlockModel.Box(root, "Knieschoner_" + side, new Vector3(x, 0.52f, 0.085f), new Vector3(0.14f, 0.13f, 0.04f), Gear, Surface.Plastic);
                BlockModel.Box(root, "Knieschoner_Riemen_" + side, new Vector3(x, 0.52f, 0f), new Vector3(0.175f, 0.03f, 0.17f), Black, Surface.Rubber);
                BlockModel.Box(root, "Beintasche_" + side, new Vector3(0.205f * s, 0.72f, 0f), new Vector3(0.05f, 0.15f, 0.13f), Pants * 0.82f, Surface.Cloth);
            }

            // Pistolenholster am rechten Bein
            BlockModel.Box(root, "Holster", new Vector3(0.22f, 0.78f, -0.03f), new Vector3(0.05f, 0.17f, 0.1f), Gear, Surface.Plastic);
            BlockModel.Box(root, "Holster_Riemen", new Vector3(0.13f, 0.72f, 0f), new Vector3(0.2f, 0.025f, 0.2f), Black, Surface.Rubber);
        }

        private static void BuildTorso(Transform root, Color teamColor)
        {
            // Gürtel mit Schnalle und Taschen
            BlockModel.Box(root, "Guertel", new Vector3(0f, 0.95f, 0f), new Vector3(0.47f, 0.08f, 0.26f), Gear, Surface.Cloth);
            BlockModel.Box(root, "Schnalle", new Vector3(0f, 0.95f, 0.132f), new Vector3(0.07f, 0.05f, 0.01f), Metal, Surface.Metal);
            BlockModel.Box(root, "Guerteltasche_L", new Vector3(-0.2f, 0.94f, 0.09f), new Vector3(0.08f, 0.1f, 0.06f), Gear, Surface.Cloth);
            BlockModel.Box(root, "Guerteltasche_Hinten", new Vector3(0f, 0.94f, -0.15f), new Vector3(0.16f, 0.09f, 0.05f), Gear, Surface.Cloth);

            // Hemd (Körper) und runde Schultern
            BlockModel.Box(root, "Torso", new Vector3(0f, 1.22f, 0f), new Vector3(0.44f, 0.5f, 0.24f), Shirt, Surface.Cloth);
            BlockModel.Box(root, "Kragen", new Vector3(0f, 1.48f, -0.01f), new Vector3(0.2f, 0.04f, 0.17f), Shirt * 0.9f, Surface.Cloth);
            BlockModel.Sphere(root, "Schulter_L", new Vector3(-0.27f, 1.42f, 0f), new Vector3(0.17f, 0.15f, 0.2f), Shirt, Surface.Cloth);
            BlockModel.Sphere(root, "Schulter_R", new Vector3(0.27f, 1.42f, 0f), new Vector3(0.17f, 0.15f, 0.2f), Shirt, Surface.Cloth);

            // Plattenträger-Weste in Teamfarbe (vorne und hinten je eine Platte, Seiten, Schulterriemen)
            BlockModel.Box(root, "Team_Weste", new Vector3(0f, 1.24f, 0f), new Vector3(0.48f, 0.38f, 0.29f), teamColor, Surface.Cloth);
            BlockModel.Box(root, "Team_Platte_Vorne", new Vector3(0f, 1.27f, 0.15f), new Vector3(0.36f, 0.32f, 0.03f), teamColor, Surface.Cloth);
            BlockModel.Box(root, "Team_Platte_Hinten", new Vector3(0f, 1.27f, -0.15f), new Vector3(0.38f, 0.34f, 0.03f), teamColor, Surface.Cloth);
            BlockModel.Box(root, "Team_Riemen_L", new Vector3(-0.13f, 1.45f, 0f), new Vector3(0.07f, 0.03f, 0.3f), teamColor, Surface.Cloth);
            BlockModel.Box(root, "Team_Riemen_R", new Vector3(0.13f, 1.45f, 0f), new Vector3(0.07f, 0.03f, 0.3f), teamColor, Surface.Cloth);
            BlockModel.Box(root, "Kummerbund", new Vector3(0f, 1.1f, 0f), new Vector3(0.5f, 0.08f, 0.3f), Gear, Surface.Cloth);

            // Magazintaschen vorne (3 Stück) mit Klappen, Funkgerät hinten mit Antenne
            for (int i = -1; i <= 1; i++)
            {
                BlockModel.Box(root, "Magtasche", new Vector3(0.11f * i, 1.15f, 0.185f), new Vector3(0.095f, 0.13f, 0.05f), Gear, Surface.Cloth);
                BlockModel.Box(root, "Magtasche_Klappe", new Vector3(0.11f * i, 1.215f, 0.19f), new Vector3(0.1f, 0.025f, 0.055f), Black, Surface.Rubber);
            }
            BlockModel.Box(root, "Patch", new Vector3(-0.1f, 1.37f, 0.168f), new Vector3(0.09f, 0.05f, 0.005f), Black, Surface.Rubber);
            BlockModel.Box(root, "Funkgeraet", new Vector3(0.12f, 1.28f, -0.19f), new Vector3(0.08f, 0.15f, 0.05f), Black, Surface.Plastic);
            BlockModel.Cylinder(root, "Antenne", new Vector3(0.14f, 1.45f, -0.2f), 0.012f, 0.24f, Black, Surface.Rubber, new Vector3(-80f, 0f, 0f));
            BlockModel.Box(root, "Trinkblase", new Vector3(-0.07f, 1.25f, -0.19f), new Vector3(0.15f, 0.26f, 0.04f), Gear, Surface.Cloth);
        }

        private static void BuildArm(Transform root, string side, Vector3 shoulder, Vector3 elbow, Vector3 hand)
        {
            BlockModel.RoundLimb(root, "Oberarm_" + side, shoulder, elbow, 0.12f, Shirt, Surface.Cloth);
            BlockModel.RoundLimb(root, "Unterarm_" + side, elbow, hand, 0.1f, Shirt, Surface.Cloth);
            BlockModel.Sphere(root, "Ellbogenschoner_" + side, elbow, new Vector3(0.115f, 0.115f, 0.115f), Gear, Surface.Plastic);
            Vector3 dir = (hand - elbow).normalized;
            BlockModel.Cylinder(root, "Handgelenk_" + side, hand - dir * 0.05f, 0.1f, 0.03f, Gloves, Surface.Rubber,
                Quaternion.LookRotation(dir).eulerAngles);
            BlockModel.Box(root, "Hand_" + side, hand, Vector3.one * 0.09f, Gloves, Surface.Rubber);
            BlockModel.Box(root, "Knoechel_" + side, hand + new Vector3(0f, 0.035f, 0.01f), new Vector3(0.08f, 0.025f, 0.06f), Gear, Surface.Plastic);
        }

        private static void BuildHead(Transform head)
        {
            // Kopf ca. 0,26 x 0,3 x 0,27; Gesicht zeigt nach +Z (z = 0.135).
            BlockModel.Box(head, "Schaedel", Vector3.zero, new Vector3(0.25f, 0.29f, 0.26f), Skin, Surface.Skin);
            BlockModel.Box(head, "Wange_L", new Vector3(-0.1f, -0.04f, 0.1f), new Vector3(0.06f, 0.08f, 0.06f), Skin, Surface.Skin);
            BlockModel.Box(head, "Wange_R", new Vector3(0.1f, -0.04f, 0.1f), new Vector3(0.06f, 0.08f, 0.06f), Skin, Surface.Skin);
            BlockModel.Box(head, "Haare_Nacken", new Vector3(0f, 0.02f, -0.125f), new Vector3(0.24f, 0.12f, 0.03f), Hair, Surface.Cloth);
            BlockModel.Box(head, "Bart", new Vector3(0f, -0.105f, 0.11f), new Vector3(0.17f, 0.06f, 0.05f), Hair * 1.2f, Surface.Cloth);

            // Gesicht
            const float front = 0.132f;
            for (int s = -1; s <= 1; s += 2)
            {
                string side = s < 0 ? "L" : "R";
                BlockModel.Box(head, "Auge_" + side, new Vector3(0.058f * s, 0.035f, front), new Vector3(0.058f, 0.03f, 0.01f), EyeWhite, Surface.Glass);
                BlockModel.Box(head, "Pupille_" + side, new Vector3(0.054f * s, 0.034f, front + 0.005f), new Vector3(0.024f, 0.026f, 0.01f), Iris, Surface.Glass);
                BlockModel.Box(head, "Augenbraue_" + side, new Vector3(0.06f * s, 0.065f, front + 0.003f), new Vector3(0.07f, 0.016f, 0.012f), Hair, Surface.Cloth, new Vector3(0f, 0f, -6f * s));
            }
            BlockModel.Box(head, "Nase", new Vector3(0f, -0.005f, front + 0.015f), new Vector3(0.036f, 0.065f, 0.035f), SkinDark, Surface.Skin);
            BlockModel.Box(head, "Nasenspitze", new Vector3(0f, -0.03f, front + 0.03f), new Vector3(0.04f, 0.025f, 0.02f), SkinDark, Surface.Skin);
            BlockModel.Box(head, "Mund", new Vector3(0f, -0.07f, front + 0.002f), new Vector3(0.08f, 0.016f, 0.012f), Mouth, Surface.Skin);
            BlockModel.Box(head, "Kinn", new Vector3(0f, -0.135f, 0.02f), new Vector3(0.19f, 0.04f, 0.22f), SkinDark, Surface.Skin);

            // Helm: runde Schale, Rand, Halterung vorne, Schienen an den Seiten
            BlockModel.Sphere(head, "Helm", new Vector3(0f, 0.13f, -0.005f), new Vector3(0.31f, 0.23f, 0.32f), Helmet, Surface.Plastic);
            BlockModel.Box(head, "Helm_Rand", new Vector3(0f, 0.1f, -0.01f), new Vector3(0.3f, 0.025f, 0.3f), Helmet * 0.85f, Surface.Plastic);
            BlockModel.Box(head, "Helm_Halterung", new Vector3(0f, 0.17f, 0.15f), new Vector3(0.06f, 0.05f, 0.03f), Black, Surface.Metal, new Vector3(-20f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
            {
                BlockModel.Box(head, "Helm_Schiene", new Vector3(0.155f * s, 0.14f, 0f), new Vector3(0.012f, 0.025f, 0.15f), Black, Surface.Rubber);
                // Headset statt Ohren
                BlockModel.Cylinder(head, "Headset", new Vector3(0.14f * s, 0.0f, -0.005f), 0.1f, 0.05f, Black, Surface.Plastic, new Vector3(0f, 90f, 0f));
                BlockModel.Cylinder(head, "Headset_Polster", new Vector3(0.12f * s, 0.0f, -0.005f), 0.085f, 0.02f, Gear, Surface.Rubber, new Vector3(0f, 90f, 0f));
            }
            BlockModel.Box(head, "Headset_Mikro", new Vector3(0.1f, -0.06f, 0.1f), new Vector3(0.012f, 0.012f, 0.12f), Black, Surface.Rubber, new Vector3(0f, -35f, 0f));

            // Schutzbrille auf dem Helm, mit Band
            BlockModel.Box(head, "Brille", new Vector3(0f, 0.15f, 0.155f), new Vector3(0.2f, 0.055f, 0.03f), Black, Surface.Rubber, new Vector3(-15f, 0f, 0f));
            BlockModel.Box(head, "Brille_Glas", new Vector3(0f, 0.15f, 0.171f), new Vector3(0.17f, 0.035f, 0.008f), Lens, Surface.Glass, new Vector3(-15f, 0f, 0f));
            BlockModel.Box(head, "Brille_Band", new Vector3(0f, 0.14f, -0.005f), new Vector3(0.315f, 0.03f, 0.3f), Gear, Surface.Cloth);
        }
    }
}
