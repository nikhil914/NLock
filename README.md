# Nlock

Windows 10/11 folder locker and hider. This repository contains the core locking and recovery engine plus the WPF Fluent UI.

## What Quick Lock protects against

Quick Lock hides a folder and blocks casual access: someone browsing your files in Explorer, a family member on a shared account, an app that scans your folders. It is not encryption. Anyone signed in as you on this PC can undo it, because the folder's owner can always change its permissions (Properties > Security, `icacls`, or `Nlock.Recovery`, which needs no password by design so you can never lose access). An administrator on the PC can undo it too.

For protection against someone who can use your Windows account, use Deep Lock (encrypted vaults) once it ships, or BitLocker.

Also good to know:

- Windows Backup, File History, Windows Search and OneDrive can't read a locked folder, so they skip it while it's locked.
- Hidden folders show up when "Show protected operating system files" is on in Explorer.
- The recovery folder lists every locked folder by path. Keep it on this PC, not in a cloud-sync folder. The default is `%USERPROFILE%\Nlock Recovery`.

## What this build includes

- Recovery-key gate: nothing locks until the `.key` file **and** the recovery code are confirmed
- Quick Lock: ACL snapshot, Hidden|System on the locked root, password-free restore
- Operational journal and unencrypted recovery snapshots
- Crash self-heal hooks
- `Nlock.Recovery` restore path (no master password)
- Argon2id master-password wrap and recovery-key wrap
- Deep Lock vault stub (refuses vaulting until Phase 3)
- WPF dashboard: folder list, drag-and-drop, search, Lock All, Settings, dark/light theme
- 3-step onboarding: master password, recovery key file and code, first folder lock
- Per-user installer (`Nlock.Setup`) whose uninstall restores every locked folder with no password and aborts if restore fails

## Build and test

Requires the .NET 10 SDK. The WPF app targets `net10.0-windows` and runs on Windows 10/11.

```bash
dotnet test Nlock.sln
```

On Windows:

```bash
dotnet run --project src/Nlock.App/Nlock.App.csproj
```

Installer packaging is described in `installer/README.md`. MSI build needs Windows and WiX.

Core libraries target `net10.0` so the engine can be tested on Linux. The shipping product remains a Windows 10/11 app. On Linux, tests use a portable host (Unix mode bits instead of NTFS DACLs, in-memory Hidden|System overlay, software wrap instead of DPAPI).

## Windows checks still required

A Linux run cannot sign off:

- Real NTFS ACL apply/restore and the exact lock DACL
- Native `Hidden | System` attributes
- Explorer visibility / `SHChangeNotify`
- DPAPI CurrentUser wraps
- `icacls /save` backups
- MSI/EXE uninstall on a real Windows install (restore, abort, Apps & Features)

See `docs/developer/linux-verification.md`.

## CI

GitHub Actions runs build and tests on Ubuntu for pull requests and pushes to `main`. Windows-only tests are skipped there; run `dotnet test Nlock.sln` on a Windows 10/11 machine before a release.
