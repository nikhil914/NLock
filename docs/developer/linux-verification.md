# Linux verification notes

This engine and WPF UI were implemented against the approved Windows design and tested on Linux where the stack allows.

## Verified on Linux

- Recovery gate refuses lock until both the key file and code are confirmed
- Argon2id wrap/unwrap, recovery-key wrap, Crockford recovery-code checksum
- Snapshot write, integrity hash reject, journal round-trip
- Quick Lock / hide / unlock / recovery-key unlock on the portable host
- Password-free restore, including Recovery CLI and missing operational journal
- Crash self-heal of `LockIntent`
- Deep Lock stub refuses vaulting
- WPF project compiles with `EnableWindowsTargeting`
- ViewModel wiring tests: onboarding gate, drop-to-lock, search, unlock prompt, Lock All, password reset
- Uninstall restore-and-abort decision: `Nlock.Setup uninstall-restore` restores locked folders with no password and returns abort when any restore fails; EXE uninstall leaves the install directory in that case

## Not verified here (needs Windows 10 22H2 and Windows 11)

- Running `Nlock.exe` on a real desktop
- Mica/Acrylic backdrop, Fluent title bar, dark/light visual theme
- Drag-and-drop from File Explorer
- NTFS `DirectorySecurity` / exact lock DACL on root and children
- Native `FILE_ATTRIBUTE_HIDDEN | FILE_ATTRIBUTE_SYSTEM`
- Explorer hide behavior and `SHChangeNotify`
- DPAPI `ProtectedData` CurrentUser scope
- `icacls /save` and `/restore`
- Volume NTFS/ReFS detection, file ids, long-path `\\?\` I/O
- MSI custom uninstall action, Apps & Features EXE uninstall, and real NTFS restore during uninstall

## Windows-only tests

Run `dotnet test Nlock.sln` on Windows 10 22H2 and Windows 11 before a release. These skip on Linux:

- `LockTreeTests.WindowsOnly_ExactLockDaclOnRootAndChildren_AndOriginalComesBack`
- `LockTreeTests.WindowsOnly_IcaclsBackupFinishesOnALargeTree` (5,000 files)
- `QuickLockEngineTests.WindowsOnly_NativeAclAndAttributes`
- `DpapiTests.WindowsOnly_DpapiRoundTrip`
