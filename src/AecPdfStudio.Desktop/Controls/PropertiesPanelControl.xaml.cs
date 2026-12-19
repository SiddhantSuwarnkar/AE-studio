using System.Windows;
using System.Windows.Controls;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class PropertiesPanelControl : UserControl
{
    private readonly Dictionary<TextBox, string> _textOriginals = [];
    public PropertiesPanelControl()
    {
        InitializeComponent();
    }

    private void TextProperty_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox textBox)
            _textOriginals[textBox] = textBox.Text;
    }

    private void TextProperty_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox textBox || DataContext is not MainViewModel vm) return;
        if (!_textOriginals.Remove(textBox, out var original)) return;
        var field = textBox == SubjectTextBox
            ? AnnotationTextField.Subject
            : textBox == AuthorTextBox
                ? AnnotationTextField.Author
                : AnnotationTextField.Contents;
        vm.CommitTextPropertyEdit(field, original, textBox.Text);
    }

    private void StyleControl_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && vm.SelectedAnnotation is not null)
        {
            vm.ApplyActiveStyleToSelection();
        }
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && vm.SelectedAnnotation is not null)
        {
            vm.ApplyActiveStyleToSelection();
        }
    }

    private void StatusCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || DataContext is not MainViewModel vm || StatusCombo.SelectedItem is not string status) return;
        var removed = e.RemovedItems.Count > 0 ? e.RemovedItems[0]?.ToString() : vm.SelectedAnnotation?.Status;
        if (removed is null || string.Equals(removed, status, StringComparison.Ordinal)) return;
        vm.CommitTextPropertyEdit(AnnotationTextField.Status, removed, status);
    }

    private void LayerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && LayerCombo.SelectedItem is LayerItemViewModel layer && vm.SelectedAnnotation is not null)
        {
            if (vm.AssignSelectedToLayerCommand.CanExecute(layer))
            {
                vm.AssignSelectedToLayerCommand.Execute(layer);
            }
        }
    }
}
