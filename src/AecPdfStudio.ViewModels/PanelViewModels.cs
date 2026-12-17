using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

public abstract class WorkspacePanelViewModel : ObservableObject
{
    public abstract WorkspacePanelKind Kind { get; }
    public abstract string Title { get; }
    public abstract string PlaceholderSummary { get; }
}

public sealed class ThumbnailsPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Thumbnails;
    public override string Title => "Thumbnails";
    public override string PlaceholderSummary => string.Empty;
}

public sealed class BookmarksPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Bookmarks;
    public override string Title => "Bookmarks";
    public override string PlaceholderSummary => "Document outline / bookmarks tree (Stage 5).";
}

public sealed class ToolChestPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.ToolChest;
    public override string Title => "Tool Chest";
    public override string PlaceholderSummary => string.Empty;
}

public sealed class LayersPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Layers;
    public override string Title => "Layers";
    public override string PlaceholderSummary => string.Empty;
}

public sealed class MeasurementsPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Measurements;
    public override string Title => "Measurements";
    public override string PlaceholderSummary => "Scale calibration, Length, Area, Perimeter, Volume, and Count takeoff tools (Stage 4).";
}

public sealed class SearchPanelHostViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Search;
    public override string Title => "Search";
    public override string PlaceholderSummary => string.Empty;
}

public sealed class PropertiesPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Properties;
    public override string Title => "Properties";
    public override string PlaceholderSummary => string.Empty;
}

public sealed class MarkupsListPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.MarkupsList;
    public override string Title => "Markups List";
    public override string PlaceholderSummary => string.Empty;
}
