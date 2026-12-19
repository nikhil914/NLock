# Linux verification notes

This engine was implemented against the approved Windows design and tested on Linux.

## Verified on Linux

- Recovery gate refuses lock until both the key file and code are confirmed
- Argon2id wrap/unwrap, recovery-key wrap, Crockford recovery-code checksum
- Snapshot write, integrity hash reject, journal round-trip
- Quick Lock / hide / unlock / recovery-key unlock on the portable host
- Password-free restore, including Recovery CLI and missing operational journal
- Crash self-heal of `LockIntent`
- Deep Lock stub refuses vaulting

## Not verified here (needs Windows 10 22H2 and Windows 11)

- NTFS `DirectorySecurity` / exact lock DACL on root and children
- Native `FILE_ATTRIBUTE_HIDDEN | FILE_ATTRIBUTE_SYSTEM`
- Explorer hide behavior and `SHChangeNotify`
- DPAPI `ProtectedData` CurrentUser scope
- `icacls /save` and `/restore`
- Volume NTFS/ReFS detection, file ids, long-path `\\?\` I/O
