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
  <img alt="Windows 10 | 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-blue">
  <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-blueviolet">
  <img alt="Total RP 3" src="https://img.shields.io/badge/Total%20RP%203-profiles-orange">
  <img alt="No installation" src="https://img.shields.io/badge/installation-none-success">
  <img alt="Vibecoded" src="https://img.shields.io/badge/vibecoded-claude-orange?logo=claude&logoColor=orange">
</p>

---

Write your character, not a wall of text in a tiny window.

**TRP3 Editor** is a small, portable Windows app for the roleplay profiles of [Total RP 3](https://www.curseforge.com/wow/addons/total-rp-3). It opens the file where the add-on keeps your profiles and gives you a full-size editor for them, with a live preview of how the text will look in game. When you log back in, your profiles are there, and nothing else in the file has changed.

## Why you'll like it

- **Room to write.** Long descriptions, histories and glances in a real editor, with the in-game look previewed as you type.
- **Every profile in one place.** Character and companion profiles, for every game version and account you have installed.
- **Safe by design.** It won't save while the game is running, makes a backup before every save and checks the result before writing it.
- **Shares like the add-on does.** Import and export use Total RP 3's own format, so a profile can go straight into the game.
- **Portable.** One `.exe`, nothing to install, runs from any folder or a USB stick.
- **Private.** Your profiles never leave your computer.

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

Parchment, Leather and gold, Arcane, and one theme for each World of Warcraft class in the class colour. Every theme comes in a light and a dark version.

## Screenshots

| The About tab |
|---|
| ![The About tab, with the text on the left and a live preview on the right](docs/screenshot.png) |

## Installation

1. Download **`TRP3-Editor-1.0.zip`** from [GitHub Releases](../../releases/latest).
2. Unzip it anywhere: your desktop, a games folder, a USB stick.
3. Run **`TRP3 Editor.exe`**.

> The exe is not signed, so on first start Windows may show *"Windows protected your PC"*. Click **More info**, then **Run anyway**.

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

Requires Windows 10 or 11. It uses .NET Framework 4.8, which is already part of Windows.

## FAQ

**Can I use it while WoW is open?**
You can open the app and edit, but saving is blocked until that game version is closed. Other versions aren't affected: you can save your Forever profiles while Retail is running.

**Does it send my profiles anywhere?**
No. Everything stays on your computer. The only thing downloaded is icon previews, from Wowhead's image server (`wow.zamimg.com`).

**Why isn't my character in "Characters and profiles"?**
Total RP 3 only knows a character once it has logged in with the add-on enabled. Log in once with that character, then come back.

**Can I move my profiles to another PC?**
Yes. Use **Export all profiles** on one computer and **Import profiles** on the other.

**Is the interface only in English?**
For now, yes.

## Wishlist

Ideas, not promises. Open an issue if one of them matters to you:

- Localisation
- Edit the profiles of several game versions side by side
- Spell checking in the text editors

## Contributing

Bug reports and ideas are welcome via [Issues](../../issues/new/choose). Pull requests too.

When reporting a bug, please include your game version (Retail / Forever / …), the editor version, and the text of any error message. Please don't attach your `totalRP3.lua` publicly: it contains your profiles and private notes.

### Building from source

You don't need an SDK. `build.ps1` uses the C# compiler that ships with Windows (.NET Framework 4.8).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1          # build\TRP3 Editor.exe
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Test    # also build\SelfTest.exe
```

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
| `src/App.cs` | The window |
| `fonts/` | Cinzel and EB Garamond (SIL OFL 1.1), embedded at build time |
| `tests/SelfTest.cs` | Core self-test: `SelfTest.exe <copy of totalRP3.lua> <work dir> - [icon list] [flavor folder]` |
| `tests/verify.py` | Independent check of a saved file, with its own Lua parser: `py -I verify.py <original> <saved> [expected.json]` |
| `tests/verify_export.py` | Independent check that every exported block decodes to the matching profile |
| `tests/ui-*.ps1` | End-to-end GUI tests (save, profiles, companions, characters, import/export, themes, templates); they always run on copies under `testdata/` |

</details>

## Credits & License

Made for the people who write their characters as carefully as they play them.

- [Total RP 3](https://github.com/Total-RP/Total-RP-3), the add-on this editor is made for.
- Fonts: [Cinzel](https://fonts.google.com/specimen/Cinzel) and [EB Garamond](https://fonts.google.com/specimen/EB+Garamond), under the SIL Open Font License 1.1.
- Icon previews: Wowhead (`wow.zamimg.com`).

Released under the [MIT License](LICENSE). The banner artwork was created for this project and is covered by the same license.

<sub>Unofficial project, not affiliated with Blizzard Entertainment or the authors of Total RP 3. World of Warcraft is a trademark of Blizzard Entertainment.</sub>
