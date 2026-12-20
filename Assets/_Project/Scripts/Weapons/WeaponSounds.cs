using UnityEngine;

namespace Project1v1.Weapons
{
    /// <summary>
    /// Schuss-Sounds, die im Code erzeugt werden (Rauschen + Bass-Knall), damit wir keine Audiodateien brauchen.
    /// Später einfach durch echte Sounds ersetzen.
    /// </summary>
    public static class WeaponSounds
    {
        private static AudioClip s_Sniper, s_Pistol, s_Click, s_Swish;

        public static AudioClip Sniper => s_Sniper != null ? s_Sniper : (s_Sniper = MakeShot("Sniper", 0.7f, 0.3f, 50f, 1f));
        public static AudioClip Pistol => s_Pistol != null ? s_Pistol : (s_Pistol = MakeShot("Pistole", 0.35f, 0.55f, 85f, 0.85f));
        public static AudioClip Click => s_Click != null ? s_Click : (s_Click = MakeShot("Klick", 0.04f, 1f, 0f, 0.4f));

        public static AudioClip Swish => s_Swish != null ? s_Swish : (s_Swish = MakeShot("Swish", 0.18f, 0.12f, 0f, 0.5f));

        public static AudioClip ShotFor(WeaponKind kind) =>
            kind == WeaponKind.Sniper ? Sniper : (kind == WeaponKind.Knife ? Swish : Pistol);

        private static AudioClip MakeShot(string name, float duration, float brightness, float boomHz, float volume)
        {
            const int rate = 44100;
            int n = Mathf.Max(1, Mathf.RoundToInt(rate * duration));
            var data = new float[n];
            var rng = new System.Random(name.Length * 7919);
            float lowPassed = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float envelope = Mathf.Exp(-t * 7f / duration);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lowPassed += (noise - lowPassed) * brightness;
                float boom = boomHz > 0f ? Mathf.Sin(2f * Mathf.PI * boomHz * t) * Mathf.Exp(-t * 18f) : 0f;
                data[i] = Mathf.Clamp((lowPassed * 0.85f + boom * 0.7f) * envelope * volume, -1f, 1f);
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
