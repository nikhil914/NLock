using Nlock.Core.FirstRun;
using Nlock.Crypto.Password;
using Nlock.Platform;

namespace Nlock.Core.Tests;

/// <summary>
/// Temp folder layout plus an engine with the gate already open.
/// </summary>
internal sealed class TestEngine : IDisposable
{
    public const string Password = "master-password";

    public TestEngine(bool openGate = true)
    {
        Root = Path.Combine(Path.GetTempPath(), "nlock-t-" + Guid.NewGuid().ToString("N"));
        Folder = Path.Combine(Root, "photos");
        Data = Path.Combine(Root, "data");
        Recovery = Path.Combine(Root, "recovery");
        KeyPath = Path.Combine(Root, "Nlock-Recovery.key");
        Directory.CreateDirectory(Folder);
        Engine = NewEngine();
        if (openGate)
        {
            First = Engine.BeginFirstRun(Password, KeyPath, Recovery);
            Engine.ConfirmRecoveryFile(KeyPath);
            Engine.ConfirmRecoveryCode(First.RecoveryCode);
        }
    }

    public string Root { get; }
    public string Folder { get; }
    public string Data { get; }
    public string Recovery { get; }
    public string KeyPath { get; }
    public NlockEngine Engine { get; }
    public FirstRunResult? First { get; }

    public NlockEngine NewEngine() => new(
        new NlockPaths(Data, Recovery),
        PlatformServices.CreateDefault(),
        kdf: KdfParameters.Testing);

    public string NewFolder(string name)
    {
        var path = Path.Combine(Root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        Engine.Dispose();
        if (!Directory.Exists(Root))
        {
            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            OpenUp(Root);
        }

        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception)
        {
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void OpenUp(string dir)
    {
        try
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var child in Directory.EnumerateDirectories(dir))
            {
                OpenUp(child);
            }
        }
        catch (Exception)
        {
        }
    }
}
