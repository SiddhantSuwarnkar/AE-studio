using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

public sealed partial class LayerItemViewModel : ObservableObject
{
    public PdfLayerModel Model { get; }

    public LayerItemViewModel(PdfLayerModel model)
    {
        Model = model;
    }

    public string Id => Model.Id;

    public string Name
    {
        get => Model.Name;
        set
        {
            if (Model.Name == value) return;
            Model.Name = value;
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
            VisibilityChanged?.Invoke(this);
        }
    }

    [ObservableProperty]
    private bool _isActiveMarkupLayer;

    public bool IsLocked
    {
        get => Model.IsLocked;
        set
        {
            if (Model.IsLocked == value) return;
            Model.IsLocked = value;
            OnPropertyChanged();
            LockChanged?.Invoke(this);
        }
    }

    public bool AllowPrint
    {
        get => Model.AllowPrint;
        set
        {
            if (Model.AllowPrint == value) return;
            Model.AllowPrint = value;
            OnPropertyChanged();
            PrintOrExportChanged?.Invoke(this);
        }
    }

    public bool AllowExport
    {
        get => Model.AllowExport;
        set
        {
            if (Model.AllowExport == value) return;
            Model.AllowExport = value;
            OnPropertyChanged();
            PrintOrExportChanged?.Invoke(this);
        }
    }

    public event Action<LayerItemViewModel>? VisibilityChanged;
    public event Action<LayerItemViewModel>? LockChanged;
    public event Action<LayerItemViewModel>? PrintOrExportChanged;
}
