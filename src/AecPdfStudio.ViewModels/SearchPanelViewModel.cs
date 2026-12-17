using System.Collections.ObjectModel;
using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// ViewModel for native PDFium text search across all pages of the active document.
/// </summary>
public sealed partial class SearchPanelViewModel : ObservableObject
{
    private DocumentTabViewModel? _activeTab;
    private CancellationTokenSource? _searchCts;

    public ObservableCollection<TextSearchResult> Results { get; } = [];

    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    private bool _matchCase;

    [ObservableProperty]
    private bool _isSearching;

    [ObservableProperty]
    private string _summaryText = "Enter text to search the active PDF.";

    public event Action<TextSearchResult>? ResultSelected;

    public void AttachDocument(DocumentTabViewModel? tab)
    {
        _searchCts?.Cancel();
        _activeTab = tab;
        Results.Clear();
        SummaryText = tab is null ? "Open a PDF to search." : $"Ready to search '{tab.FileName}'.";
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (_activeTab?.Model.Session is null || string.IsNullOrWhiteSpace(Query))
            return;

        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var ct = _searchCts.Token;

        IsSearching = true;
        Results.Clear();
        SummaryText = "Searching...";

        try
        {
            var matches = await _activeTab.Model.Session.SearchTextAsync(Query, MatchCase, ct);
            if (ct.IsCancellationRequested) return;

            foreach (var m in matches) Results.Add(m);
            SummaryText = $"{Results.Count} match(es) found.";
        }
        catch (OperationCanceledException)
        {
            // Cancelled by newer search.
        }
        finally
        {
            IsSearching = false;
        }
    }

    [RelayCommand]
    private void SelectResult(TextSearchResult? result)
    {
        if (result is not null)
            ResultSelected?.Invoke(result);
    }
}
