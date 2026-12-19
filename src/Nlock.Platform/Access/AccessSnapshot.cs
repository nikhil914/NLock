namespace Nlock.Platform.Access;

/// <summary>
/// Portable snapshot of one filesystem object's access control.
/// On Windows, <see cref="Sddl"/> is the security descriptor and
/// <see cref="OwnerSid"/> is stored separately because <c>icacls /save</c>
/// does not persist ownership. On the portable host, <see cref="Sddl"/>
/// stores the Unix mode bits so restore can put the original mode back.
/// </summary>
public sealed record AccessSnapshot(
    string Path,
    bool IsDirectory,
    string Sddl,
    string OwnerSid,
    int Attributes);
