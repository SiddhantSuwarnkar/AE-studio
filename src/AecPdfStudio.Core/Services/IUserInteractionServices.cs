namespace AecPdfStudio.Core.Services;

/// <summary>
/// Prompts the user for a password when opening an encrypted PDF document.
/// </summary>
public interface IPasswordPromptService
{
    string? PromptForPassword(string fileName, bool isRetry);
}

/// <summary>
/// Displays user-facing error or warning notifications without coupling ViewModels to WPF MessageBox.
/// </summary>
public interface IUserNotificationService
{
    void ShowError(string title, string message);
}

public interface ISaveFileDialogService
{
    string? ShowSaveFileDialog(string defaultFileName, string filter, string title);
    string? ShowOpenImageDialog();
    string? PromptForText(string title, string prompt, string defaultValue = "");
}
