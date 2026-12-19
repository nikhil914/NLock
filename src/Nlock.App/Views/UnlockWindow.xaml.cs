using System.Windows;
using Nlock.App.Services;
using Wpf.Ui.Controls;

namespace Nlock.App.Views;

public partial class UnlockWindow : FluentWindow
{
    public UnlockWindow(string folderName)
    {
        InitializeComponent();
        FolderTitle = "Unlock " + folderName;
        DataContext = this;
    }

    public string FolderTitle { get; }

    public UnlockPromptResult? Result { get; private set; }

    private void BrowseKey_Click(object sender, RoutedEventArgs e)
    {
        var path = new WpfUserInteraction().PickRecoveryKeyFile();
        if (!string.IsNullOrWhiteSpace(path))
        {
            RecoveryFileInput.Text = path;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Unlock_Click(object sender, RoutedEventArgs e)
    {
        var password = PasswordInput.Password;
        var code = RecoveryCodeInput.Text;
        var file = RecoveryFileInput.Text;
        if (string.IsNullOrWhiteSpace(password)
            && string.IsNullOrWhiteSpace(code)
            && string.IsNullOrWhiteSpace(file))
        {
            ErrorText.Text = "Enter the master password, recovery code, or recovery key file.";
            return;
        }

        Result = new UnlockPromptResult
        {
            Password = string.IsNullOrWhiteSpace(password) ? null : password,
            RecoveryCode = string.IsNullOrWhiteSpace(code) ? null : code,
            RecoveryKeyFilePath = string.IsNullOrWhiteSpace(file) ? null : file
        };
        DialogResult = true;
        Close();
    }
}
