# MissionScripting Manager

Kleines Windows-Tool, das die Persistenz-Blöcke meiner DCS-Missionen in
`<DCS>\Scripts\MissionScripting.lua` per Häkchen ein- und austrägt.

![Screenshot](screenshot.png)

## Bedienung

1. `MissionScriptingManager.exe` starten.
2. Pro Mission den orangen Schalter ein- oder ausschalten (Klick auf den Schalter, Doppelklick auf die Karte
   oder Leertaste). Ein eingeschalteter Schalter beim Start heißt: Der Block steht gerade in der Datei.
   Ein Klick auf die Karte zeigt rechts den Blockinhalt.
3. **Übernehmen** klicken, dann **Beenden**.

Es gibt keinen Hintergrundprozess und keine Update-Prüfung. Nach einem DCS-Update oder einer Reparatur
(die die Originaldatei zurückschreibt) das Tool einfach starten und erneut auf **Übernehmen** klicken.

## Was beim Übernehmen passiert

- Läuft `DCS.exe` oder `DCS_server.exe`, bricht das Tool mit einer Meldung ab.
- Vor jedem Schreiben wird `backup\MissionScripting_<Zeitstempel>.lua` angelegt.
- Blöcke werden direkt vor `--Sanitize Mission Scripting environment` eingefügt (mit einer Leerzeile danach,
  wie bei den alten Installern) oder vollständig entfernt. Eine ältere Blockversion wird durch die aktuelle ersetzt.
- Zeilenenden (CRLF), BOM und der übrige Inhalt der Datei bleiben byteweise erhalten.
- `io`, `os`, `lfs` und `require` bleiben für Missionen gesperrt. Verfügbar ist nur, was der jeweilige Block selbst anbietet.
- Fehlen Schreibrechte (z. B. weil DCS unter „Programme“ liegt), erscheint eine verständliche Meldung
  („Als Administrator ausführen“).

## Konfiguration (Textdateien, kein Neubau nötig)

- `blocks\*.lua`: eine Datei pro Mission. Erste Zeile = Begin-Marker, letzte Zeile = End-Marker, beide als
  Lua-Kommentar (`--...`). Jede Datei wird eine Zeile mit Häkchen.
  - `hawgsave.lua`: Kampagnen-Speicherstand von Tankbuster Tuesday.
  - **Neue Mission** = neue Datei in `blocks\` ablegen und das Tool starten. Die exe muss dafür nicht neu gebaut werden.
- `settings.ini` (neben der exe): Pfad zur MissionScripting.lua, Zeile `MissionScriptingPath=...`.
  Standard: `E:\Spiele\DCS World\Scripts\MissionScripting.lua`. Lässt sich auch im Tool über „Suchen...“ ändern.

## Bauen

`build.cmd` ausführen. Es verwendet den C#-Compiler von .NET Framework 4.x, der bei Windows dabei ist,
es muss also nichts installiert werden. Ergebnis: `MissionScriptingManager.exe` mit eingebettetem Icon (`app.ico`).
Das Icon selbst wird mit `src\icon\make_icon.cmd` neu gezeichnet (nur nötig, wenn es sich ändern soll).

## Tests

`tests\test.cmd` testet die Kernlogik (`src\Core.cs`) nur an Kopien in `tests\work`, nie an der echten DCS-Datei:
an/aus/an mit Byte-Vergleich, Aktualisieren einer älteren Blockversion, LF+BOM-Datei, fehlende Sanitize-Zeile
und schreibgeschützte Datei. Die Referenzdateien in `tests\fixtures` werden beim ersten Lauf aus der lokalen
DCS-Installation und den HawgSave-Backups kopiert und nicht ins Repository übernommen.
