using System;
using UnityEngine;

namespace Project1v1.Weapons
{
    /// <summary>
    /// Werte einer Waffe. Alle Werte lassen sich im Inspector an der Komponente
    /// "Player Combat" ändern (Liste "Weapons").
    /// </summary>
    [Serializable]
    public class WeaponDefinition
    {
        public string displayName = "Waffe";
        public WeaponKind kind = WeaponKind.Pistol;

        [Header("Schaden")]
        public int damage = 50;
        [Tooltip("Faktor bei Kopftreffern.")]
        public float headshotMultiplier = 2f;
        public float range = 300f;

        [Header("Feuern")]
        [Tooltip("Mindestzeit zwischen zwei Schüssen (Sekunden).")]
        public float fireInterval = 0.3f;
        public int magazineSize = 7;
        public int reserveAmmo = 35;
        public float reloadTime = 2.2f;
        [Tooltip("Zeit nach dem Waffenwechsel, bis man schießen kann.")]
        public float drawTime = 0.5f;

        [Header("Genauigkeit (Streuung in Grad)")]
        public float baseSpread = 0.5f;
        [Tooltip("Zusätzliche Streuung bei vollem Lauftempo.")]
        public float movingSpread = 2.5f;
        [Tooltip("Zusätzliche Streuung in der Luft.")]
        public float airSpread = 5f;
        [Tooltip("Faktor beim Ducken (kleiner = genauer).")]
        public float crouchSpreadFactor = 0.7f;

        [Header("Zielfernrohr (nur Sniper)")]
        public bool hasScope;
        public float scopeFov = 25f;
        [Tooltip("Streuung ohne Zielfernrohr (Sniper aus der Hüfte ist ungenau).")]
        public float unscopedSpread = 0f;

        [Header("Nahkampf (nur Messer)")]
        [Tooltip("Rechtsklick: starker Stich.")]
        public int altDamage = 65;
        public float altFireInterval = 1f;
        [Tooltip("Faktor, wenn man von hinten trifft.")]
        public float backstabMultiplier = 3f;

        [Header("Gefühl")]
        [Tooltip("Rückstoß: Kamera springt so viele Grad nach oben.")]
        public float recoilKick = 2f;
        [Tooltip("Lauftempo mit dieser Waffe (1 = normal).")]
        public float moveSpeedMultiplier = 1f;
        [Tooltip("Lauftempo mit Zielfernrohr.")]
        public float scopedMoveSpeedMultiplier = 0.6f;

        public static WeaponDefinition DefaultSniper() => new WeaponDefinition
        {
            displayName = "Sniper",
            kind = WeaponKind.Sniper,
            damage = 115,
            headshotMultiplier = 1.5f,
            range = 400f,
            fireInterval = 1.45f,
            magazineSize = 5,
            reserveAmmo = 30,
            reloadTime = 3.2f,
            drawTime = 1f,
            baseSpread = 0.05f,
            movingSpread = 4f,
            airSpread = 10f,
            crouchSpreadFactor = 0.6f,
            hasScope = true,
            scopeFov = 25f,
            unscopedSpread = 6f,
            recoilKick = 4f,
            moveSpeedMultiplier = 0.85f,
            scopedMoveSpeedMultiplier = 0.55f,
        };

        public static WeaponDefinition DefaultKnife() => new WeaponDefinition
        {
            displayName = "Messer",
            kind = WeaponKind.Knife,
            damage = 40,
            headshotMultiplier = 1f,
            range = 2.2f,
            fireInterval = 0.45f,
            magazineSize = 0,
            reserveAmmo = 0,
            reloadTime = 0f,
            drawTime = 0.35f,
            baseSpread = 0f,
            movingSpread = 0f,
            airSpread = 0f,
            crouchSpreadFactor = 1f,
            hasScope = false,
            altDamage = 65,
            altFireInterval = 1f,
            backstabMultiplier = 3f,
            recoilKick = 0f,
            moveSpeedMultiplier = 1.1f,
            scopedMoveSpeedMultiplier = 1.1f,
        };

        public static WeaponDefinition DefaultPistol() => new WeaponDefinition
        {
            displayName = "Pistole",
            kind = WeaponKind.Pistol,
            damage = 54,
            headshotMultiplier = 2.3f,
            range = 250f,
            fireInterval = 0.28f,
            magazineSize = 7,
            reserveAmmo = 35,
            reloadTime = 2.2f,
            drawTime = 0.45f,
            baseSpread = 0.4f,
            movingSpread = 2.5f,
            airSpread = 5f,
            crouchSpreadFactor = 0.7f,
            hasScope = false,
            recoilKick = 2.4f,
            moveSpeedMultiplier = 1f,
            scopedMoveSpeedMultiplier = 1f,
        };
    }

    public enum WeaponKind
    {
        Sniper,
        Pistol,
        Knife,
    }
}
