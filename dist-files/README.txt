TRP3 Editor 1.0
===============

A Windows editor for Total RP 3 profiles (World of Warcraft), for every game
version: Retail, Classic, Classic Era, Anniversary and the others.

Requirements
------------
Windows 10 or 11. Nothing else: it uses .NET Framework 4.8, which is part of
Windows. There is nothing to install: it is a single .exe file.

How to use it
-------------
1. Put the folder anywhere (a USB stick works too) and open "TRP3 Editor.exe".
2. On first start the app looks for your World of Warcraft folder by itself.
   If it does not find it, choose it in Settings: it is the folder that
   contains _retail_, _classic_ and the other game versions.
3. At the top, choose the game version and account, then the profile.
4. The About tab edits all three About templates (free text, blocks,
   appearance / personality / history), the page background and each
   block's icon and background.
5. The buttons on the right duplicate or delete the current profile. A deleted
   profile is removed only when you save; characters that used it switch to
   Total RP 3's default profile at their next login.
6. Glances & style holds the "At first glance" slots and the Roleplay style
   (injury, death, romance, criminal activity, loss of control, guild).
7. Notes holds your private notes: those of the selected profile and the
   account-wide ones shared by all your profiles. You can add a note about one
   of your profiles or about any player Total RP 3 has met (their names are
   read from totalRP3_Data.lua, which the editor never writes).
8. Characters / Companions at the top switches to the companion profiles of
   pets, battle pets and mounts: name, title, name colour, icon, description,
   background and glances. You can create, duplicate and delete them.
   The Links tab links a companion profile to a mount (by its spell ID, e.g.
   32235; the Wowhead button opens the spell's page to see which mount it is),
   to a battle pet (by the name in your Pet Journal) or to a hunter or warlock
   pet (by its name). The editor cannot see your pets and mounts, so a wrong
   value is saved but does nothing in game; Total RP 3's own menu in game
   lets you pick from a list instead.
9. Import and export (buttons on the right): "Export this profile" gives the
   text Total RP 3 itself uses, so a character profile can be pasted in game
   (Character profiles > Create profile > Import profile). "Export all
   profiles" puts every character and companion profile in one text or file,
   to import with this editor on another computer or game version. "Import
   profiles" reads exports from the game or from the editor and adds them as
   new profiles. Private notes and companion links are not exported.
10. "Characters and profiles" (on the right) chooses the profile each
    character uses from its next login, as if you picked it in game. Only
    characters that have logged in once with Total RP 3 are listed.
11. Click Save. Before anything is written you see a summary of every change.

Keeping your profiles safe
--------------------------
- Saving is blocked while that game version is running: WoW rewrites the
  file when it closes, and your changes would be lost.
- Before every save, a backup copy is written next to the file:
  totalRP3.lua.editor-YYYY-MM-DD_HHMMSS.bak
  To go back, close WoW and rename the copy to totalRP3.lua.
- Only the parts of the file you changed are rewritten; the rest stays
  identical byte for byte.
- If the file changes on disk after you opened it, the app tells you.

Checks
------
The Checks tab lists problems such as icons that do not exist in the game,
invalid colors or About tags that are never closed. They never prevent saving.

Themes
------
The Theme menu at the top chooses the look: Parchment, Leather and gold, Arcane
and one theme for each World of Warcraft class, in the class colour. The Light
and Dark buttons next to it switch any theme between its light and dark
version. Both choices are remembered.

Fonts
-----
The editor uses the Cinzel and EB Garamond fonts, embedded in the exe. Both are
free fonts under the SIL Open Font License 1.1: see OFL-Cinzel.txt and
OFL-EBGaramond.txt. They are not installed in Windows: the app writes them in
its data folder and uses them only itself.

App data
--------
Settings and the icon cache are kept in the "TRP3 Editor data" folder next to
the exe (or in %APPDATA%\TRP3 Editor if that folder is not writable).
Icon previews are downloaded from wow.zamimg.com.

Notes
-----
On first start Windows may show "Windows protected your PC" because the exe is
not signed: click "More info", then "Run anyway".

Unofficial project, not affiliated with Blizzard Entertainment or with the
authors of Total RP 3. World of Warcraft is a trademark of Blizzard
Entertainment.
