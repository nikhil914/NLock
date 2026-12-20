namespace Nlock.Setup.Uninstall;

/// <summary>
/// Whether uninstall may continue after the password-free restore attempt.
/// </summary>
public enum UninstallDecision
{
    Proceed = 0,
    Abort = 1
}
