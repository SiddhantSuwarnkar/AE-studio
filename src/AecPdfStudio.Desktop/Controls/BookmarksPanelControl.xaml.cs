using System.Windows;
using System.Windows.Controls;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.Desktop.Services;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class BookmarksPanelControl : UserControl
{
    private readonly PdfDocumentManagementService _service = new();
    private MainViewModel? _mainViewModel;
    private List<PdfBookmarkModel> _bookmarks = [];

    public BookmarksPanelControl()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Reload();
    }

    private void Reload()
    {
        _mainViewModel = DataContext as MainViewModel;
        var path = _mainViewModel?.SelectedTab?.FilePath;
        _bookmarks = [];
        if (!string.IsNullOrWhiteSpace(path) && System.IO.File.Exists(path))
        {
            try { _bookmarks = _service.ReadBookmarks(path).ToList(); }
            catch { _bookmarks = []; }
        }
        BookmarksTree.ItemsSource = _bookmarks;
    }

    private void CreateBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (_mainViewModel?.SelectedTab is null) return;
        var dialog = new TextInputDialog("Create Bookmark", "Bookmark title:", "Bookmark") { Owner = Application.Current?.MainWindow };
        if (dialog.ShowDialog() != true) return;
        var title = dialog.ResultText;
        if (string.IsNullOrWhiteSpace(title)) return;
        _bookmarks.Add(new PdfBookmarkModel { Title = title, PageIndex = _mainViewModel.SelectedTab.CurrentPage - 1 });
        SaveAndReload();
    }

    private void RenameBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (BookmarksTree.SelectedItem is not PdfBookmarkModel bookmark) return;
        var dialog = new TextInputDialog("Rename Bookmark", "Bookmark title:", bookmark.Title) { Owner = Application.Current?.MainWindow };
        if (dialog.ShowDialog() != true) return;
        var title = dialog.ResultText;
        if (string.IsNullOrWhiteSpace(title)) return;
        bookmark.Title = title;
        SaveAndReload();
    }

    private void DeleteBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (BookmarksTree.SelectedItem is not PdfBookmarkModel bookmark) return;
        if (!_bookmarks.Remove(bookmark))
            RemoveNested(_bookmarks, bookmark);
        SaveAndReload();
    }

    private static bool RemoveNested(List<PdfBookmarkModel> list, PdfBookmarkModel target)
    {
        foreach (var item in list)
        {
            if (item.Children.Remove(target)) return true;
            if (RemoveNested(item.Children, target)) return true;
        }
        return false;
    }

    private void SaveAndReload()
    {
        var path = _mainViewModel?.SelectedTab?.FilePath;
        if (string.IsNullOrWhiteSpace(path)) return;
        try { _service.SaveBookmarks(path, _bookmarks); }
        catch { }
        Reload();
    }

    private void BookmarksTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is PdfBookmarkModel bookmark)
            _mainViewModel?.NavigateToPage(bookmark.PageIndex + 1);
    }
}
