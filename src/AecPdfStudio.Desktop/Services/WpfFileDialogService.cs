using AecPdfStudio.Core.Services;
using Microsoft.Win32;

namespace AecPdfStudio.Desktop.Services;

public sealed class WpfFileDialogService : IFileDialogService
{
    public string? ShowOpenPdfDialog()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open PDF Document",
            Filter = "PDF Documents (*.pdf)|*.pdf|All Files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
