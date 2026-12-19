using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Observable ViewModel for a PDF annotation, shared by the SkiaSharp canvas overlay and the Markups List.
/// </summary>
public sealed partial class AnnotationItemViewModel : ObservableObject
{
    public AnnotationModel Model { get; }

    private string _pageLabel;

    public AnnotationItemViewModel(AnnotationModel model, string? pageLabel = null)
    {
        Model = model;
        _pageLabel = string.IsNullOrWhiteSpace(pageLabel) ? (model.PageIndex + 1).ToString() : pageLabel;
    }

    public event Action<AnnotationItemViewModel, bool>? PropertyEdited;

    public string Id => Model.Id;
    public int PageIndex => Model.PageIndex;
    public int PageNumber => Model.PageIndex + 1;
    public string PageLabel
    {
        get => _pageLabel;
        set
        {
            if (_pageLabel == value) return;
            _pageLabel = value;
            OnPropertyChanged();
        }
    }
    public AnnotationSubtype Subtype => Model.Subtype;
    public string TypeDisplay => Model.Subtype.ToString();
    public string TypeDisplayName => Model.Subtype switch
    {
        AnnotationSubtype.TextBox => "Text Box",
        AnnotationSubtype.Typewriter => "Typewriter",
        AnnotationSubtype.Note => "Note",
        AnnotationSubtype.Callout => "Callout",
        AnnotationSubtype.Pen => "Ink",
        AnnotationSubtype.Highlight => "Highlight",
        AnnotationSubtype.Underline => "Underline",
        AnnotationSubtype.Strikeout => "Strikeout",
        AnnotationSubtype.Squiggly => "Squiggly",
        AnnotationSubtype.Eraser => "Eraser",
        AnnotationSubtype.Line => "Line",
        AnnotationSubtype.Arrow => "Arrow",
        AnnotationSubtype.Arc => "Arc",
        AnnotationSubtype.Polyline => "Polyline",
        AnnotationSubtype.Rectangle => "Rectangle",
        AnnotationSubtype.Ellipse => "Ellipse",
        AnnotationSubtype.Polygon => "Polygon",
        AnnotationSubtype.Cloud => "Cloud",
        AnnotationSubtype.CloudPlus => "Cloud+",
        AnnotationSubtype.Image => "Image",
        AnnotationSubtype.Stamp => "Stamp",
        AnnotationSubtype.Distance => "Distance",
        AnnotationSubtype.Perimeter => "Perimeter",
        AnnotationSubtype.Area => "Area",
        AnnotationSubtype.Count => "Count",
        _ => Model.Subtype.ToString()
    };
    public string TypeIconGlyph => Model.Subtype switch
    {
        AnnotationSubtype.TextBox => "T",
        AnnotationSubtype.Typewriter => "T",
        AnnotationSubtype.Note => "N",
        AnnotationSubtype.Callout => "C",
        AnnotationSubtype.Pen => "P",
        AnnotationSubtype.Highlight => "H",
        AnnotationSubtype.Underline => "U",
        AnnotationSubtype.Strikeout => "S",
        AnnotationSubtype.Squiggly => "~",
        AnnotationSubtype.Eraser => "E",
        AnnotationSubtype.Line => "/",
        AnnotationSubtype.Arrow => "\u2192",
        AnnotationSubtype.Arc => "\u2329",
        AnnotationSubtype.Polyline => "\u22BF",
        AnnotationSubtype.Rectangle => "\u25A1",
        AnnotationSubtype.Ellipse => "\u25CB",
        AnnotationSubtype.Polygon => "\u25B3",
        AnnotationSubtype.Cloud => "\u2601",
        AnnotationSubtype.CloudPlus => "\u2601+",
        AnnotationSubtype.Image => "\u25A7",
        AnnotationSubtype.Stamp => "*",
        _ => "?"
    };

    public string Subject
    {
        get => string.IsNullOrEmpty(Model.Subject) ? Model.Subtype.ToString() : Model.Subject;
        set
        {
            if (Model.Subject == value) return;
            Model.Subject = value;
            Model.ModifiedUtc = DateTimeOffset.UtcNow;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DateDisplay));
            OnPropertyChanged(nameof(DateGroupKey));
            PropertyEdited?.Invoke(this, false);
        }
    }

    public string Contents
    {
        get => Model.Contents;
        set
        {
            if (Model.Contents == value) return;
            Model.Contents = value;
            Model.ModifiedUtc = DateTimeOffset.UtcNow;
            Model.IsAppearanceDirty = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DateDisplay));
            OnPropertyChanged(nameof(DateGroupKey));
            PropertyEdited?.Invoke(this, true);
        }
    }

    public string Author
    {
        get => Model.Author;
        set
        {
            if (Model.Author == value) return;
            Model.Author = value;
            Model.ModifiedUtc = DateTimeOffset.UtcNow;
            OnPropertyChanged();
            PropertyEdited?.Invoke(this, false);
        }
    }

    public string Status
    {
        get => Model.Status;
        set
        {
            if (Model.Status == value) return;
            Model.Status = value;
            Model.ModifiedUtc = DateTimeOffset.UtcNow;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DateDisplay));
            OnPropertyChanged(nameof(DateGroupKey));
            PropertyEdited?.Invoke(this, false);
        }
    }

    public string ColorHex => Model.Style.StrokeColorHex;
    public string LayerId => Model.LayerId ?? string.Empty;
    public string LayerName => string.IsNullOrWhiteSpace(Model.LayerName) ? "(None)" : Model.LayerName;
    public string Space
    {
        get => Model.Space;
        set
        {
            if (Model.Space == value) return;
            Model.Space = value;
            OnPropertyChanged();
            PropertyEdited?.Invoke(this, false);
        }
    }

    public string SpaceDisplay => string.IsNullOrWhiteSpace(Model.Space) ? "(None)" : Model.Space;
    public string DateGroupKey => (Model.CreatedUtc ?? Model.ModifiedUtc)?.ToLocalTime().ToString("yyyy-MM-dd") ?? "(No Date)";

    public string GetCustomValue(string columnName)
        => Model.CustomColumns.TryGetValue(columnName, out var v) ? v : string.Empty;

    public void SetCustomValue(string columnName, string value)
    {
        if (Model.CustomColumns.TryGetValue(columnName, out var existing) && existing == value) return;
        Model.CustomColumns[columnName] = value;
        OnPropertyChanged(nameof(CustomSummary));
        PropertyEdited?.Invoke(this, false);
    }

    public string? GroupId => Model.GroupId;
    public bool IsLocked
    {
        get => Model.IsLocked;
        set
        {
            if (Model.IsLocked == value) return;
            Model.IsLocked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEffectivelyLocked));
            OnPropertyChanged(nameof(IsEditable));
        }
    }

    private bool _isLayerLocked;
    public bool IsLayerLocked
    {
        get => _isLayerLocked;
        set
        {
            if (_isLayerLocked == value) return;
            _isLayerLocked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLayerUnlocked));
            OnPropertyChanged(nameof(IsEffectivelyLocked));
            OnPropertyChanged(nameof(IsEditable));
            OnPropertyChanged(nameof(LayerLockGlyph));
        }
    }

    public bool IsLayerUnlocked => !IsLayerLocked;
    public bool IsEffectivelyLocked => IsLocked || IsLayerLocked;
    public bool IsEditable => !IsEffectivelyLocked;

    public bool IsVisible
    {
        get => Model.IsVisible;
        set
        {
            if (Model.IsVisible == value) return;
            Model.IsVisible = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LayerVisibilityGlyph));
        }
    }
    public string LayerVisibilityGlyph => IsVisible ? "\u25CF" : "\u25CB";
    public string LayerLockGlyph => IsLayerLocked ? "\u25A0" : string.Empty;

    public string CreatedDateDisplay => Model.CreatedUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? string.Empty;
    public string ModifiedDateDisplay => Model.ModifiedUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? string.Empty;
    public string DateDisplay => CreatedDateDisplay;

    public string CustomSummary => Model.CustomColumns.Count == 0
        ? string.Empty
        : string.Join("; ", Model.CustomColumns.Select(kv => $"{kv.Key}: {kv.Value}"));

    [ObservableProperty]
    private bool _isSelected;

    public void NotifyAllChanged()
    {
        OnPropertyChanged(string.Empty);
    }
}
