namespace Nlock.App.Services;

public interface IUserInteraction
{
    string? PickFolder(string title);
    string? SaveRecoveryKeyFile(string suggestedPath);
    string? PickRecoveryKeyFile();
    UnlockPromptResult? PromptUnlock(string folderName);
    void ShowError(string message);
    void ShowInfo(string message);
    bool Confirm(string message, string title);
    void CopyText(string text);
}

public sealed class UnlockPromptResult
{
    public string? Password { get; init; }
    public string? RecoveryCode { get; init; }
    public string? RecoveryKeyFilePath { get; init; }
}
