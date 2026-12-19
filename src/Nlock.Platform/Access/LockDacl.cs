namespace Nlock.Platform.Access;

/// <summary>
/// Exact Quick Lock DACL from the approved design §8.2.1.
/// Everyone Deny on data rights only (not READ_CONTROL, WRITE_DAC, WRITE_OWNER),
/// SYSTEM Allow Full, Administrators Allow Full. Inheritance disabled.
/// Everyone includes SYSTEM, so backup, Windows Search and sync clients can't read a
/// locked folder either. The owner keeps WRITE_DAC, which is how unlock and recovery work.
/// </summary>
public static class LockDacl
{
    public const string EveryoneSid = "S-1-1-0";
    public const string SystemSid = "S-1-5-18";
    public const string AdministratorsSid = "S-1-5-32-544";

    /// <summary>
    /// FILE_LIST_DIRECTORY | FILE_ADD_FILE | FILE_ADD_SUBDIRECTORY | FILE_READ_EA |
    /// FILE_WRITE_EA | FILE_TRAVERSE | FILE_DELETE_CHILD | FILE_READ_ATTRIBUTES |
    /// FILE_WRITE_ATTRIBUTES | DELETE.
    /// </summary>
    public const int DenyDataRightsMask = 0x000101FF;

    public const string DirectorySddl =
        "D:P(D;OICI;0x101ff;;;WD)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";

    public const string FileSddl =
        "D:P(D;;0x101ff;;;WD)(A;;FA;;;SY)(A;;FA;;;BA)";

    public static string For(bool isDirectory) => isDirectory ? DirectorySddl : FileSddl;
}
