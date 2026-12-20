namespace Project1v1.UI
{
    /// <summary>
    /// Kleiner gemeinsamer Zustand, damit Spieler-Skripte wissen, dass das Menü die Maus und ESC steuert.
    /// </summary>
    public static class MenuState
    {
        /// <summary>true, solange ein Hauptmenü (ConnectionMenu) in der Szene läuft. Dann regelt das Menü ESC und Mausfang.</summary>
        public static bool Active;

        /// <summary>true, solange das Menü sichtbar ist (Hauptmenü oder Pause).</summary>
        public static bool IsOpen;
    }
}
