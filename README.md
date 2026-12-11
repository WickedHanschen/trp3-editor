<p align="center">
  <img src="docs/banner.png" alt="TRP3 Editor: edit your Total RP 3 profiles outside the game, safely" width="100%">
</p>

<h1 align="center">TRP3 Editor</h1>
<h3 align="center">Edit your Total RP 3 profiles outside the game, safely.</h3>

<p align="center">
  <a href="../../releases/latest"><b>Download the latest release</b></a> ·
  <a href="../../issues/new/choose">Report a bug</a>
</p>

<p align="center">
  <img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-gold">
  <img alt="Windows | macOS | Linux" src="https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-blue">
  <img alt=".NET 10 and Avalonia" src="https://img.shields.io/badge/.NET%2010-Avalonia-blueviolet">
  <img alt="Total RP 3" src="https://img.shields.io/badge/Total%20RP%203-profiles-orange">
  <img alt="No installation" src="https://img.shields.io/badge/installation-none-success">
  <img alt="Vibecoded" src="https://img.shields.io/badge/vibecoded-claude-orange?logo=claude&logoColor=orange">
</p>

---

Write your character, not a wall of text in a tiny window.

**TRP3 Editor** is a small, portable app for Windows, macOS and Linux for the roleplay profiles of [Total RP 3](https://www.curseforge.com/wow/addons/total-rp-3). It opens the file where the add-on keeps your profiles and gives you a full-size editor for them, with a live preview of how the text will look in game. When you log back in, your profiles are there, and nothing else in the file has changed.

## Why you'll like it

- **Room to write.** Long descriptions, histories and glances in a real editor, with the in-game look previewed as you type.
- **Every profile in one place.** Character and companion profiles, for every game version and account you have installed.
- **Safe by design.** It won't save while the game is running, makes a backup before every save and checks the result before writing it.
- **Shares like the add-on does.** Import and export use Total RP 3's own format, so a profile can go straight into the game.
- **Portable.** One file, nothing to install (not even .NET): runs from any folder or a USB stick.
- **Private.** Your profiles never leave your computer.
- **Tells you when there's a new version.** The version is shown next to the title, and a notice appears when a newer release is out.

## Features

### Character profiles

| Tab | What's in it |
|---|---|
| **Characteristics** | Name, title, full title, race, class, colours, icon, age, height, residence and more |
| **Traits** | The personality sliders, built-in or your own |
| **Character** | Currently and OOC info, roleplay status |
| **Glances & style** | The *At first glance* slots and the roleplay style (injury, death, romance, …) |
| **About** | All three *About* templates, page background and block icons, with a live preview |
| **Notes** | Private notes, per profile and account-wide |
| **Checks** | Missing icons, invalid colours, unclosed tags, before you see them in game |

You can also create, duplicate and delete profiles.

### Companion profiles

Profiles for pets, battle pets and mounts: name, title, colour, icon, description and glances. The **Links** tab links a companion profile to a mount (by spell ID, with a Wowhead button to check which mount it is), a battle pet or a hunter/warlock pet.

### Characters and profiles

Choose which profile each of your characters uses, as if you picked it in game. The change applies at the character's next login.

### Import and export

| Button | What it does |
|---|---|
| **Export this profile** | Gives the text Total RP 3 itself uses: paste it in game under *Character profiles → Create profile → Import profile* |
| **Export all profiles** | Puts every character and companion profile in one text or file |
| **Import profiles** | Reads exports from the game or from the editor and adds them as new profiles |

Private notes and companion links are never exported.

### Themes

Parchment, Leather and gold, Arcane, and one theme for each World of Warcraft class in the class colour. Every theme comes in a light and a dark version: the sun and moon button in the top bar switches between them.

## Screenshots

| The About tab |
|---|
| ![The About tab, with the text on the left and a live preview on the right](docs/screenshot.png) |

## Installation

Download the file for your system from [GitHub Releases](../../releases/latest).

### Windows

1. Download **`TRP3-Editor-<version>-windows-x64.zip`** and unzip it anywhere: your desktop, a games folder, a USB stick.
2. Run **`TRP3 Editor.exe`**.

> The exe is not signed, so on first start Windows may show *"Windows protected your PC"*. Click **More info**, then **Run anyway**.

### macOS

1. Download **`TRP3-Editor-<version>-macos-apple-silicon.zip`** (M1 and later) or **`…-macos-intel.zip`**, and unzip it.
2. Move **TRP3 Editor** to your Applications folder.
3. The app is not notarized by Apple, so the first time **right-click it → Open**, then **Open** again. If macOS only offers *Move to Bin*, open **System Settings → Privacy & Security** and click **Open Anyway**, or run once in Terminal:

   ```sh
   xattr -dr com.apple.quarantine "/Applications/TRP3 Editor.app"
   ```

### Linux

1. Download **`TRP3-Editor-<version>-linux-x64.tar.gz`** and extract it: `tar -xzf TRP3-Editor-*-linux-x64.tar.gz`
2. Run **`TRP3 Editor/trp3-editor`**.

WoW on Linux runs through Wine, Lutris, Bottles or Steam. The editor looks for the game in the usual places (`~/Games/battlenet`, `~/.wine`, Bottles, Steam's `compatdata`); if it doesn't find it, choose the **World of Warcraft** folder inside the Wine prefix in **Settings** (for example `~/Games/battlenet/drive_c/Program Files (x86)/World of Warcraft`).

### Updating

The version you have is shown next to the title. At start the editor asks GitHub whether there is a newer release (nothing else is sent); if there is, a notice offers the download. Download it, close the editor and replace the old file or app: your settings stay. You can turn the check off, or check by hand, in **Settings**.

## Quick start

1. Open the app. It finds your World of Warcraft folder by itself; if it doesn't, pick it in **Settings**.
2. At the top, choose the game version, the account and a profile.
3. Edit away. The top bar counts your unsaved changes, and **Discard changes** undoes them all.
4. **Close the game**, then click **Save**. You'll see a summary of every change before anything is written.

## Keeping your profiles safe

| Protection | What it means |
|---|---|
| **Game must be closed** | Saving is blocked while that game version is running, because WoW rewrites the file when it closes |
| **Backup before every save** | `totalRP3.lua.editor-YYYY-MM-DD_HHMMSS.bak`, next to the file |
| **Minimal changes** | Only what you changed is rewritten; the rest of the file stays identical, byte for byte |
| **Checked before writing** | If the result doesn't look right, nothing is written |
| **Changed on disk?** | If the file changed after you opened it, the app tells you, and saves only if the parts you edited are still the same on disk |
| **Other players' data is read-only** | `totalRP3_Data.lua` (profiles of players you've met) is never written |

To undo a save, close WoW and rename the backup copy to `totalRP3.lua`.

## Compatibility

| Game | Folder | Status |
|---|---|---|
| Retail | `_retail_` | Tested |
| Forever | `_forever_` | Tested |
| Classic Era / Hardcore / Seasonal | `_classic_era_` | Should work: same file format |
| TBC Classic Anniversary | `_anniversary_` | Should work: same file format |
| Mists of Pandaria Classic | `_classic_` | Should work: same file format |

Runs on Windows 10 and 11 (x64), macOS 12 or later (Apple Silicon and Intel) and 64-bit Linux with X11 or XWayland. Nothing else to install: .NET is included in the download.

Settings and the icon cache are kept in a `TRP3 Editor data` folder next to the program when that folder is writable; otherwise in `%APPDATA%\TRP3 Editor` (Windows), `~/Library/Application Support/TRP3 Editor` (macOS) or `~/.config/trp3-editor` (Linux). **Settings → Open the app data folder** shows where.

## FAQ

**Can I use it while WoW is open?**
You can open the app and edit, but saving is blocked until that game version is closed. Other versions aren't affected: you can save your Forever profiles while Retail is running.

**Does it send my profiles anywhere?**
No. Everything stays on your computer. The editor only downloads icon previews, from Wowhead's image server (`wow.zamimg.com`), and asks GitHub whether a newer version exists (you can turn that off in **Settings**).

**Why isn't my character in "Characters and profiles"?**
Total RP 3 only knows a character once it has logged in with the add-on enabled. Log in once with that character, then come back.

**Can I move my profiles to another PC?**
Yes. Use **Export all profiles** on one computer and **Import profiles** on the other.

**How do I update?**
When a newer version is out, a notice at the top offers the download. Download it, close the editor and replace the old file or app: your settings and profiles stay. See [Updating](#updating).

**Is the interface only in English?**
For now, yes.

## Wishlist

Ideas, not promises. Open an issue if one of them matters to you:

- Localisation
- Edit the profiles of several game versions side by side
- Spell checking in the text editors

## Contributing

Bug reports and ideas are welcome via [Issues](../../issues/new/choose). Pull requests too.

When reporting a bug, please include your game version (Retail / Forever / …), the editor version (next to the title), and the text of any error message. Unexpected errors are also written, with their details, to `error.log` in the app data folder (**Settings → Open the app data folder**). Please don't attach your `totalRP3.lua` publicly: it contains your profiles and private notes.

### Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows, macOS or Linux.

```sh
dotnet run --project src                                   # build and start
dotnet publish src -c Release -r win-x64 -o build/win-x64  # one self-contained file (also linux-x64, osx-arm64, osx-x64)
dotnet build tests/SelfTest.csproj -c Release              # the core self-test
```

On Windows, `build.ps1` does the publish and names the file `TRP3 Editor.exe`: `pwsh -File build.ps1 [-Rid win-x64] [-Test]`. Every tag `v*` pushed to GitHub builds all four downloads and publishes a release (`.github/workflows/release.yml`).

<details>
<summary><b>Project layout</b></summary>

| Path | What's in it |
|---|---|
| `src/Lua.cs` | Line-based SavedVariables parser and serializer (unchanged blocks round-trip byte for byte), plus the format validator |
| `src/Core.cs` | Character and companion profiles, the profile each character uses, notes, minimal edits, safe save, installation discovery, icon lists |
| `src/Exchange.cs` | Import/export in Total RP 3's own format (PEM, raw deflate, CBOR) |
| `src/Checks.cs` | TRP3 helpers and the profile checks |
| `src/Support.cs` | Settings, icon cache, TRP3 markup preview, UI helpers |
| `src/Theme.cs` | Themes (light and dark), fonts, control styles |
| `src/ColorPickerStyles.axaml` | The colour picker's styles |
| `src/App.cs` | The program and the main window ([Avalonia](https://avaloniaui.net/)) |
| `fonts/` | Cinzel and EB Garamond (SIL OFL 1.1), embedded at build time |
| `assets/` | The logo (`logo.svg`, the source of `icon.png` and `app.ico`) and `banner.html`, the source of `docs/banner.png` |
| `tests/SelfTest.cs` | Core self-test: `dotnet tests/bin/Release/net10.0/SelfTest.dll <copy of totalRP3.lua> <work dir> - [icon list] [flavor folder]` |
| `tests/verify.py` | Independent check of a saved file, with its own Lua parser: `py -I verify.py <original> <saved> [expected.json]` |
| `tests/verify_export.py` | Independent check that every exported block decodes to the matching profile |
| `tests/ui-*.ps1` | End-to-end GUI tests for Windows (UI Automation): save, profiles, companions, characters, import/export, themes, templates; they always run on copies under `testdata/` |

</details>

## Credits & License

Made for the people who write their characters as carefully as they play them.

- [Total RP 3](https://github.com/Total-RP/Total-RP-3), the add-on this editor is made for.
- Built with [Avalonia](https://avaloniaui.net/) and .NET.
- Fonts: [Cinzel](https://fonts.google.com/specimen/Cinzel) and [EB Garamond](https://fonts.google.com/specimen/EB+Garamond), under the SIL Open Font License 1.1.
- Icon previews: Wowhead (`wow.zamimg.com`).

Released under the [MIT License](LICENSE). The banner artwork was created for this project and is covered by the same license.

<sub>Unofficial project, not affiliated with Blizzard Entertainment or the authors of Total RP 3. World of Warcraft is a trademark of Blizzard Entertainment.</sub>
