using System.Text.Json;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using Microsoft.Data.Sqlite;

namespace AecPdfStudio.Core.Storage;

/// <summary>
/// SQLite-backed Tool Chest repository storing Tool Sets and reusable AnnotationStyle presets.
/// </summary>
public sealed class SqliteToolChestService : IToolChestService
{
    private readonly string _connectionString;
    private bool _initialized;

    public SqliteToolChestService(string? dbPath = null)
    {
        var path = dbPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AecPdfStudio",
            "toolchest.db");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString();
    }

    private async Task EnsureInitializedAsync(CancellationToken ct)
    {
        if (_initialized) return;

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS ToolSets (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    Category TEXT NOT NULL,
                    SortOrder INTEGER NOT NULL
                );
                CREATE TABLE IF NOT EXISTS ToolPresets (
                    Id TEXT PRIMARY KEY,
                    ToolSetId TEXT NOT NULL,
                    Name TEXT NOT NULL,
                    Subtype TEXT NOT NULL,
                    Subject TEXT NOT NULL,
                    StyleJson TEXT NOT NULL,
                    DefaultContents TEXT NOT NULL,
                    SortOrder INTEGER NOT NULL,
                    FOREIGN KEY(ToolSetId) REFERENCES ToolSets(Id) ON DELETE CASCADE
                );
                """;
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using (var countCmd = conn.CreateCommand())
        {
            countCmd.CommandText = "SELECT COUNT(*) FROM ToolSets";
            var count = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
            if (count == 0)
            {
                await SeedDefaultToolSetsAsync(conn, ct);
            }
            else
            {
                await EnsureMissingDefaultGroupsAsync(conn, ct);
            }
        }

        _initialized = true;
    }

    private static async Task EnsureMissingDefaultGroupsAsync(SqliteConnection conn, CancellationToken ct)
    {
        var required = new[]
        {
            ("My Tools","Personal"), ("Recents","Personal"), ("Architect Review","Review"),
            ("Contractor Review","Review"), ("Engineer Review","Review"),
            ("General Measurements","Takeoff"), ("Design Symbols","Symbols")
        };
        for (var i = 0; i < required.Length; i++)
        {
            var (name, category) = required[i];
            await using var check = conn.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM ToolSets WHERE Name = $name";
            check.Parameters.AddWithValue("$name", name);
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) > 0)
            {
                await using var idCmd = conn.CreateCommand();
                idCmd.CommandText = "SELECT Id FROM ToolSets WHERE Name = $name";
                idCmd.Parameters.AddWithValue("$name", name);
                var setId = Convert.ToString(await idCmd.ExecuteScalarAsync(ct)) ?? string.Empty;
                await EnsureDefaultPresetsAsync(conn, setId, name, ct);
                continue;
            }

            var set = new ToolSetModel { Name = name, Category = category, SortOrder = i };
            await using var insert = conn.CreateCommand();
            insert.CommandText = "INSERT INTO ToolSets (Id, Name, Category, SortOrder) VALUES ($id,$name,$cat,$ord)";
            insert.Parameters.AddWithValue("$id", set.Id);
            insert.Parameters.AddWithValue("$name", name);
            insert.Parameters.AddWithValue("$cat", category);
            insert.Parameters.AddWithValue("$ord", i);
            await insert.ExecuteNonQueryAsync(ct);

            var presets = DefaultPresetsFor(name);
            for (var p = 0; p < presets.Length; p++)
            {
                var preset = presets[p];
                await InsertPresetAsync(conn, new ToolChestPresetModel
                {
                    ToolSetId = set.Id,
                    Name = preset.Name,
                    Subtype = preset.Subtype,
                    Subject = preset.Subject,
                    Style = new AnnotationStyle
                    {
                        StrokeColorHex = preset.Stroke,
                        FillColorHex = preset.Fill,
                        Opacity = 1,
                        LineWidth = 2
                    },
                    DefaultContents = preset.Contents,
                    SortOrder = p
                }, ct);
            }
        }
    }

    private static async Task EnsureDefaultPresetsAsync(SqliteConnection conn, string setId, string setName, CancellationToken ct)
    {
        var presets = DefaultPresetsFor(setName);
        for (var i = 0; i < presets.Length; i++)
        {
            var preset = presets[i];
            await using var check = conn.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM ToolPresets WHERE ToolSetId = $setId AND Name = $name";
            check.Parameters.AddWithValue("$setId", setId);
            check.Parameters.AddWithValue("$name", preset.Name);
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) > 0) continue;
            await InsertPresetAsync(conn, new ToolChestPresetModel
            {
                ToolSetId = setId,
                Name = preset.Name,
                Subtype = preset.Subtype,
                Subject = preset.Subject,
                Style = new AnnotationStyle
                {
                    StrokeColorHex = preset.Stroke,
                    FillColorHex = preset.Fill,
                    Opacity = 1,
                    LineWidth = 2
                },
                DefaultContents = preset.Contents,
                SortOrder = i
            }, ct);
        }
    }

    private static (string Name, AnnotationSubtype Subtype, string Subject, string Stroke, string Fill, string Contents)[]
        DefaultPresetsFor(string setName) => setName switch
    {
        "My Tools" => [
            ("Red Cloud", AnnotationSubtype.Cloud, "Revision Cloud", "#E53935", "#00000000", ""),
            ("Yellow Highlight", AnnotationSubtype.Highlight, "Highlight", "#FDD835", "#FDD835", "")
        ],
        "Architect Review" => [
            ("Review Cloud", AnnotationSubtype.Cloud, "Architect", "#1E88E5", "#00000000", ""),
            ("Review Text", AnnotationSubtype.TextBox, "Architect", "#1E88E5", "#FFFFFF", "Review"),
            ("Approval Stamp", AnnotationSubtype.Stamp, "Architect", "#2E7D32", "#E8F5E9", "APPROVED"),
            ("Highlight", AnnotationSubtype.Highlight, "Architect", "#FDD835", "#FDD835", ""),
            ("Arrow", AnnotationSubtype.Arrow, "Architect", "#1E88E5", "#00000000", ""),
            ("Callout", AnnotationSubtype.Callout, "Architect", "#1E88E5", "#FFFFFF", "Provide detail"),
            ("Revision Marker", AnnotationSubtype.Rectangle, "Architect", "#E53935", "#00000000", "")
        ],
        "Contractor Review" => [
            ("RFI Marker", AnnotationSubtype.Note, "Contractor", "#FB8C00", "#FFF59D", "RFI"),
            ("Issue Cloud", AnnotationSubtype.Cloud, "Contractor", "#FB8C00", "#00000000", ""),
            ("Comment", AnnotationSubtype.TextBox, "Contractor", "#37474F", "#FFFFFF", ""),
            ("Construction Note", AnnotationSubtype.Callout, "Contractor", "#37474F", "#FFFFFF", ""),
            ("Check Marker", AnnotationSubtype.Ellipse, "Contractor", "#43A047", "#3343A047", "")
        ],
        "Engineer Review" => [
            ("Structural Issue", AnnotationSubtype.Polygon, "Engineer", "#8E24AA", "#338E24AA", ""),
            ("Electrical Issue", AnnotationSubtype.Cloud, "Engineer", "#FDD835", "#33FDD835", ""),
            ("Mechanical Issue", AnnotationSubtype.Cloud, "Engineer", "#1E88E5", "#331E88E5", ""),
            ("Inspection Marker", AnnotationSubtype.Note, "Engineer", "#43A047", "#FFF59D", "Inspect"),
            ("Revision Arrow", AnnotationSubtype.Arrow, "Engineer", "#E53935", "#00000000", "")
        ],
        "General Measurements" => [
            ("Distance", AnnotationSubtype.Distance, "Measurement", "#00897B", "#00000000", ""),
            ("Perimeter", AnnotationSubtype.Perimeter, "Measurement", "#00897B", "#00000000", ""),
            ("Area", AnnotationSubtype.Area, "Measurement", "#43A047", "#3343A047", ""),
            ("Count", AnnotationSubtype.Count, "Measurement", "#FB8C00", "#33FB8C00", "")
        ],
        "Design Symbols" => [
            ("Text Symbol", AnnotationSubtype.TextBox, "Symbol", "#37474F", "#FFFFFF", "Text"),
            ("Rectangle", AnnotationSubtype.Rectangle, "Symbol", "#1E88E5", "#00000000", ""),
            ("Circle", AnnotationSubtype.Ellipse, "Symbol", "#1E88E5", "#00000000", ""),
            ("Cloud", AnnotationSubtype.Cloud, "Symbol", "#E53935", "#00000000", ""),
            ("Arrow", AnnotationSubtype.Arrow, "Symbol", "#1E88E5", "#00000000", "")
        ],
        _ => []
    };

    public async Task<IReadOnlyList<ToolSetModel>> LoadToolSetsAsync(CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await EnsureMissingDefaultGroupsAsync(conn, ct);

        var sets = new Dictionary<string, ToolSetModel>(StringComparer.Ordinal);
        var ordered = new List<ToolSetModel>();

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, Name, Category, SortOrder FROM ToolSets ORDER BY SortOrder, Name";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var set = new ToolSetModel
                {
                    Id = reader.GetString(0),
                    Name = reader.GetString(1),
                    Category = reader.GetString(2),
                    SortOrder = reader.GetInt32(3)
                };
                sets[set.Id] = set;
                ordered.Add(set);
            }
        }

        await using (var pCmd = conn.CreateCommand())
        {
            pCmd.CommandText = "SELECT Id, ToolSetId, Name, Subtype, Subject, StyleJson, DefaultContents, SortOrder FROM ToolPresets ORDER BY SortOrder, Name";
            await using var reader = await pCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var setId = reader.GetString(1);
                if (!sets.TryGetValue(setId, out var parent)) continue;
                Enum.TryParse<AnnotationSubtype>(reader.GetString(3), out var subtype);
                var style = JsonSerializer.Deserialize<AnnotationStyle>(reader.GetString(5)) ?? new AnnotationStyle();
                parent.Presets.Add(new ToolChestPresetModel
                {
                    Id = reader.GetString(0),
                    ToolSetId = setId,
                    Name = reader.GetString(2),
                    Subtype = subtype,
                    Subject = reader.GetString(4),
                    Style = style,
                    DefaultContents = reader.GetString(6),
                    SortOrder = reader.GetInt32(7)
                });
            }
        }

        return ordered;
    }

    public async Task<ToolSetModel> CreateToolSetAsync(string name, string category = "Custom", CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var model = new ToolSetModel { Name = name, Category = category, SortOrder = 100 };

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO ToolSets (Id, Name, Category, SortOrder) VALUES ($id, $name, $cat, $ord)";
        cmd.Parameters.AddWithValue("$id", model.Id);
        cmd.Parameters.AddWithValue("$name", model.Name);
        cmd.Parameters.AddWithValue("$cat", model.Category);
        cmd.Parameters.AddWithValue("$ord", model.SortOrder);
        await cmd.ExecuteNonQueryAsync(ct);
        return model;
    }

    public async Task RenameToolSetAsync(string toolSetId, string newName, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE ToolSets SET Name = $name WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", toolSetId);
        cmd.Parameters.AddWithValue("$name", newName);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteToolSetAsync(string toolSetId, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM ToolSets WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", toolSetId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<ToolChestPresetModel> AddPresetAsync(ToolChestPresetModel preset, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await InsertPresetAsync(conn, preset, ct);
        return preset;
    }

    public async Task UpdatePresetAsync(ToolChestPresetModel preset, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE ToolPresets
            SET Name = $name, Subject = $subj, StyleJson = $style, DefaultContents = $contents
            WHERE Id = $id
            """;
        cmd.Parameters.AddWithValue("$id", preset.Id);
        cmd.Parameters.AddWithValue("$name", preset.Name);
        cmd.Parameters.AddWithValue("$subj", preset.Subject);
        cmd.Parameters.AddWithValue("$style", JsonSerializer.Serialize(preset.Style));
        cmd.Parameters.AddWithValue("$contents", preset.DefaultContents);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeletePresetAsync(string presetId, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM ToolPresets WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", presetId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task RenamePresetAsync(ToolChestPresetModel preset, string newName, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE ToolPresets SET Name = $name WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", preset.Id);
        cmd.Parameters.AddWithValue("$name", newName);
        await cmd.ExecuteNonQueryAsync(ct);
        preset.Name = newName;
    }

    private static async Task SeedDefaultToolSetsAsync(SqliteConnection conn, CancellationToken ct)
    {
        var defaults = new (string Name, string Cat, (string PName, AnnotationSubtype Sub, string Subj, string Stroke, string Fill, string Text)[] Presets)[]
        {
            ("My Tools", "Personal", [
                ("Red Cloud", AnnotationSubtype.Cloud, "Revision Cloud", "#E53935", "#00000000", ""),
                ("Yellow Highlight", AnnotationSubtype.Highlight, "Highlight", "#FDD835", "#FDD835", "")
            ]),
            ("Recents", "Personal", []),
            ("Architect Review", "Review", [
                ("Arch Cloud+", AnnotationSubtype.CloudPlus, "Architect", "#1E88E5", "#00000000", "Verify detail"),
                ("Arch Callout", AnnotationSubtype.Callout, "Architect", "#1E88E5", "#FFFFFF", "Provide wall type"),
                ("Arch Note", AnnotationSubtype.Note, "Architect", "#FDD835", "#FDD835", "Architect Note")
            ]),
            ("Contractor Review", "Review", [
                ("RFI Cloud", AnnotationSubtype.Cloud, "Contractor", "#FB8C00", "#00000000", "RFI Required"),
                ("Approved Stamp", AnnotationSubtype.Stamp, "Submittal", "#2E7D32", "#E8F5E9", "APPROVED"),
                ("Strikeout", AnnotationSubtype.Strikeout, "Revision", "#E53935", "#00000000", "")
            ]),
            ("Engineer Review", "Review", [
                ("Structural Arrow", AnnotationSubtype.Arrow, "Engineer", "#8E24AA", "#00000000", ""),
                ("Detail Box", AnnotationSubtype.Rectangle, "Engineer", "#8E24AA", "#00000000", ""),
                ("Freehand Redline", AnnotationSubtype.Pen, "Engineer", "#E53935", "#00000000", "")
            ]),
            ("General Measurements", "Takeoff", [
                ("Reference Line", AnnotationSubtype.Line, "Dimension", "#00897B", "#00000000", ""),
                ("Zone Box", AnnotationSubtype.Rectangle, "Area", "#43A047", "#3343A047", "")
            ]),
            ("Design Symbols", "Symbols", [
                ("Circle Tag", AnnotationSubtype.Ellipse, "Tag", "#1E88E5", "#00000000", ""),
                ("Polyline Path", AnnotationSubtype.Polyline, "Path", "#1E88E5", "#00000000", "")
            ]),
            ("Construction Symbols", "Symbols", [
                ("Hazard Polygon", AnnotationSubtype.Polygon, "Safety", "#F4511E", "#33F4511E", ""),
                ("Text Label", AnnotationSubtype.TextBox, "Label", "#37474F", "#FFFFFF", "NOTE")
            ])
        };

        for (var i = 0; i < defaults.Length; i++)
        {
            var (name, cat, presets) = defaults[i];
            var set = new ToolSetModel { Name = name, Category = cat, SortOrder = i };
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO ToolSets (Id, Name, Category, SortOrder) VALUES ($id, $name, $cat, $ord)";
            cmd.Parameters.AddWithValue("$id", set.Id);
            cmd.Parameters.AddWithValue("$name", set.Name);
            cmd.Parameters.AddWithValue("$cat", set.Category);
            cmd.Parameters.AddWithValue("$ord", set.SortOrder);
            await cmd.ExecuteNonQueryAsync(ct);

            for (var j = 0; j < presets.Length; j++)
            {
                var p = presets[j];
                await InsertPresetAsync(conn, new ToolChestPresetModel
                {
                    ToolSetId = set.Id,
                    Name = p.PName,
                    Subtype = p.Sub,
                    Subject = p.Subj,
                    DefaultContents = p.Text,
                    SortOrder = j,
                    Style = new AnnotationStyle
                    {
                        StrokeColorHex = p.Stroke,
                        FillColorHex = p.Fill,
                        Opacity = p.Sub == AnnotationSubtype.Highlight ? 0.45 : 1.0,
                        EndEnding = p.Sub == AnnotationSubtype.Arrow ? LineEndingKind.ClosedArrow : LineEndingKind.None
                    }
                }, ct);
            }
        }
    }

    private static async Task InsertPresetAsync(SqliteConnection conn, ToolChestPresetModel preset, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ToolPresets (Id, ToolSetId, Name, Subtype, Subject, StyleJson, DefaultContents, SortOrder)
            VALUES ($id, $sid, $name, $sub, $subj, $style, $contents, $ord)
            """;
        cmd.Parameters.AddWithValue("$id", preset.Id);
        cmd.Parameters.AddWithValue("$sid", preset.ToolSetId);
        cmd.Parameters.AddWithValue("$name", preset.Name);
        cmd.Parameters.AddWithValue("$sub", preset.Subtype.ToString());
        cmd.Parameters.AddWithValue("$subj", preset.Subject);
        cmd.Parameters.AddWithValue("$style", JsonSerializer.Serialize(preset.Style));
        cmd.Parameters.AddWithValue("$contents", preset.DefaultContents);
        cmd.Parameters.AddWithValue("$ord", preset.SortOrder);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
