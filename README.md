<div align="center">

# TRP3 Editor

**Edit your Total RP 3 profiles outside the game, safely.**

A small, portable Windows app for the roleplay profiles of [Total RP 3](https://www.curseforge.com/wow/addons/total-rp-3) in World of Warcraft.
Retail, Classic, Classic Era, Anniversary: every game version you have installed.

[![Latest release](https://img.shields.io/github/v/release/WickedHanschen/trp3-editor?label=download&style=for-the-badge&color=8a5a2b)](https://github.com/WickedHanschen/trp3-editor/releases/latest)
&nbsp;
![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%7C%2011-3b6ea8?style=for-the-badge)
&nbsp;
[![MIT license](https://img.shields.io/badge/license-MIT-4b7a3b?style=for-the-badge)](LICENSE)

<br><br>

<img src="docs/screenshot.png" alt="TRP3 Editor: the About tab, with the text on the left and a live preview on the right" width="900">

<sub><i>Editing the About page of an example character, with the in-game look previewed live.</i></sub>

</div>

---

## Why

Writing a long character description in a tiny in-game window is no fun. TRP3 Editor gives your profiles a full-size editor with a preview of how the text will look. When you're done you get the same profiles back in the game, and nothing else in the file changes.

## Features

| | |
|---|---|
| 📜 **Character profiles** | Name, titles, colours, icon, every *About* template (free text, blocks, appearance / personality / history), backgrounds, *At first glance* slots and roleplay style. |
| 🐾 **Companion profiles** | Pets, battle pets and mounts. Create them, edit them and link them to a mount, battle pet or hunter/warlock pet. |
| 🧑‍🤝‍🧑 **Characters ↔ profiles** | Choose which profile each of your characters uses at its next login. |
| 🗒️ **Private notes** | Per profile and account-wide, about your own characters or anyone Total RP 3 has met. |
| 🔁 **Import / export** | Uses Total RP 3's own export format: paste a profile straight into the game, or move all your profiles to another PC or game version. |
| 🧪 **Checks** | Spots missing icons, invalid colours and unclosed tags before you see them in game. |
| 🎨 **Themes** | Parchment, Leather and gold, Arcane, and one theme per WoW class, each in light and dark. |

## Your data is safe

TRP3 Editor works on `totalRP3.lua`, the file where the add-on keeps your profiles. It is careful with it:

- 🛑 **It won't save while that version of the game is running.** WoW rewrites the file when it closes, so your changes would be lost.
- 💾 **It makes a backup before every save**: `totalRP3.lua.editor-YYYY-MM-DD_HHMMSS.bak`, next to the file.
- ✂️ **It only rewrites what you changed.** The rest of the file stays identical, byte for byte.
- ✅ **It checks the result before writing it.** If something doesn't look right, nothing is written.
- 👀 **It shows you a summary of every change** before saving.
- 🔒 **It never touches `totalRP3_Data.lua`** (the profiles of other players).

## Getting started

1. Download **`TRP3-Editor-1.0.zip`** from the [latest release](https://github.com/WickedHanschen/trp3-editor/releases/latest).
2. Unzip it anywhere (a USB stick works too) and run **`TRP3 Editor.exe`**. There is nothing to install.
3. The app finds your World of Warcraft folder by itself. If it doesn't, pick it in *Settings*.
4. Choose the game version, the account and a profile, edit it, and click **Save** (with the game closed).

> [!NOTE]
> The exe is not signed, so on first start Windows may show *"Windows protected your PC"*. Click **More info**, then **Run anyway**.

To undo a save: close WoW and rename the backup copy to `totalRP3.lua`.

The full user guide is in [`dist-files/README.txt`](dist-files/README.txt), and it is also included in the zip.

## FAQ

<details>
<summary><b>Can I use it while WoW is open?</b></summary>

You can open the app and edit, but saving is blocked until that game version is closed. Other game versions are not affected: you can save your Classic profiles while Retail is running.
</details>

<details>
<summary><b>Does it send my profiles anywhere?</b></summary>

No. Everything stays on your computer. The only thing downloaded from the internet is icon previews, from Wowhead's image server (`wow.zamimg.com`).
</details>

<details>
<summary><b>Can I share a profile with a friend?</b></summary>

Yes. *Export this profile* gives you the text Total RP 3 itself uses. In game, your friend pastes it into *Character profiles → Create profile → Import profile*.
</details>

<details>
<summary><b>Why isn't my character in "Characters and profiles"?</b></summary>

Total RP 3 only knows a character once it has logged in with the add-on enabled. Log in once with that character, then come back.
</details>

## Building from source

You don't need an SDK. `build.ps1` uses the C# compiler that ships with Windows (.NET Framework 4.8).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1          # build\TRP3 Editor.exe
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Test    # also build\SelfTest.exe
```

<details>
<summary><b>Project layout</b></summary>

| Path | What's in it |
|---|---|
| `src/Lua.cs` | Line-based SavedVariables parser and serializer (unchanged blocks round-trip byte for byte), plus the format validator. |
| `src/Core.cs` | Character and companion profiles, the profile each character uses, notes, minimal edits, safe save, installation discovery, icon lists. |
| `src/Exchange.cs` | Import/export in Total RP 3's own format (PEM, raw deflate, CBOR). |
| `src/Checks.cs` | TRP3 helpers and the profile checks. |
| `src/Support.cs` | Settings, icon cache, TRP3 markup preview, UI helpers. |
| `src/Theme.cs` | Themes (light and dark), fonts, control styles. |
| `src/App.cs` | The window. |
| `fonts/` | Cinzel and EB Garamond (SIL OFL 1.1), embedded at build time. |
| `tests/SelfTest.cs` | Core self-test: `SelfTest.exe <copy of totalRP3.lua> <work dir> - [icon list] [flavor folder]` |
| `tests/verify.py` | Independent check of a saved file, with its own Lua parser: `py -I verify.py <original> <saved> [expected.json]` |
| `tests/verify_export.py` | Independent check that every exported block decodes to the matching profile. |
| `tests/ui-*.ps1` | End-to-end GUI tests (save, profiles, companions, characters, import/export, themes, templates). They always run on copies under `testdata/`. |

</details>

## Credits

- [Total RP 3](https://github.com/Total-RP/Total-RP-3), the add-on this editor is made for.
- Fonts: [Cinzel](https://fonts.google.com/specimen/Cinzel) and [EB Garamond](https://fonts.google.com/specimen/EB+Garamond), under the SIL Open Font License 1.1.
- Icon previews: Wowhead (`wow.zamimg.com`).

## License

[MIT](LICENSE).

<sub>Unofficial project, not affiliated with Blizzard Entertainment or the authors of Total RP 3. World of Warcraft is a trademark of Blizzard Entertainment.</sub>
