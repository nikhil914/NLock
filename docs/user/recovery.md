# Quick Lock recovery

Quick Lock restore does not need the master password. That is deliberate, so a forgotten password never locks you out, and it is also why Quick Lock only keeps out casual access (see the README).

The recovery folder defaults to `%USERPROFILE%\Nlock Recovery`.

1. List lock records: `Nlock.Recovery list --recovery-folder "<recovery folder>"`. Damaged snapshot files show as `DAMAGED`.
2. Restore one folder: `Nlock.Recovery restore --item <id>` or `--path "<folder>"`.
3. Restore everything: `Nlock.Recovery restore --all` (asks first; add `--yes` to skip the question). One failure does not stop the others; failed folders are listed at the end.
4. Pass `--data-folder` when Nlock's data folder is not in the default place, so the app sees the restore too.
5. If a snapshot is damaged, restore the DACL first, then `attrib -s -h "<folder>"`. Prefer `icacls /restore` from the saved ACL file over `icacls /reset`.
6. Uninstalling with the Nlock installer runs the same password-free restore first. If any folder cannot be restored, uninstall stops and Nlock stays installed. You can still use Settings **Restore all folders before uninstall** or `Nlock.Recovery uninstall-restore --yes`.

Exit codes: 0 done, 1 nothing restored or bad arguments, 3 some items failed.

Deep Lock is not in this build. When vaults ship, they need the master password or the Master Recovery Key.
