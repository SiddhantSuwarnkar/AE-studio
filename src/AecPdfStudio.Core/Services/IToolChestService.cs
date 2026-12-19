using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

/// <summary>
/// Persists Tool Sets and reusable markup presets in SQLite.
/// </summary>
public interface IToolChestService
{
    Task<IReadOnlyList<ToolSetModel>> LoadToolSetsAsync(CancellationToken ct = default);
    Task<ToolSetModel> CreateToolSetAsync(string name, string category = "Custom", CancellationToken ct = default);
    Task RenameToolSetAsync(string toolSetId, string newName, CancellationToken ct = default);
    Task DeleteToolSetAsync(string toolSetId, CancellationToken ct = default);
    Task<ToolChestPresetModel> AddPresetAsync(ToolChestPresetModel preset, CancellationToken ct = default);
    Task UpdatePresetAsync(ToolChestPresetModel preset, CancellationToken ct = default);
    Task RenamePresetAsync(ToolChestPresetModel preset, string newName, CancellationToken ct = default)
    {
        preset.Name = newName;
        return UpdatePresetAsync(preset, ct);
    }
    Task DeletePresetAsync(string presetId, CancellationToken ct = default);
}
