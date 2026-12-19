using Unity.Netcode.Components;
using UnityEngine;

namespace Project1v1.Network
{
    /// <summary>
    /// NetworkTransform, bei dem der Besitzer (der Spieler selbst) seine Position sendet.
    /// So fühlt sich die eigene Bewegung ohne Verzögerung an.
    /// Hinweis für später: Treffer, Schaden und Runden entscheidet trotzdem der Server.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClientNetworkTransform : NetworkTransform
    {
        protected override bool OnIsServerAuthoritative()
        {
            return false;
        }
    }
}
