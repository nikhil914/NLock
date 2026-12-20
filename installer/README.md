# Nlock installer

Uninstall must restore every Quick Lock folder with no master-password prompt, and abort if any restore fails.

## Custom uninstall action

`Nlock.Setup.exe uninstall-restore` is the shared action for the MSI and the per-user EXE uninstaller.

1. Resolve the recovery folder from `--recovery-folder`, then `%LocalAppData%\Nlock\settings\config.json`, then `%USERPROFILE%\Nlock Recovery`.
2. Restore every locked Quick Lock item with the existing password-free restore (journal is updated when present; recovery snapshots remain authoritative).
3. Exit 0 if every restore succeeded. Exit 3 if any restore failed. MSI `Return="check"` treats that as uninstall failure and leaves Nlock installed.

Settings **Restore all folders before uninstall** and `Nlock.Recovery uninstall-restore --yes` stay available.

## Per-user EXE

```powershell
dotnet publish src/Nlock.App/Nlock.App.csproj -c Release -o installer/publish
dotnet publish src/Nlock.Recovery/Nlock.Recovery.csproj -c Release -o installer/publish
dotnet publish src/Nlock.Setup/Nlock.Setup.csproj -c Release -o installer/publish
installer\publish\Nlock.Setup.exe install --source installer\publish
```

Uninstall from Apps & Features runs `Nlock.Setup.exe uninstall`, which restores first and removes binaries only after restore succeeds.

## MSI

Build on Windows with WiX. See `installer/scripts/pack.ps1` and `installer/Nlock.wxs`. The MSI custom action is scheduled `Before="RemoveFiles"` with `Condition="REMOVE=&quot;ALL&quot;"`.

Linux CI compiles `Nlock.Setup` and runs restore-and-abort tests. It cannot build or run the MSI, apply NTFS ACLs, or prove Windows uninstall.
