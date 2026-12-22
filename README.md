# MissionScripting Manager

A small Windows tool that adds or removes the persistence blocks of DCS World missions in
`<DCS>\Scripts\MissionScripting.lua` with one switch per mission.

![Screenshot](screenshot.png)

## Install

Download from the [latest release](https://github.com/blitzkneisser/dcs-missionscripting-manager/releases/latest):

- **`MissionScriptingManager-Setup-<version>.exe`** (recommended): installs for the current user only, no admin
  rights needed, into `%LOCALAPPDATA%\Programs\MissionScriptingManager`, with a Start menu entry and an optional
  desktop icon. Uninstall via Windows Settings > Apps. Uninstalling or upgrading never deletes `settings.ini`,
  `backup\` or any block file (your own, imported or edited blocks stay).
- **`MissionScriptingManager-<version>-portable.zip`**: unzip anywhere and start `MissionScriptingManager.exe`.
- `MissionScriptingManager.exe`: the program alone (it downloads the blocks on first start).

Requires Windows 10/11 (.NET Framework 4.x is part of Windows).

**SmartScreen:** releases up to now are not code-signed (signing via SignPath is being set up, see
[Code signing policy](#code-signing-policy)), so Windows may show "Windows protected your PC" on the first start.
Click **More info** > **Run anyway**. Every download is listed with its SHA256 in the release's `manifest.json`
if you want to check it (`Get-FileHash <file>` in PowerShell).

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by
[SignPath Foundation](https://signpath.org).

- Only release files built by the GitHub Actions workflow (`.github/workflows/release.yml`) from the public
  source code of this repository are signed: `MissionScriptingManager.exe` and
  `MissionScriptingManager-Setup-<version>.exe`. Local builds are never signed.
- Every signing request is approved by hand.
- Team roles:
  - Committers (may change the source without further review): [blitzkneisser](https://github.com/blitzkneisser)
  - Reviewers (review contributions from others, e.g. pull requests): [blitzkneisser](https://github.com/blitzkneisser)
  - Approvers (approve each signing request): [blitzkneisser](https://github.com/blitzkneisser)

### Privacy

This program collects no personal data and sends no user data anywhere. The only network access is the update
check: when **Check for updates on start** is on (default; it can be switched off in the title bar) or when you
click **Get latest blocks** or **Update**, it downloads the release information (`manifest.json`), the list of
block files and the files themselves from GitHub (github.com, api.github.com, raw.githubusercontent.com). These
are plain downloads; like any web request they reveal your IP address and the app version (user agent) to
GitHub, see the [GitHub Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
Everything else (settings, backups, logs) stays on your computer.

## Usage

1. Start MissionScripting Manager. The path to `MissionScripting.lua` is detected automatically (registry,
   Steam libraries, common install folders); if not, pick it with **Browse...**.
2. Turn the orange switch of a mission on or off (click the switch, double-click the card or press Space).
   A switch that is on at start means: the block is in the file right now. Clicking a card shows the block on the right.
3. Click **Apply**, then **Exit**.

After a DCS update or repair (which restores the original file) just start the tool and click **Apply** again.

## What Apply does

- Refuses while `DCS.exe` or `DCS_server.exe` is running.
- Makes `backup\MissionScripting_<timestamp>.lua` before every write.
- Inserts blocks right before `--Sanitize Mission Scripting environment` (followed by one blank line, like the
  original installers) or removes them completely. An older version of a block is replaced by the current one.
- Keeps line endings (CRLF), BOM and the rest of the file byte for byte.
- `io`, `os`, `lfs` and `require` stay blocked for missions. Only what a block itself offers becomes available.
- Without write access (for example when DCS is installed under "Program Files") it shows a clear message
  ("Run as administrator").

`MissionScripting.lua` is only ever written when you click **Apply** or confirm deleting a block that is still in it
(see below), never by an update.

## Local files and deleting blocks

- A card with the label **LOCAL FILE** is a block file that this repository does not have: it was removed or renamed
  here, or it is your own or an imported block. The line above the preview says which ("no longer on GitHub" or
  "not on GitHub"). The label needs at least one successful check (at start or with **Get latest blocks**); after
  that the last known list is used, also offline.
- **Delete file** (above the preview) deletes the selected local file after a confirmation. If its block is still in
  `MissionScripting.lua`, it is removed there too (with a backup, and only while DCS is closed). Other switch changes
  are not applied by this.
- The deleted file is moved to `backup\blocks\`; **Import blocks...** brings it back.
- Blocks that are still on GitHub cannot be deleted, because the next check would download them again. Turn their
  switch off instead.

## Updates

- **Check for updates on start** (switch in the title bar, on by default) checks in the background, without
  delaying the window:
  - **App:** if a newer release exists, an orange **Update to v...** button appears in the title bar. It downloads
    the new exe, checks its SHA256 against the release's `manifest.json`, replaces the exe and restarts the tool.
    A download with a wrong checksum is rejected and nothing is changed.
  - **Blocks:** new and changed block files from the `blocks\` folder of this repository are downloaded
    (each checked against its git SHA).
- **Get latest blocks** does the block part on demand (also when the automatic check is off) and shows a summary,
  for example "1 updated, 1 new, 1 skipped (local changes)".
- Rules for block files:
  - a block that came from GitHub (or with the installer) and is unchanged here is updated;
  - a block you changed is only replaced after you confirm (with **Get latest blocks**; the automatic check skips
    it and the status line offers **Review**);
  - your own and imported blocks are never touched, even if GitHub has a file with the same name.
- Without internet the check fails silently; details are in `update.log` next to the exe.

## Configuration (text files, no rebuild needed)

- `blocks\*.lua`: one file per mission. First line = begin marker, last line = end marker, both Lua comments,
  for example `--HawgSave begin (Tankbuster Tuesday campaign save)` ... `--HawgSave end`.
  Every file becomes one card. The text in parentheses is shown as the description.
  - `hawgsave.lua`: campaign save of Tankbuster Tuesday.
  - `4s_save.lua`: campaign save of the Small Scale Skirmish Series (4S): Black Sea Shanty and Mind the Gap
    (files `Saved Games\DCS\4S_<mission>_<variant>.txt`; versions before the rename use `black_sea_shanty_<slot>.txt`).
  - **New mission** = put a new file into `blocks\` (or import it, see below) and start the tool.
    Blocks pushed to this repository reach all users with the next update check.
- `settings.ini` (next to the exe), all keys optional:
  - `MissionScriptingPath=...` path to MissionScripting.lua (empty = detect automatically; also set by **Browse...**)
  - `CheckForUpdates=true|false` the switch in the title bar
  - `UpdateManifestUrl=...`, `BlocksApiUrl=...` other update sources (for testing or a fork)
- `blocks.state` (written by the tool): which block files came from GitHub and in which version.
  `remote.state` (written by the tool): the block files on GitHub at the last check.
  `shipped.state` (comes with the installer and the ZIP): the block versions shipped with a release.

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

How the code is organised and how to change it: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

- `build.cmd` builds `MissionScriptingManager.exe` with the C# compiler of .NET Framework 4.x that ships with
  Windows, so nothing has to be installed.
- `build.cmd setup` also packages a release into `dist\` with `tools\package.ps1`: standalone exe, portable ZIP,
  installer (needs [Inno Setup 6](https://jrsoftware.org/isinfo.php), `winget install JRSoftware.InnoSetup`;
  script in `installer\`) and `manifest.json`.
- Releases: bump `AppInfo.Version` in `src\Version.cs`, commit, push a tag `v<version>`. The GitHub Actions
  workflow `.github\workflows\release.yml` builds, tests, packages and publishes the release with the same scripts.
  Optional release notes: `release-notes\v<version>.md`.
- Code signing: when the SignPath secret and variables are set, the workflow has the exe and the setup signed by
  SignPath before it computes `manifest.json`; without them it publishes unsigned files. Setup steps:
  `.signpath/README.md`.
- `src\icon\make_icon.cmd` redraws the icon (only needed when it should change).

## Tests

`tests\ui.cmd` checks the main window (labels, deleting) on a synthetic installation in `tests\work_ui`.
`tests\test.cmd` works on copies in `tests\work` only, never on the real DCS file:

- Core: on/off/on with byte comparison, update of an older block version, LF + BOM file, missing anchor line,
  read-only file, import (detection, already present, differs, broken marker pairs, round trip),
  deleting a block file.
  It uses a synthetic MissionScripting.lua, so it runs anywhere (also in GitHub Actions). If `tests\fixtures`
  holds local copies of real files (`with_block.lua`, `original.lua`, `older_block.lua`, not in the repository),
  the same checks run on them too.
- Updates: version compare, manifest parsing, SHA256 / git blob SHA, self-update rejects a wrong SHA and swaps the
  exe on a correct one, block update rules (new, update, unchanged, own block, locally changed, shipped blocks),
  local file detection, block download checks, settings and state files.

## License

[MIT](LICENSE), Copyright (c) 2026 blitzkneisser.
