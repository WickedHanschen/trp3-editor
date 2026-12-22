# Changelog

All notable changes to **TRP3 Editor** are documented in this file.

## [2.0.3] - Unreleased

### Fixed
- The editor now writes and verifies a temporary file before replacing your SavedVariables file and keeping the previous version as a backup.
- If the editor detects that another program changed the file while a save was in progress, it stops the save so you can review the changes.
- SelfTest now refuses to run in a nonempty work directory to avoid deleting unrelated files.
