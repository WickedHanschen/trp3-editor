# TRP3 Editor

A native Windows editor (WPF, single .exe) for Total RP 3 profiles in World of Warcraft SavedVariables, for every game version installed (Retail, Classic, Classic Era, Anniversary…). The user guide is in `dist-files/README.txt`.

## Build

No SDK is needed: `build.ps1` uses the C# compiler that ships with Windows (.NET Framework 4.x).

```
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1        # build\TRP3 Editor.exe
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Test  # also build\SelfTest.exe
```

## Layout

- `src/Lua.cs`: line-based SavedVariables parser and serializer (unchanged blocks round-trip byte for byte), plus the format validator.
- `src/Core.cs`: character and companion profiles, the profile each character uses (TRP3_Characters), profile and account-wide notes, minimal edits, safe save (WoW-running check, mtime check, backup, validation, verification), installation discovery, LibRPMedia icon lists.
- `src/Exchange.cs`: profile import/export in Total RP 3's own format (PEM, raw deflate, CBOR).
- `src/Checks.cs`: TRP3 helpers (built-in traits, fields) and the profile checks.
- `src/Support.cs`: settings, icon image cache, TRP3 markup preview, UI helpers.
- `src/Theme.cs`: the themes, each in a light and a dark version (three hand-made families plus one per WoW class, generated from the class colour by `ClassTheme` with a contrast check; `--theme-report <file>` writes the contrast of every theme), fonts and control styles. The build embeds every `.ttf` in `fonts/` (Cinzel and EB Garamond from Google Fonts, SIL OFL 1.1; licences in `fonts/OFL-*.txt`, shipped in the zip).
- `src/App.cs`: the window.
- `tests/SelfTest.cs`: core self-test: `SelfTest.exe <copy of totalRP3.lua> <work dir> - [icon list] [flavor folder]`.
- `tests/verify.py`: independent check of a saved file (its own Lua parser, no shared code): `py -I verify.py <original> <saved> [expected.json]`. The self-test writes `stress.lua` and `stress-expected.json` for it.
- `tests/ui-save-test.ps1`: end-to-end GUI save test on copies under `testdata/`.
- `tests/ui-profile-test.ps1`: GUI test that duplicates a profile, deletes the original and saves (on copies).
- `tests/ui-theme-test.ps1 -Out <folder>`: GUI test of the Theme menu and the Light/Dark toggle (screenshots, choice kept after restart).
- `tests/ui-template-test.ps1`: GUI test that switches the About template (nothing is saved).
- `tests/ui-characters-test.ps1 -Source <lua>`: GUI test that gives a character another profile in "Characters and profiles" and saves (on copies).
- `tests/ui-exchange-test.ps1 -Source <lua> -Out <txt>`: GUI test that exports all profiles, imports them again and saves (on copies).
- `tests/verify_export.py <lua> <export.txt>`: independent check (Python, no shared code) that every exported block decodes to the matching profile of the file.
- `tests/ui-companion-test.ps1 -Source <lua>`: GUI test that creates a companion profile, links a battle pet, sets a roleplay style value and writes a note, then saves (on copies).

## Safety

Saving rewrites only the edited blocks, bumps each block's `v`, and refuses to write while that game's client is running. It also refuses when a block changed on disk, or when the result fails validation. Every save first writes `totalRP3.lua.editor-YYYY-MM-DD_HHMMSS.bak` next to the file.

## License

MIT
