using Nlock.App.Services;

namespace Nlock.App.Tests;

internal sealed class FakeUserInteraction : IUserInteraction
{
    public string? FolderToPick { get; set; }
    public string? RecoveryKeySavePath { get; set; }
    public string? RecoveryKeyOpenPath { get; set; }
    public UnlockPromptResult? UnlockResult { get; set; }
    public string? LastError { get; private set; }
    public string? LastClipboard { get; private set; }

    public string? PickFolder(string title) => FolderToPick;

    public string? SaveRecoveryKeyFile(string suggestedPath) => RecoveryKeySavePath ?? suggestedPath;

    public string? PickRecoveryKeyFile() => RecoveryKeyOpenPath;

    public UnlockPromptResult? PromptUnlock(string folderName) => UnlockResult;

    public void ShowError(string message) => LastError = message;

    public void ShowInfo(string message)
    {
    }

    public bool Confirm(string message, string title) => true;

    public void CopyText(string text) => LastClipboard = text;
}
