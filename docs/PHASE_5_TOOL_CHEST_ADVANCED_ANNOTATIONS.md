# Phase 5 — Tool Chest and Advanced Annotations

## Implemented

- Reused the existing SQLite-backed Tool Chest and existing Tool Set/preset data model.
- Added preset rename support through `IToolChestService`, `SqliteToolChestService`, and `ToolChestViewModel`.
- Added preset reset support to default subject, contents and style.
- Added Tool preset context-menu rename/reset/delete actions.
- Reused properties-panel style application and existing undo/redo style commands.
- Added undo-aware properties-panel text commit handling for Subject, Author and Comments/Contents.
- Added Status selection commit through the existing text undo command.
- Preserved existing canvas, Markups List, document-tab and PDF persistence architecture.

## Existing Tool Chest and property functionality reused

- `SqliteToolChestService`
- `ToolChestViewModel`
- `ToolChestPanelControl`
- `PropertiesPanelControl`
- `ToolChestPresetModel`
- `AnnotationStyle`
- `UpdateAnnotationStyleCommand`
- `UpdateAnnotationTextCommand`
- Existing preset activation and Properties Mode behavior in `MainViewModel`

## Source files changed

- `src/AecPdfStudio.Core/Services/IToolChestService.cs`
- `src/AecPdfStudio.Core/Storage/SqliteToolChestService.cs`
- `src/AecPdfStudio.ViewModels/ToolChestViewModel.cs`
- `src/AecPdfStudio.Desktop/Controls/ToolChestPanelControl.xaml`
- `src/AecPdfStudio.ViewModels/MainViewModel.cs`
- `src/AecPdfStudio.Desktop/Controls/PropertiesPanelControl.xaml`
- `src/AecPdfStudio.Desktop/Controls/PropertiesPanelControl.xaml.cs`
- `tests/AecPdfStudio.Tests/PdfPersistenceAndEngineIntegrationTests.cs`

## Tests

The existing Tool Chest SQLite integration test was strengthened to rename a preset and verify its renamed value persists across a new service instance and database reopen. Existing tests continue to cover Tool Set/preset persistence, style application and annotation save/reopen paths.

No test count was added in this pass; the full suite remains 88 passing tests.

## Build and test results

- Build: succeeded, 0 errors.
- Tests: 88 passed, 0 failed, 0 skipped.
- Warnings: 8 in the captured build:
  - 6 NU1902/NU1903 package advisories.
  - 2 existing nullable warnings in `Milestone3DRelationshipMetadataTests.cs`.

## Manual UI validation

Not verified. No WPF interaction or visual capture was used to validate Tool Chest context menus, properties-panel focus/lost-focus commits, reset behavior or runtime style/application behavior.

## Known limitations

- Preset rename/reset/delete UI depends on WPF context-menu/runtime binding verification.
- Properties-panel text commit uses WPF focus/lost-focus and binding timing that is not manually verified.
- Border style/line-ending controls are not complete as a comprehensive advanced-property editor.
- Advanced appearance/AP appearance consistency requires broader PDF/viewer validation.
- Tool presets store style and subject/contents, not document geometry.
- Measurement preset compatibility remains based on existing subtype/style activation and needs dedicated UI/runtime tests.
