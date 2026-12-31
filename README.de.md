# VanillaPlus

Eine Vanilla+ Mod statt acht einzelner. **Alle Spieler in der Lobby brauchen die Mod.**
Gameplay-Einstellungen kommen automatisch vom Host. Hat der Host die Mod nicht, schalten sich
die Gameplay-Funktionen bei dir ab.

| Funktion | Was sie macht |
|---|---|
| Reservierte Slots | Eigene Plätze für Taschenlampe, Walkie, Spray, Waffe, Munition und Schlüssel |
| Spray Paint | 10x Inhalt, leiseres und selteneres Schütteln, 16 Farben mit Farbrad, ein schwacher Punkt zeigt, wo die Farbe landet, Größe ändern, Farbe entfernen |
| Dropship | Kommt nach 10 s, fliegt 3 s nach dem Öffnen, nimmt späte Bestellungen mit |
| Teleporter | Cooldowns einstellbar, Werkzeug bleibt beim Teleport im Inventar |
| Kits | Mehrere Items auf einmal und günstiger: `kit` zeigt die Liste, `buy kit 2` bestellt zwei, `buy kit all` eins pro Spieler. Inhalt, Name und Rabatt einstellbar (`15. Kits`) |
| Suit-Menü | E an den Suits öffnet ein Menü mit Bild und Vorschau, Tabs nach Mod oder Autor und Favoriten (`16. Suits`) |
| Shotgun | Patronen im Terminal: `buy shells`. Zeigt geladene Patronen `[ O / O ]` und die Sicherung in Farbe. Kaufbar mit `buy shotgun`, ab Werk aus (`9. Shotgun`) |
| ShipLoot | Scan im Schiff zeigt unter der Scan-Summe Loot (Schiff / Mond), Planet, Wetter, Quota, erwarteten Erlös und Frist |
| Spielerliste | `L` zeigt alle in der Lobby. Jeder kann eine von 16 Farben wählen, keine doppelt, oder ohne Farbe bleiben. Sie gilt für den Namen über dem Kopf, den Punkt auf dem Schiffs-Monitor, aufgehobene Spraydosen und farbige Fußspuren außerhalb des Schiffs (`18. Players`) |
| Mehr Spieler | Bis zu 16 Spieler pro Lobby, ab Werk 8. Der Host stellt es vor dem Hosten mit `Max players` ein (`18. Players`) |
| Late Join | Freunde können im Orbit auch nach der ersten Landung noch beitreten. Während der Landung und auf dem Mond ist die Lobby gesperrt |
| Pre Start | Items lassen sich schon vor der ersten Landung aufheben. Pro weiterem Spieler gibt es 60 Startcredits extra, einstellbar (`10. Pre Start`) |
| Self Sorting Storage | Kiste am Schrank: Items hineinlegen, sie sortieren sich selbst ein. E am Schrank öffnet ein Menü zum Herausnehmen (`12. Self Sorting Storage`) |
| Regeneration | Leben kommt nach und nach zurück, im Schiff schneller als unterwegs (`13. Regeneration`) |
| Terminal | `n` = nächster Spieler auf dem Monitor, `tp` = Teleporter, `intp` = Inverse Teleporter. `transmit` ohne Zeichenlimit und mit Sonderzeichen (`14. Terminal`) |
| Fixes | Die Hornissen des Butlers können keine geschlossenen Türen mehr öffnen (`11. Fixes`) |
| Performance Review | In den Notes steht, woran jemand gestorben ist, zum Beispiel "Strangled by Bracken." Die übrigen Notizen beruhen auf echten Werten und zeigen die Zahl |
| Mod config | Einstellungen aller Mods im Hauptmenü ändern (unter "Settings") |
| Health | Leben als Zahl neben dem Körper-Symbol |
| Cruiser | 1,5x Leben, parkt parallel am Magneten, Magnet-Hebel vorne an der Leiter, Tacho, Laderaum-Licht, stumm im Orbit |

## Tasten

| Taste | Aktion |
|---|---|
| Alt links halten | In den Extra-Slots, bis du loslässt. Mausrad wechselt dabei zwischen ihnen |
| Alt Gr | Dauerhaft in die Extra-Slots, Mausrad wechselt dabei zwischen ihnen. Nochmal = zurück |
| Slot-Tasten (nicht belegt) | Antippen = Slot auswählen, nochmal = zurück. Halten = nur bis zum Loslassen |
| Mausrad (nach einer Slot-Taste) | Zurück zur normalen Hotbar |
| F | Taschenlampe an/aus, auch in der Tasche |
| X halten | Walkie sprechen, auch in der Tasche |
| C halten mit Spray | Farbrad: mit der Maus auf eine Farbe zeigen und loslassen. Das Mausrad ändert die Größe |
| Q / E mit Spray | Schütteln / nächste Farbe |
| Pfeil rechts / links mit Spray | Nächste / vorige Farbe |
| Farb-Tasten mit Spray (nicht belegt) | Direkt zu einer der 16 Farben wechseln |
| Bild auf / Bild ab mit Spray | Größe |
| V halten mit Spray | Farbe entfernen |
| L | Spielerliste und eigene Farbe |
| R mit Shotgun | Öffnen und nachsehen, wie viele Patronen drin sind |

Alle Tasten außer Q und E änderst du im Spiel unter Settings > Change keybinds, ganz unten
im Bereich "VANILLA PLUS" (Entf = keine Taste).

Sprühen: `Spray volume` regelt die Lautstärke. Schütteln: In der Config regelt `Shake volume` die Lautstärke (0 = stumm). `Disable shaking`
schaltet das Schütteln für alle ganz ab (Host).

## Debug

Beides ist ab Werk aus und wird unter `17. Debug` eingeschaltet:

- `debug-credits` im Terminal gibt der Crew 10000 Credits. Nur der Host kann das.
- `debug` im Terminal öffnet ein Menü: Items und Gegner spawnen, Spieler verletzen, heilen oder teleportieren,
  Credits, God Mode. Nur für Spieler, die es selbst eingeschaltet haben, und nur wenn es auch beim Host an ist.

## Einstellungen

`BepInEx/config/vanillaplus.suite.cfg`, im Mod Manager unter "Config editor" oder im Spiel über "Mod config"
im Hauptmenü. Dort stehen auch die Einstellungen aller anderen Mods.
`[Host]` gilt für alle, `[Local]` nur für dich.

## Konflikte

Ist eine dieser Mods aktiv, schaltet sich der passende Teil hier ab (steht im Log):
ReservedItemSlotCore, BetterSprayPaint, FasterItemDropship, BetterBetterTeleporter,
BuyableShotgunShells, ShipLootPlus, HealthMetrics, Cruiser_Additions, LateCompany.

## Bauen

`build.ps1` nutzt den C#-Compiler von Windows und die DLLs aus Spiel und BepInEx.
`tools/verify-patches.ps1` prüft nach einem Spiel-Update, ob alle Patches noch passen.

## Cruiser fahren
- **W** fährt vorwärts, **S** bremst und fährt danach rückwärts (bis etwa 40 km/h). Die Gänge schalten von selbst, beim Aussteigen wird geparkt.
- **C** hält das aktuelle Tempo (Tempomat). S oder nochmal C schaltet ihn aus.
- **M** schaltet den Bildschirm im Armaturenbrett ein und aus. Er zeigt den Cruiser von schräg hinten.
- **P** stellt den Cruiser auf Parken.
- Items im Cruiser liegen im Orbit nach etwa 3 Sekunden im selbstsortierenden Schrank, wenn er am Magneten hängt. Was nicht passt, kommt auf den Boden.

## Hinweis zu AI

Diese Mod wurde mit Hilfe von AI generiert: Code, Texte und Icon wurden mit Claude (Claude Code von Anthropic) erstellt.
