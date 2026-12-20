using System;
using System.Collections.Generic;
using UnityEngine;

namespace Project1v1.Weapons
{
    /// <summary>
    /// Werte einer Waffe. Alle Waffen stehen in <see cref="WeaponCatalog"/> (Code), damit beide PCs
    /// garantiert dieselbe Liste in derselben Reihenfolge haben. Werte ändern: einfach unten im Katalog.
    /// </summary>
    [Serializable]
    public class WeaponDefinition
    {
        public string displayName = "Waffe";
        public WeaponKind kind = WeaponKind.Pistol;

        // Schaden
        public int damage = 50;
        /// <summary>Faktor bei Kopftreffern.</summary>
        public float headshotMultiplier = 2f;
        public float range = 300f;

        // Feuern
        /// <summary>Mindestzeit zwischen zwei Schüssen (Sekunden).</summary>
        public float fireInterval = 0.3f;
        /// <summary>Dauerfeuer, solange die Maustaste gehalten wird.</summary>
        public bool automatic;
        /// <summary>Kugeln pro Schuss (Schrotflinte &gt; 1).</summary>
        public int pellets = 1;
        /// <summary>Streuung der einzelnen Schrotkugeln (Grad).</summary>
        public float pelletSpread;
        public int magazineSize = 7;
        public int reserveAmmo = 35;
        public float reloadTime = 2.2f;
        public float drawTime = 0.5f;

        // Genauigkeit (Grad). Absichtlich klein: Schüsse gehen fast immer in die Bildmitte.
        public float baseSpread;
        /// <summary>Zusätzliche Streuung bei vollem Lauftempo (auch beim Sliden).</summary>
        public float movingSpread = 0.3f;
        /// <summary>Zusätzliche Streuung in der Luft: leicht daneben, trifft aber meistens.</summary>
        public float airSpread = 0.7f;
        public float crouchSpreadFactor = 0.8f;
        /// <summary>Zusätzliche Streuung pro Schuss im Dauerfeuer.</summary>
        public float burstSpread;

        // Zielfernrohr
        public bool hasScope;
        public float scopeFov = 25f;
        /// <summary>Streuung ohne Zielfernrohr (No-Scope).</summary>
        public float unscopedSpread;

        // Nahkampf (Messer, Katana)
        public bool isMelee;
        /// <summary>Rechtsklick: starker Schlag.</summary>
        public int altDamage = 65;
        public float altFireInterval = 1f;
        /// <summary>Faktor, wenn man von hinten trifft.</summary>
        public float backstabMultiplier = 3f;

        // Gefühl
        /// <summary>Rückstoß: Kamera springt so viele Grad nach oben.</summary>
        public float recoilKick = 2f;
        /// <summary>Lauftempo mit dieser Waffe (1 = normal).</summary>
        public float moveSpeedMultiplier = 1f;
        public float scopedMoveSpeedMultiplier = 0.6f;
        /// <summary>Position der Waffe in der Ego-Sicht (relativ zur Kamera).</summary>
        public Vector3 viewOffset = new Vector3(0.16f, -0.15f, 0.3f);

        public bool UsesAmmo => !isMelee && magazineSize > 0;
    }

    public enum WeaponKind
    {
        Sniper,
        Pistol,
        Knife,
        Scout,
        Rifle,
        Katana,
        Shotgun,
        Smg,
        Railgun,
    }

    /// <summary>
    /// Alle Waffen des Spiels. Die Reihenfolge ist wichtig (wird übers Netz als Nummer geschickt).
    /// Neue Waffen nur hinten anhängen.
    /// </summary>
    public static class WeaponCatalog
    {
        public const int KnifeIndex = 2;

        public static List<WeaponDefinition> Create() => new List<WeaponDefinition>
        {
            // 0: Schweres Repetier-Scharfschützengewehr (Zielfernrohr). Körper = tot.
            new WeaponDefinition
            {
                displayName = "Sniper", kind = WeaponKind.Sniper,
                damage = 115, headshotMultiplier = 1.5f, range = 400f,
                fireInterval = 1.45f, magazineSize = 5, reserveAmmo = 30, reloadTime = 3.2f, drawTime = 1f,
                baseSpread = 0f, unscopedSpread = 0.35f, movingSpread = 0.35f, airSpread = 0.8f,
                hasScope = true, scopeFov = 25f,
                recoilKick = 4f, moveSpeedMultiplier = 0.85f, scopedMoveSpeedMultiplier = 0.55f,
                viewOffset = new Vector3(0.19f, -0.2f, 0.3f),
            },
            // 1: Schwere Halbautomatik-Pistole. Kopf = tot.
            new WeaponDefinition
            {
                displayName = "Pistole", kind = WeaponKind.Pistol,
                damage = 54, headshotMultiplier = 2.3f, range = 250f,
                fireInterval = 0.28f, magazineSize = 7, reserveAmmo = 35, reloadTime = 2.2f, drawTime = 0.45f,
                baseSpread = 0.1f, movingSpread = 0.3f, airSpread = 0.7f,
                recoilKick = 2.4f, moveSpeedMultiplier = 1f, scopedMoveSpeedMultiplier = 1f,
                viewOffset = new Vector3(0.16f, -0.15f, 0.3f),
            },
            // 2: Messer (immer dabei, Taste 3). Von hinten x3.
            new WeaponDefinition
            {
                displayName = "Messer", kind = WeaponKind.Knife, isMelee = true,
                damage = 40, headshotMultiplier = 1f, range = 2.2f,
                fireInterval = 0.45f, magazineSize = 0, reserveAmmo = 0, reloadTime = 0f, drawTime = 0.35f,
                movingSpread = 0f, airSpread = 0f,
                altDamage = 65, altFireInterval = 1f, backstabMultiplier = 3f,
                recoilKick = 0f, moveSpeedMultiplier = 1.1f, scopedMoveSpeedMultiplier = 1.1f,
                viewOffset = new Vector3(0.17f, -0.16f, 0.3f),
            },
            // 3: Leichtes Repetiergewehr mit kleinem Zielfernrohr. Körper 80, Kopf = tot. Sehr genau im Sprung.
            new WeaponDefinition
            {
                displayName = "Scout", kind = WeaponKind.Scout,
                damage = 80, headshotMultiplier = 1.6f, range = 400f,
                fireInterval = 1.1f, magazineSize = 10, reserveAmmo = 40, reloadTime = 2.6f, drawTime = 0.8f,
                baseSpread = 0f, unscopedSpread = 0.25f, movingSpread = 0.25f, airSpread = 0.4f,
                hasScope = true, scopeFov = 40f,
                recoilKick = 2.5f, moveSpeedMultiplier = 1f, scopedMoveSpeedMultiplier = 0.75f,
                viewOffset = new Vector3(0.18f, -0.19f, 0.3f),
            },
            // 4: Sturmgewehr, Dauerfeuer. Kopf = tot.
            new WeaponDefinition
            {
                displayName = "Sturmgewehr", kind = WeaponKind.Rifle, automatic = true,
                damage = 34, headshotMultiplier = 3.5f, range = 300f,
                fireInterval = 0.1f, magazineSize = 30, reserveAmmo = 90, reloadTime = 2.5f, drawTime = 0.7f,
                baseSpread = 0.15f, movingSpread = 0.5f, airSpread = 0.8f, burstSpread = 0.12f,
                recoilKick = 0.6f, moveSpeedMultiplier = 0.95f, scopedMoveSpeedMultiplier = 0.95f,
                viewOffset = new Vector3(0.17f, -0.18f, 0.3f),
            },
            // 5: Katana: große Reichweite für eine Klinge, starker Schlag (Rechtsklick) = tot. Schneller laufen.
            new WeaponDefinition
            {
                displayName = "Katana", kind = WeaponKind.Katana, isMelee = true,
                damage = 60, headshotMultiplier = 1f, range = 3.2f,
                fireInterval = 0.6f, magazineSize = 0, reserveAmmo = 0, reloadTime = 0f, drawTime = 0.5f,
                movingSpread = 0f, airSpread = 0f,
                altDamage = 100, altFireInterval = 1.2f, backstabMultiplier = 2f,
                recoilKick = 0f, moveSpeedMultiplier = 1.15f, scopedMoveSpeedMultiplier = 1.15f,
                viewOffset = new Vector3(0.2f, -0.2f, 0.25f),
            },
            // 6: Pump-Schrotflinte: 9 Kugeln, nah tödlich, weit schwach.
            new WeaponDefinition
            {
                displayName = "Schrotflinte", kind = WeaponKind.Shotgun,
                damage = 14, headshotMultiplier = 1.5f, range = 60f, pellets = 9, pelletSpread = 3.5f,
                fireInterval = 0.85f, magazineSize = 6, reserveAmmo = 30, reloadTime = 2.8f, drawTime = 0.6f,
                baseSpread = 0f, movingSpread = 0.3f, airSpread = 0.6f,
                recoilKick = 3.5f, moveSpeedMultiplier = 0.95f, scopedMoveSpeedMultiplier = 0.95f,
                viewOffset = new Vector3(0.17f, -0.19f, 0.3f),
            },
            // 7: Maschinenpistole: sehr schnell, wenig Schaden, gut aus der Bewegung.
            new WeaponDefinition
            {
                displayName = "MP", kind = WeaponKind.Smg, automatic = true,
                damage = 22, headshotMultiplier = 2.5f, range = 200f,
                fireInterval = 0.07f, magazineSize = 32, reserveAmmo = 128, reloadTime = 2.1f, drawTime = 0.5f,
                baseSpread = 0.2f, movingSpread = 0.3f, airSpread = 0.6f, burstSpread = 0.06f,
                recoilKick = 0.35f, moveSpeedMultiplier = 1.05f, scopedMoveSpeedMultiplier = 1.05f,
                viewOffset = new Vector3(0.16f, -0.16f, 0.3f),
            },
            // 8: Railgun: blauer Strahl, 95 Schaden, Kopf = tot, langsam, kein Zielfernrohr.
            new WeaponDefinition
            {
                displayName = "Railgun", kind = WeaponKind.Railgun,
                damage = 95, headshotMultiplier = 1.5f, range = 500f,
                fireInterval = 1.6f, magazineSize = 4, reserveAmmo = 16, reloadTime = 3f, drawTime = 0.8f,
                baseSpread = 0f, movingSpread = 0.2f, airSpread = 0.5f,
                recoilKick = 3f, moveSpeedMultiplier = 0.9f, scopedMoveSpeedMultiplier = 0.9f,
                viewOffset = new Vector3(0.18f, -0.19f, 0.3f),
            },
        };
    }
}
