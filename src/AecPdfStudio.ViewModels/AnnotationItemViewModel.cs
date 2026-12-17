using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Observable ViewModel for a PDF annotation, shared by the SkiaSharp canvas overlay and the Markups List.
/// </summary>
public sealed partial class AnnotationItemViewModel : ObservableObject
{
    public AnnotationModel Model { get; }

    public AnnotationItemViewModel(AnnotationModel model)
    {
        Model = model;
    }

    public string Id => Model.Id;
    public int PageIndex => Model.PageIndex;
    public int PageNumber => Model.PageIndex + 1;
    public string PageLabel => $"Page {Model.PageIndex + 1}";
    public AnnotationSubtype Subtype => Model.Subtype;
    public string TypeDisplay => Model.Subtype.ToString();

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
            OnPropertyChanged();
            OnPropertyChanged(nameof(DateDisplay));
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
        }
    }

    public string ColorHex => Model.Style.StrokeColorHex;
    public string LayerId => Model.LayerId ?? string.Empty;
    public string LayerName => Model.LayerName;
    public string Space
    {
        get => Model.Space;
        set
        {
            if (Model.Space == value) return;
            Model.Space = value;
            OnPropertyChanged();
        }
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
        }
    }

    public bool IsVisible
    {
        get => Model.IsVisible;
        set
        {
            if (Model.IsVisible == value) return;
            Model.IsVisible = value;
            OnPropertyChanged();
        }
    }

    public string DateDisplay => Model.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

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
