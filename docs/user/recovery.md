# Quick Lock recovery

Quick Lock restore does not need the master password.

1. Run `Nlock.Recovery restore --recovery-folder "<recovery folder>"`.
2. If a snapshot is damaged, restore the DACL first, then `attrib -s -h "<folder>"`.
3. Prefer `icacls /restore` from the saved ACL file over `icacls /reset`.

Deep Lock is not in this build. When vaults ship, they need the master password or the Master Recovery Key.
