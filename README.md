# Project1v1 – Multiplayer-Testszene

Ein kleiner 1v1-First-Person-Test mit **Unity 6 (URP)**, **Netcode for GameObjects** und **Unity Transport**.
Ziel: zwei Spieler verbinden sich (Host + Client) und sehen sich gegenseitig herumlaufen.
Online spielen wir über **Hamachi** (die Hamachi-IP wird einfach als IP-Adresse eingegeben).

## Was ist schon da?

Dieses Repository enthält noch **kein komplettes Unity-Projekt**, nur unsere eigenen Dateien:

| Datei | Wofür |
|---|---|
| `.gitignore` | Unity-Standard: `Library`, `Temp`, `Builds` usw. kommen nicht ins Git |
| `Assets/_Project/Scripts/Network/ConnectionMenu.cs` | Hauptmenü (Name, Hosten, Beitreten per IP, Einstellungen, Beenden) und Pausemenü (ESC), max. 2 Spieler, Spawnpunkte |
| `Assets/_Project/Scripts/UI/` | Einstellungen (`GameSettings`, gespeichert mit PlayerPrefs), Einstellungsmenü und Menü-Design |
| `Assets/_Project/Scripts/Player/PlayerIdentity.cs` | Spielername übers Netz, Name über dem Gegner |
| `Assets/_Project/Scripts/Network/ClientNetworkTransform.cs` | Synchronisiert die Position; jeder Spieler sendet seine eigene Bewegung |
| `Assets/_Project/Scripts/Player/NetworkPlayer.cs` | Ego-Steuerung: schnelles Movement mit Ducken, Air-Strafe und Bunnyhop |
| `Assets/_Project/Editor/MultiplayerTestSceneBuilder.cs` | Baut die Testszene und den Spieler per Menüklick automatisch |

Das eigentliche Unity-Projekt (Ordner `ProjectSettings`, `Packages`, URP-Einstellungen) erstellt **einer von euch einmal** in Unity und lädt es hoch. Das geht so:

---

## Schritt 1: Unity-Projekt erstellen (nur Tino **oder** David, einmal)

1. **Beide** installieren im Unity Hub **dieselbe** Version: **Unity 6.7 LTS** (Versionsnummer beginnt mit `6000.7`). Exakt gleiche Nummer auf beiden PCs, sonst gibt es Ärger beim Öffnen.
2. Unity Hub → **New project** → Vorlage **Universal 3D (URP)** → Name `Project1v1` → irgendein Ordner, z. B. `C:\Temp\` → **Create**.
3. Im Editor: **Window → Package Manager → Unity Registry** und installieren:
   - **Netcode for GameObjects** (bringt *Unity Transport* automatisch mit)
   - **Input System** (meist schon drin)
   - **Multiplayer Play Mode** (optional, aber super zum Testen allein)
   - Wenn Unity fragt, ob das neue Input System aktiviert und neu gestartet werden soll: **Yes**.
4. Unity **schließen**.
5. In **GitHub Desktop** dieses Repository klonen (File → Clone repository).
6. Aus dem neuen Projektordner `C:\Temp\Project1v1\` die Ordner **`Assets`**, **`Packages`** und **`ProjectSettings`** in den geklonten Repository-Ordner **kopieren**. Wenn Windows fragt: zusammenführen, nichts überschreiben (unser Ordner `Assets/_Project` bleibt erhalten).
7. Unity Hub → **Add → Add project from disk** → den Repository-Ordner auswählen und öffnen.
8. Oben im Menü erscheint jetzt **Project1v1**. Klick auf **Project1v1 → Multiplayer-Testszene erstellen**.
   Das erstellt `Assets/_Project/Scenes/MultiplayerTest.unity` und den Prefab `NetworkPlayer`.
9. In GitHub Desktop alles **committen und pushen** (die `.meta`-Dateien gehören dazu!).

## Schritt 2: Der andere holt sich das Projekt

1. In GitHub Desktop das Repository klonen (oder **Fetch/Pull**).
2. Unity Hub → **Add → Add project from disk** → Ordner öffnen. Das erste Öffnen dauert ein paar Minuten.
3. Szene `Assets/_Project/Scenes/MultiplayerTest` öffnen (Doppelklick).

> Wichtig: Nicht beide gleichzeitig dieselbe Szene bearbeiten. Vorher immer **Pull**, danach **Commit & Push**.

---

## Schritt 3: Testen allein auf einem PC

**Variante A – Multiplayer Play Mode (am einfachsten):**
1. **Window → Multiplayer → Multiplayer Play Mode**, bei **Player 2** den Haken setzen. Ein zweites Spielfenster startet (dauert beim ersten Mal etwas).
2. **Play** drücken.
3. Im Hauptfenster **Host starten** klicken.
4. Im Fenster von Player 2 die IP `127.0.0.1` lassen und **Beitreten** klicken.
5. Ihr seht jetzt zwei Figuren: **blau = Host**, **rot = Client**. Bewegt euch in einem Fenster und schaut im anderen zu.

**Variante B – Build + Editor:**
1. **File → Build Profiles → Windows → Build** (z. B. in einen Ordner `Builds`).
2. Die gebaute `.exe` starten → **Host starten**.
3. Im Editor **Play** → `127.0.0.1` → **Beitreten**.

## Schritt 4: Testen auf zwei PCs über Hamachi

1. Beide sind im **selben Hamachi-Netzwerk** und Hamachi zeigt den anderen grün an.
2. **Host-PC:** Spiel starten → **Host starten**. Im Menü steht unter „Meine IP-Adressen“ eine Adresse mit `<- Hamachi` (beginnt meist mit `25.`). Diese IP dem Mitspieler schicken.
3. Wenn Windows fragt, ob die App im Netzwerk erlaubt sein soll: **Zulassen** (am besten bei *privat* **und** *öffentlich*, Hamachi zählt oft als öffentlich).
4. **Client-PC:** Spiel starten → die Hamachi-IP des Hosts eintragen → Port `7777` lassen → **Beitreten**.
5. Fertig: Ihr solltet euch gegenseitig sehen.

Tipp: Am einfachsten testet ihr mit einem **Build** (Schritt 3, Variante B): Einer baut die `.exe` und schickt sie dem anderen, oder beide bauen sie aus demselben Git-Stand.

## Steuerung

| Taste | Aktion |
|---|---|
| W A S D | Laufen (relativ zur Blickrichtung) |
| Maus | Umsehen |
| Leertaste | Springen. **W + Leertaste gedrückt halten = Bunnyhop**: springt bei jeder Landung sofort weiter und wird mit jedem Sprung etwas schneller (bis 18 m/s, Höchsttempo insgesamt 21 m/s). Unten steht dann „Bunnyhop x…“ |
| Shift | Sprinten (nur vorwärts) |
| Strg oder C | Ducken (in der Luft: Beine anziehen, so kommt man auf höhere Kisten) |
| Shift + W, dann Strg oder C | **Sliden**: bei vollem Tempo (ab 8 m/s, also beim Sprinten oder Bunnyhoppen) rutscht man ein Stück mit Schub (bis 18 m/s). Auch in der Luft drücken, dann slidet man bei der Landung. Bergab wird man schneller. Aus dem Slide springen behält das Tempo |
| W halten, seitlich an eine Wand springen | **Wallrun**: man läuft bis 1,6 s an der Wand entlang. Leertaste = Absprung von der Wand |
| V | Third Person an/aus (Kamera hinter dem Spieler) |
| B | Test-Bot (gelb) 4 m vor dir hinstellen, nochmal B = versetzen. Steht nur rum und ist nur auf deinem PC zu sehen |
| Linksklick | Schießen (Sturmgewehr und MP: gedrückt halten = Dauerfeuer) |
| Rechtsklick | Zielfernrohr (Sniper, Scout) bzw. starker Schlag (Messer, Katana). Nach jedem Schuss geht es kurz raus und automatisch wieder rein |
| R | Nachladen |
| 1 / 3 / Q / Mausrad | In einer Runde: **1 = Rundenwaffe, 3 = Messer**, Q = letzte Waffe. Beim Aufwärmen (allein): **1–9 = alle Waffen** (Reihenfolge wie in der Tabelle unten) |
| ESC | Pausemenü öffnen / schließen (Weiter, Einstellungen, Trennen, Beenden). In den Einstellungen: ESC = zurück |

**Air-Strafe:** In der Luft **nicht W** drücken, sondern **A oder D** halten und die Maus gleichzeitig **in dieselbe Richtung** drehen. So lenkt man in der Luft und wird mit Bunnyhop sogar schneller. Unten in der Mitte steht das aktuelle Tempo in m/s.

Alle Werte (Tempo, Reibung, Sprunghöhe, Luftsteuerung, Sichtfeld, Mausempfindlichkeit ...) lassen sich am Prefab `Assets/_Project/Prefabs/NetworkPlayer` im Inspector bei der Komponente **Network Player** einstellen, ohne Code. Tipp: Werte im Play-Modus ausprobieren, merken, nach dem Stoppen eintragen (Änderungen im Play-Modus gehen beim Stoppen verloren).

Wer aus der Arena fällt, landet wieder am Spawn.

---

## Hauptmenü und Einstellungen

Beim Start sieht man das **Hauptmenü**, im Hintergrund dreht sich die Kamera langsam um die Map.

| Knopf | Was passiert |
|---|---|
| **Dein Name** | Wird gespeichert und dem Gegner über dem Kopf angezeigt |
| **Spiel hosten** | Zeigt deine IP-Adressen (Hamachi orange, mit „Kopieren“-Knopf), dann **Host starten** |
| **Spiel beitreten** | IP des Hosts eingeben (Hamachi-IP, auf demselben PC `127.0.0.1`) → **Verbinden** |
| **Einstellungen** | siehe unten |
| **Beenden** | Spiel schließen (im Editor: Play-Modus beenden) |

Im Spiel öffnet **ESC** das **Pausemenü**. Das Spiel läuft dabei weiter (es ist online). Solange der Host allein ist, steht oben links seine IP.

**Einstellungen** (gelten sofort und werden automatisch auf dem eigenen PC gespeichert):

| Reiter | Einstellungen |
|---|---|
| Ton | Gesamtlautstärke, Effekte (Schüsse, Treffer, Klicks) |
| Grafik | Grafikqualität (Niedrig / Hoch), Schatten, Kantenglättung, Post-Processing, VSync, FPS-Limit, FPS-Anzeige |
| Anzeige | Auflösung und Vollbild / Fenster, mit **Übernehmen** (wirkt nur im fertigen Build, nicht im Editor) |
| Steuerung | Mausempfindlichkeit, Sichtfeld (FOV) |

Mit **Standard** wird alles zurückgesetzt. Hat eine Szene noch kein Menü: Szene öffnen → **Project1v1 → Hauptmenü in offene Szene einbauen** → speichern.

---

## Waffen und Leben

**3D-Waffenmodelle:** Pistole, Sniper, Scout und Katana sind detaillierte Modelle mit echten Texturen (Farbe, Normal Map, Metall/Rauheit). Quelle ist [Poly Haven](https://polyhaven.com) (CC0, frei nutzbar): „Service Pistol“ und „Bolt Action Rifle 7.62“ von Mateusz Sadek, „Antique Katana 01“ von Tal Swicegood. Sie liegen in `Assets/_Project/Resources/WeaponModels`. Fehlen die Dateien, werden die Blockmodelle benutzt.
Sniper und Scout **repetieren** nach jedem Schuss: Kammerstängel hoch, zurück, vor, runter, mit Klack-Sound. Der Pistolenschlitten springt beim Schuss nach hinten. Das Messer hält man seitlich.

**Grafik der Figuren und Waffen:** Alle Modelle werden im Code aus Grundkörpern gebaut (Würfel, Zylinder, Kugeln, Kapseln), es gibt keine fremden Assets. Jedes Teil hat ein eigenes PBR-Material: Stoff, Gummi, Kunststoff, brüniertes oder poliertes Metall, Holz, Haut, Glas oder Leuchten. Dazu kommt eine feine, im Code erzeugte Struktur. Einstellen lässt sich das in `Scripts/Player/BlockModel.cs` (`Surface`).

| Taste (Aufwärmen) | Waffe | Schaden | Kopf | Magazin | Besonderheit |
|---|---|---|---|---|---|
| 1 | **Sniper** (Repetierer mit Zielfernrohr) | 115 (= tot) | 172 | 5 / 30 | langsamer laufen |
| 2 | **Pistole** (schwere Halbautomatik) | 54 | 124 (= tot) | 7 / 35 | |
| 3 | **Messer** (taktisches Kampfmesser) | Links 40 / Rechts 65 | von hinten x3 | – | Reichweite 2,2 m, **10 % schneller**, immer dabei |
| 4 | **Scout** (leichter Repetierer, kleines Zielfernrohr) | 80 | 128 (= tot) | 10 / 40 | sehr genau im Sprung, normales Tempo |
| 5 | **Sturmgewehr** | 34 | 119 (= tot) | 30 / 90 | Dauerfeuer, lange Salven streuen und ziehen nach oben |
| 6 | **Katana** | Links 60 / Rechts 100 (= tot) | von hinten x2 | – | Reichweite 3,2 m, **15 % schneller** |
| 7 | **Schrotflinte** (Pump) | 9 Kugeln à 14 | x1,5 | 6 / 30 | nah tödlich, weit schwach |
| 8 | **MP** (Maschinenpistole) | 22 | 55 | 32 / 128 | sehr schnell, 5 % schneller laufen |
| 9 | **Railgun** (blauer Strahl) | 95 | 142 (= tot) | 4 / 16 | langsam, kein Zielfernrohr |

**Genauigkeit:** Schüsse gehen immer zur Bildmitte (Fadenkreuz), auch beim Laufen, Sliden und No-Scopen. In der Luft streut es ganz leicht (etwa 0,4–0,8 Grad), auf Distanz geht also ab und zu ein Schuss knapp daneben.

**Zufallswaffe pro Runde:** Jede Runde lost der Host eine Waffe aus, beide Spieler bekommen dieselbe. Es ist komplett zufällig, dieselbe Waffe kann also auch mehrmals hintereinander kommen. Das Messer hat man immer zusätzlich (Taste 3). Die Waffe steht oben in der Leiste und zu Rundenbeginn groß in der Mitte.

- Jeder hat **100 HP**. Den Treffer berechnet der **Server/Host**, damit niemand schummeln kann.
- Bei 0 HP: Kill-Meldung oben rechts, Kills/Tode oben in der Mitte, sofortiger Respawn mit voller Munition.
- Der gelbe **Test-Bot (B)** zeigt Treffer und Schaden an, fällt bei 0 HP um und steht nach 2 s wieder auf. Er ist nur auf deinem PC.
- Alle Waffenwerte stehen im Code in `Assets/_Project/Scripts/Weapons/WeaponDefinition.cs` (ganz unten, `WeaponCatalog`). So haben beide PCs garantiert dieselben Werte.
- Die Komponente wird nach dem Pull automatisch zum Prefab hinzugefügt. Falls nicht: **Project1v1 → Spieler-Prefab aktualisieren**.

## Rundensystem

- Sobald **zwei Spieler** verbunden sind, startet ein Match. Allein ist freies Üben (oben steht „Warte auf 2. Spieler“).
- Wer den anderen tötet, **gewinnt die Runde**. Danach 3 s Pause (kein Schaden), dann spawnen beide neu mit vollem Leben und voller Munition.
- Wer zuerst **11 Runden** gewinnt, gewinnt das Match. Nach 10 s startet automatisch ein neues Match.
- Oben in der Leiste: Rundenstand **Host : Client**, aktuelle Runde. In der Mitte ein Banner, wer die Runde gewonnen hat.
- Alles entscheidet der Server/Host (`RoundSystem.cs`).
- **Gegen den Bot üben:** im Hauptmenü **„Gegen Bot üben“** oder im Spiel mit ESC → **„Bot hinzufügen“** (nur als Host, solange kein Mitspieler da ist). Der gelbe Bot spawnt auf der roten Seite, läuft auf dich zu, weicht aus und schießt mit der Pistole. Die Runden zählen wie im echten Match (Host : Bot). Tritt ein echter Mitspieler bei, verschwindet der Bot.
- **Spawn:** Host = Team blau (Spawn_Host), Client/Bot = Team rot (Spawn_Client). Man wird nach dem Beitreten immer auf den Spawnpunkt seines Teams gesetzt.

## Movement-Testgelände

Menü **Project1v1 → Movement-Testgelände erstellen** baut die Szene `Assets/_Project/Scenes/MovementTest` (140 × 140 m, nur Blöcke, 14 m hohe Außenwände):

| Bereich | Farbe | Zum Testen |
|---|---|---|
| Westen (links vom Spawn) | blau | Wallrun-Korridor (zwei 8 m hohe Wände, 7 m Abstand), Zickzack-Wände, freistehende Wände |
| Mitte (geradeaus) | orange / rot | Hügel: Rampe hoch, oben Plattform, 40 m lange Abfahrt zum Sliden. Dahinter ein roter Tunnel (nur geduckt oder slidend), dann kleine Hubbel |
| Osten (rechts) | grün / blau | Kisten 0,5–3 m (Crouch-Jumps), Treppe auf Plattform mit Rampe runter, Säulen, Steilrampe |

Danach **Play → Host starten**. Die Szene wird automatisch die erste in der Build-Liste. Die alte Szene `MultiplayerTest` bleibt erhalten.

---

## Wenn es nicht klappt

| Problem | Lösung |
|---|---|
| Menü **Project1v1** fehlt | Unten in der **Console** stehen rote Fehler? Dann fehlt meist *Netcode for GameObjects* oder das *Input System* im Package Manager. |
| „Verbindung getrennt oder fehlgeschlagen“ | IP richtig? Gleicher Port? Host zuerst gestartet? Hamachi grün? Windows-Firewall: die App bzw. den Unity Editor erlauben (UDP, Port 7777). |
| Hamachi-Verbindung geht trotzdem nicht | Testweise beim Host die Windows-Firewall kurz für das Hamachi-Netzwerk erlauben. In Hamachi prüfen, ob der Partner „direkt“ verbunden ist. |
| „Das Spiel ist voll (1v1)“ | Es sind schon 2 Spieler drin. Mehr lässt der Test absichtlich nicht zu. |
| Unterschiedliche Fehler auf beiden PCs | Exakt gleiche Unity-Version und gleicher Git-Stand auf beiden PCs? |
| Spieler-Prefab „hash not found“ o. Ä. | Beide auf denselben Git-Stand bringen und neu bauen. Notfalls **Project1v1 → Multiplayer-Testszene erstellen** erneut ausführen, committen, pushen. |

## Wie das technisch funktioniert (kurz)

- **Host** = Server + Spieler in einem. Der **Client** verbindet sich zur IP des Hosts.
- **Unity Transport** schickt die Daten per UDP über Port 7777. Der Host lauscht auf allen Netzwerkkarten (`0.0.0.0`), deshalb funktioniert LAN und Hamachi gleich.
- Jeder Spieler bewegt **seine eigene** Figur sofort (kein Ruckeln) und sendet die Position über `ClientNetworkTransform` an den anderen.
- Später (Waffen, Treffer, HP, Runden) entscheidet der **Server/Host**, damit niemand schummeln kann – so wie im Factsheet geplant.

## Nächste Schritte (Roadmap 03)

Movement mit Ducken, Air-Strafe und Bunnyhop ist drin (`NetworkPlayer.cs`). Jetzt gemeinsam die Werte abstimmen, danach Waffen und Runden (Roadmap 04).
