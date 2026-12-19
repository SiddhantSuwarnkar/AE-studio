using System.Collections.ObjectModel;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// ViewModel for the Tool Chest panel backed by SQLite (SqliteToolChestService).
/// </summary>
public sealed partial class ToolChestViewModel : ObservableObject
{
    private readonly IToolChestService _toolChestService;
    private readonly ISaveFileDialogService _dialogs;

    public ToolChestViewModel(IToolChestService toolChestService, ISaveFileDialogService dialogs)
    {
        _toolChestService = toolChestService;
        _dialogs = dialogs;
    }

    public ObservableCollection<ToolSetModel> ToolSets { get; } = [];
    public ObservableCollection<ToolSetModel> FilteredToolSets { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isPropertiesMode;

    [ObservableProperty]
    private ToolChestPresetModel? _selectedPreset;

    public event Action<ToolChestPresetModel>? PresetActivated;

    public async Task LoadAsync()
    {
        var sets = await _toolChestService.LoadToolSetsAsync();
        ToolSets.Clear();
        foreach (var s in sets) ToolSets.Add(s);
        ApplySearch();
    }

    partial void OnSearchTextChanged(string value) => ApplySearch();

    private void ApplySearch()
    {
        FilteredToolSets.Clear();
        var term = SearchText?.Trim() ?? string.Empty;
        foreach (var set in ToolSets)
        {
            if (string.IsNullOrEmpty(term) ||
                set.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                set.Presets.Any(p => p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                     p.Subject.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                FilteredToolSets.Add(set);
            }
        }
    }

    [RelayCommand]
    private async Task CreateToolSetAsync()
    {
        var name = _dialogs.PromptForText("New Tool Set", "Enter Tool Set name:");
        if (string.IsNullOrWhiteSpace(name)) return;

        var created = await _toolChestService.CreateToolSetAsync(name.Trim());
        ToolSets.Add(created);
        ApplySearch();
    }

    [RelayCommand]
    private async Task RenameToolSetAsync(ToolSetModel? set)
    {
        if (set is null) return;
        var name = _dialogs.PromptForText("Rename Tool Set", "Enter new name:", set.Name);
        if (string.IsNullOrWhiteSpace(name)) return;

        await _toolChestService.RenameToolSetAsync(set.Id, name.Trim());
        set.Name = name.Trim();
        ApplySearch();
    }

    [RelayCommand]
    private async Task DeleteToolSetAsync(ToolSetModel? set)
    {
        if (set is null) return;
        await _toolChestService.DeleteToolSetAsync(set.Id);
        ToolSets.Remove(set);
        ApplySearch();
    }

    [RelayCommand]
    private async Task DeletePresetAsync(ToolChestPresetModel? preset)
    {
        if (preset is null) return;
        await _toolChestService.DeletePresetAsync(preset.Id);
        var set = ToolSets.FirstOrDefault(s => s.Id == preset.ToolSetId);
        set?.Presets.Remove(preset);
        ApplySearch();
    }

    [RelayCommand]
    private async Task RenamePresetAsync(ToolChestPresetModel? preset)
    {
        if (preset is null) return;
        var name = _dialogs.PromptForText("Rename Tool", "Enter new tool name:", preset.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        await _toolChestService.RenamePresetAsync(preset, name.Trim());
        ApplySearch();
    }

    [RelayCommand]
    private async Task ResetPresetAsync(ToolChestPresetModel? preset)
    {
        if (preset is null) return;
        preset.Subject = string.Empty;
        preset.DefaultContents = string.Empty;
        preset.Style = new AnnotationStyle();
        await _toolChestService.UpdatePresetAsync(preset);
        ApplySearch();
    }

    public async Task AddMarkupAsPresetAsync(AnnotationModel markup, string? targetToolSetId = null)
    {
        var targetSet = ToolSets.FirstOrDefault(s => s.Id == targetToolSetId)
                        ?? ToolSets.FirstOrDefault(s => s.Name == "My Tools")
                        ?? ToolSets.FirstOrDefault();
        if (targetSet is null) return;

        var preset = new ToolChestPresetModel
        {
            ToolSetId = targetSet.Id,
            Name = string.IsNullOrWhiteSpace(markup.Subject) ? markup.Subtype.ToString() : markup.Subject,
            Subtype = markup.Subtype,
            Subject = markup.Subject,
            Style = markup.Style.Clone(),
            DefaultContents = markup.Contents,
            SortOrder = targetSet.Presets.Count
        };

        await _toolChestService.AddPresetAsync(preset);
        targetSet.Presets.Add(preset);
        ApplySearch();
    }

    [RelayCommand]
    private async Task ActivatePreset(ToolChestPresetModel? preset)
    {
        if (preset is null) return;
        SelectedPreset = preset;
        var recents = ToolSets.FirstOrDefault(s => s.Name == "Recents");
        if (recents is not null)
        {
            var existing = recents.Presets.FirstOrDefault(p =>
                p.Name == preset.Name && p.Subtype == preset.Subtype);
            if (existing is not null)
            {
                recents.Presets.Remove(existing);
                await _toolChestService.DeletePresetAsync(existing.Id);
            }
            var recent = new ToolChestPresetModel
            {
                ToolSetId = recents.Id,
                Name = preset.Name,
                Subtype = preset.Subtype,
                Subject = preset.Subject,
                Style = preset.Style.Clone(),
                DefaultContents = preset.DefaultContents,
                SortOrder = 0
            };
            await _toolChestService.AddPresetAsync(recent);
            recents.Presets.Insert(0, recent);
        }
        PresetActivated?.Invoke(preset);
    }
}
