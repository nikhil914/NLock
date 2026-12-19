# Nlock

Windows 10/11 folder locker and hider. This repository currently contains the **core locking and recovery engine**. The WPF UI is not in this step.

## What this build includes

- Recovery-key gate: nothing locks until the `.key` file **and** the recovery code are confirmed
- Quick Lock: ACL snapshot, Hidden|System on the locked root, password-free restore
- Operational journal and unencrypted recovery snapshots
- Crash self-heal hooks
- `Nlock.Recovery` restore path (no master password)
- Argon2id master-password wrap and recovery-key wrap
- Deep Lock vault stub (refuses vaulting until Phase 3)

## Build and test

Requires the .NET 10 SDK.

```bash
dotnet test Nlock.sln
```

Core libraries target `net10.0` so the engine can be tested on Linux. The shipping product remains a Windows 10/11 app. On Linux, tests use a portable host (Unix mode bits instead of NTFS DACLs, in-memory Hidden|System overlay, software wrap instead of DPAPI).

## Windows checks still required

A Linux run cannot sign off:

- Real NTFS ACL apply/restore and the exact lock DACL
- Native `Hidden | System` attributes
- Explorer visibility / `SHChangeNotify`
- DPAPI CurrentUser wraps
- `icacls /save` backups

See `docs/developer/linux-verification.md`.
