namespace Nlock.Platform.Identity;

public interface IFileIdentity
{
    FileIdentity Read(string path);

    string? FindById(string searchRoot, FileIdentity identity);
}
