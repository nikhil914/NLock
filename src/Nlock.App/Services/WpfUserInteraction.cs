using System.Windows;
using Microsoft.Win32;
using Nlock.App.Views;
using Nlock.Crypto.RecoveryKey;

namespace Nlock.App.Services;

public sealed class WpfUserInteraction : IUserInteraction
{
    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false
        };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? SaveRecoveryKeyFile(string suggestedPath)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save the Nlock recovery key",
            FileName = RecoveryKeyFile.DefaultFileName,
            Filter = "Nlock recovery key (*.key)|*.key|All files (*.*)|*.*",
            InitialDirectory = System.IO.Path.GetDirectoryName(suggestedPath),
            AddExtension = true,
            DefaultExt = ".key"
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickRecoveryKeyFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open the Nlock recovery key",
            Filter = "Nlock recovery key (*.key)|*.key|All files (*.*)|*.*",
            CheckFileExists = true
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public UnlockPromptResult? PromptUnlock(string folderName)
    {
        var window = new UnlockWindow(folderName)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowDialog() == true ? window.Result : null;
    }

    public void ShowError(string message) =>
        MessageBox.Show(message, "Nlock", MessageBoxButton.OK, MessageBoxImage.Warning);

    public void ShowInfo(string message) =>
        MessageBox.Show(message, "Nlock", MessageBoxButton.OK, MessageBoxImage.Information);

    public bool Confirm(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void CopyText(string text) => Clipboard.SetText(text);
}
