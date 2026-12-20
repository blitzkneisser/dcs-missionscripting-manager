# MissionScripting Manager

A small Windows tool that adds or removes the persistence blocks of DCS World missions in
`<DCS>\Scripts\MissionScripting.lua` with one switch per mission.

![Screenshot](screenshot.png)

## Usage

1. Start `MissionScriptingManager.exe` (keep the `blocks\` folder next to it).
2. Turn the orange switch of a mission on or off (click the switch, double-click the card or press Space).
   A switch that is on at start means: the block is in the file right now. Clicking a card shows the block on the right.
3. Click **Apply**, then **Exit**.

There is no background process and no update check. After a DCS update or repair (which restores the original
file) just start the tool and click **Apply** again.

## What Apply does

- Refuses while `DCS.exe` or `DCS_server.exe` is running.
- Makes `backup\MissionScripting_<timestamp>.lua` before every write.
- Inserts blocks right before `--Sanitize Mission Scripting environment` (followed by one blank line, like the
  original installers) or removes them completely. An older version of a block is replaced by the current one.
- Keeps line endings (CRLF), BOM and the rest of the file byte for byte.
- `io`, `os`, `lfs` and `require` stay blocked for missions. Only what a block itself offers becomes available.
- Without write access (for example when DCS is installed under "Program Files") it shows a clear message
  ("Run as administrator").

## Configuration (text files, no rebuild needed)

- `blocks\*.lua`: one file per mission. First line = begin marker, last line = end marker, both Lua comments,
  for example `--HawgSave begin (Tankbuster Tuesday campaign save)` ... `--HawgSave end`.
  Every file becomes one card. The text in parentheses is shown as the description.
  - `hawgsave.lua`: campaign save of Tankbuster Tuesday.
  - **New mission** = put a new file into `blocks\` (or import it, see below) and start the tool.
- `settings.ini` (next to the exe): path to MissionScripting.lua, line `MissionScriptingPath=...`.
  Default: `E:\Spiele\DCS World\Scripts\MissionScripting.lua`. Can also be changed with **Browse...**.

## Import blocks from an existing Lua file

**Import blocks...** reads any `.lua` file (the current MissionScripting.lua, a backup, the file of another
DCS installation) and finds all marked blocks: a line `--<Name> begin ...` up to the matching `--<Name> end`
(same name, case is ignored).

- The dialog lists every block found with a preview:
  - **new**: will be saved as `blocks\<name>.lua`, switched on by default.
  - **already present**: the same block is already in `blocks\`, shown dimmed.
  - **differs**: a block with the same markers but other content exists; it is only overwritten after confirmation.
- Imported blocks are written exactly as they are in the source file (same line endings) and appear as cards at once.
- Unfinished, nested or mismatched marker pairs are reported as warnings and not imported.
- If the configured MissionScripting.lua contains marked blocks without a file in `blocks\`, the status line
  says so at start and offers **Import now**.

## Build

Run `build.cmd`. It uses the C# compiler of .NET Framework 4.x that ships with Windows, so nothing has to be
installed. Result: `MissionScriptingManager.exe` with the embedded icon (`app.ico`).
`src\icon\make_icon.cmd` redraws the icon (only needed when it should change).

## Tests

`tests\test.cmd` tests the core logic (`src\Core.cs`) on copies in `tests\work` only, never on the real DCS file:
on/off/on with byte comparison, update of an older block version, LF + BOM file, missing anchor line,
read-only file, and the import (detection, already present, differs, broken marker pairs, round trip of an
imported block). The reference files in `tests\fixtures` are copied from the local DCS installation and the
HawgSave backups on the first run and are not part of the repository.
