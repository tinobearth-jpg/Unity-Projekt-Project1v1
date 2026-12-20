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

        private static AudioClip s_Scout, s_Rifle, s_Shotgun, s_Smg, s_Rail, s_Slash;
        public static AudioClip Scout => s_Scout != null ? s_Scout : (s_Scout = MakeShot("Scout", 0.5f, 0.45f, 70f, 0.9f));
        public static AudioClip Rifle => s_Rifle != null ? s_Rifle : (s_Rifle = MakeShot("Sturmgewehr", 0.28f, 0.5f, 65f, 0.8f));
        public static AudioClip Shotgun => s_Shotgun != null ? s_Shotgun : (s_Shotgun = MakeShot("Schrot", 0.55f, 0.25f, 45f, 1f));
        public static AudioClip Smg => s_Smg != null ? s_Smg : (s_Smg = MakeShot("MP", 0.16f, 0.65f, 110f, 0.65f));
        public static AudioClip Rail => s_Rail != null ? s_Rail : (s_Rail = MakeZap("Railgun", 0.6f));
        public static AudioClip Slash => s_Slash != null ? s_Slash : (s_Slash = MakeShot("Slash", 0.26f, 0.2f, 0f, 0.6f));

        private static AudioClip s_BoltOpen, s_BoltClose;
        /// <summary>Kammerstängel hoch und zurück (Repetieren).</summary>
        public static AudioClip BoltOpen => s_BoltOpen != null ? s_BoltOpen : (s_BoltOpen = MakeShot("Repetieren_Auf", 0.09f, 0.85f, 900f, 0.45f));
        /// <summary>Kammerstängel vor und runter.</summary>
        public static AudioClip BoltClose => s_BoltClose != null ? s_BoltClose : (s_BoltClose = MakeShot("Repetieren_Zu", 0.11f, 0.7f, 600f, 0.55f));

        public static AudioClip ShotFor(WeaponKind kind)
        {
            switch (kind)
            {
                case WeaponKind.Sniper: return Sniper;
                case WeaponKind.Knife: return Swish;
                case WeaponKind.Scout: return Scout;
                case WeaponKind.Rifle: return Rifle;
                case WeaponKind.Katana: return Slash;
                case WeaponKind.Shotgun: return Shotgun;
                case WeaponKind.Smg: return Smg;
                case WeaponKind.Railgun: return Rail;
                default: return Pistol;
            }
        }

        /// <summary>Elektrisches "Pjiuu": fallender Ton plus etwas Knistern.</summary>
        private static AudioClip MakeZap(string name, float duration)
        {
            const int rate = 44100;
            int n = Mathf.Max(1, Mathf.RoundToInt(rate * duration));
            var data = new float[n];
            var rng = new System.Random(name.Length * 104729);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float freq = Mathf.Lerp(1800f, 180f, Mathf.Sqrt(t / duration));
                phase += 2f * Mathf.PI * freq / rate;
                float envelope = Mathf.Exp(-t * 5f / duration);
                float tone = Mathf.Sign(Mathf.Sin(phase)) * 0.35f + Mathf.Sin(phase * 0.5f) * 0.4f;
                float crackle = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.25f;
                data[i] = Mathf.Clamp((tone + crackle) * envelope * 0.7f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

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
