using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Base ViewModel for Stage 1 dockable workspace panels.
/// </summary>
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
    public override string PlaceholderSummary => "Page thumbnails will be generated asynchronously via PDFium in Stage 2.";
}

public sealed class BookmarksPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Bookmarks;
    public override string Title => "Bookmarks";
    public override string PlaceholderSummary => "Document outline / bookmarks tree will be populated from PDFium in Stage 2.";
}

public sealed class ToolChestPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.ToolChest;
    public override string Title => "Tool Chest";
    public override string PlaceholderSummary => "Reusable markup & measurement presets (SQLite) will be enabled in Stage 3.";
}

public sealed class LayersPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Layers;
    public override string Title => "Layers";
    public override string PlaceholderSummary => "PDF Optional Content Groups (OCG visibility, lock, print, export) will be enabled in Stage 3.";
}

public sealed class MeasurementsPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Measurements;
    public override string Title => "Measurements";
    public override string PlaceholderSummary => "Page scale calibration, precision, and takeoff tools will be enabled in Stage 4.";
}

public sealed class PropertiesPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.Properties;
    public override string Title => "Properties";
    public override string PlaceholderSummary => "Selected markup or document properties inspector (Stage 2–3).";
}

public sealed class MarkupsListPanelViewModel : WorkspacePanelViewModel
{
    public override WorkspacePanelKind Kind => WorkspacePanelKind.MarkupsList;
    public override string Title => "Markups List";
    public override string PlaceholderSummary => "Synchronized markup & takeoff table (Subject, Page, Comments, Author, Date, Status, Color, Layer) will be enabled in Stage 3.";

    public IReadOnlyList<string> PlannedColumns { get; } =
    [
        "Subject", "Page", "Comments", "Author", "Date", "Status", "Color", "Layer", "Length", "Area"
    ];
}
