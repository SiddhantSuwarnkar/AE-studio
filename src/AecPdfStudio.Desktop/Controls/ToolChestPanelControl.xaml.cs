using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AecPdfStudio.Core.Models;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class ToolChestPanelControl : UserControl
{
    private Point _dragStart;
    private ToolChestPresetModel? _dragPreset;

    public ToolChestPanelControl()
    {
        InitializeComponent();
    }

    private void OnPresetMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ToolChestPresetModel preset)
        {
            _dragStart = e.GetPosition(this);
            _dragPreset = preset;

            if (DataContext is MainViewModel vm)
            {
                vm.ToolChest.ActivatePresetCommand.Execute(preset);
            }
        }
    }

    private void OnPresetMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragPreset is null) return;
        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _dragStart.X) > 6 || Math.Abs(pos.Y - _dragStart.Y) > 6)
        {
            var preset = _dragPreset;
            _dragPreset = null;
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(ToolChestPresetModel), preset), DragDropEffects.Copy);
        }
    }
}
