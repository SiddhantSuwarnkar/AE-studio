# Phase 3 — Markups List

## Scope

Phase 3 extends the existing Markups List rather than replacing it. The phase uses the existing `MarkupsListViewModel`, bottom-panel WPF DataGrid, `AnnotationItemViewModel`, document-tab collection, undo/redo manager and export services.

## Features actually present in repository source

- Existing Markups List DataGrid in the bottom panel.
- Existing Subject grouping and expand/collapse controls.
- Existing search and Status/Subject/Author/Layer filter controls.
- Existing canvas/list selection synchronization and Markup activation/navigation.
- Existing CSV and PDF Summary export controls.
- Existing custom-column dynamic-column support.
- Dark-theme styling.
- Type and Page filter choices.
- Type and Page columns.
- Double-click Markup activation wired to the existing MarkupActivated/navigation pipeline.
- Subject, Author, Comments and Status text edits routed through `UpdateAnnotationTextCommand`.

The exact implementation should be read from source; no feature is counted solely because of an earlier completion response.

## Files modified for Phase 3

The repository diff for the Phase 3 implementation touches these source/test files:

- `src/AecPdfStudio.Core/Annotations/UndoRedoManager.cs`
- `src/AecPdfStudio.ViewModels/AnnotationItemViewModel.cs`
- `src/AecPdfStudio.ViewModels/MarkupsListViewModel.cs`
- `src/AecPdfStudio.Desktop/Controls/BottomMarkupsPanelControl.xaml`
- `src/AecPdfStudio.Desktop/Controls/BottomMarkupsPanelControl.xaml.cs`
- `tests/AecPdfStudio.Tests/Milestone3BTests.cs`

Some of these files contain changes from earlier milestones in the dirty working tree. The diff should not be treated as proof that every line is Phase 3 work.

## Architecture and components reused

- `DocumentTabViewModel.Annotations` remains the document-specific annotation collection.
- `AnnotationItemViewModel` remains the presentation wrapper.
- `MarkupsListViewModel.FilteredItems` remains the list/filter source.
- `BottomMarkupsPanelControl` continues to use `CollectionViewSource` grouping.
- `DocumentTabViewModel.UndoRedo` remains the undo/redo owner.
- `MainViewModel.MarkupsList.MarkupActivated` remains the navigation entry point.
- `WorkspaceCanvasControl.NavigateToMarkupRequested` remains the canvas scroll/navigation handler.
- Existing PDFsharp CSV/PDF Summary export implementations remain in use.
- PDFium, SkiaSharp and PDFsharp rendering/persistence architecture was not replaced.

## Phase 3 implementation details

### Columns and filters

The bottom-panel DataGrid now has separate Type and Page columns in the XAML source. The filter bar includes Type and Page choices backed by Markups List ViewModel collections.

Sorting remains provided by the WPF `DataGrid` and collection ordering/grouping paths. Exact runtime column sorting and layout are not manually verified.

### List/canvas synchronization

Existing row-selection, canvas-selection and Markup-activated navigation mechanisms remain in use. Double-click invokes `ActivateMarkup`, which raises the existing MarkupActivated event. The canvas/navigation handler remains `WorkspaceCanvasControl.OnNavigateToMarkupRequested`.

The repository source does not contain a complete WPF interaction test for every synchronization edge case.

### Text editing and undo/redo

`UpdateAnnotationTextCommand` supports Subject, Author, Contents and Status. The DataGrid code captures the original value, reads the committed editing element and calls `MarkupsListViewModel.CommitTextEdit`.

The implementation updates the existing `AnnotationModel`, executes through `DocumentTabViewModel.UndoRedo`, refreshes the Markups List and can participate in tab undo/redo. Exact runtime behavior of WPF `CellEditEnding`/binding timing is unverified.

### Deletion, creation and tab switching

- Existing document-tab annotation add/delete/undo/redo paths are reused.
- Existing Markups List collection-change and tab-attachment mechanisms are reused.
- No independent Markups annotation database was introduced.
- Automated/desktop shell behavior for every add/delete/tab-switch scenario is not fully proven.

### Export

Existing Export CSV/PDF Summary commands call the persistence service with `MarkupsListViewModel.GetExportableAnnotations()`, which derives export data from `FilteredItems`. Existing export integration tests are retained.

## Tests

### Focused Phase 3 test

`Milestone3BTests.Phase3MarkupsList_TypeAndPageFilters_TextEditUndoRedoAndActivation` was added to `Milestone3BTests.cs`.

It exercises:

- Type filter options and filtering.
- Page filter options and filtering.
- Text edit update.
- Undo restore.
- Redo restore.
- Markup activation.

### Existing Markups tests

Existing tests cover Markups List population, default Subject grouping, bidirectional sync, filtering and inline model updates. Exact WPF DataGrid behavior remains outside automated unit tests unless otherwise documented.

## Exact validation

Fresh repository run at documentation time:

- Command: `dotnet build "C:\New Architect\Application\AecPdfStudio.slnx" -c Debug --no-restore`
- Build result: succeeded.
- Errors: 0.
- Fresh warnings: 6.
- Warning types: NU1902/NU1903 for `System.Security.Cryptography.Pkcs 8.0.1`.

Test command:

- `dotnet test "C:\New Architect\Application\AecPdfStudio.slnx" -c Debug --no-build`

Test result:

- 81 passed
- 0 failed
- 0 skipped

The project conversation previously reported 80 baseline tests and 8 warnings, but the fresh repository capture reported 81 tests and 6 build warnings. This document records the fresh capture and does not claim that every previous environment/build invocation is identical.

## Manual UI validation

Not verified.

Repository logs/source were not treated as visual UI validation. No WPF UI automation or desktop interaction capability was used to verify:

- 1920x1080 and 1280x760 readability.
- Panel open/close behavior.
- Column clipping/wrapping.
- Sorting interaction.
- Filter interaction.
- Inline DataGrid edits.
- Double-click navigation.
- Canvas selection/list highlight.
- Multiple document tabs.
- Dark-theme visual consistency.

## Remaining limitations

- Multiple-row Markups List selection: not implemented; DataGrid remains single-selection.
- Column width/order/visibility persistence: not implemented.
- Exact Revu grouping, icons and list parity: unverified.
- Runtime WPF edit timing and DataGrid combo text capture: unverified.
- Real desktop save/reopen from edited Markups List text: not manually verified.
- Custom-column schemas remain limited when PDF definitions are absent.

## Known regression risks

- DataGrid `CellEditEnding` and WPF binding timing.
- Double-click activation with normal row-selection behavior.
- Undo/redo text synchronization and existing VM reuse.
- Collection refresh and tab-switch behavior.
- Header/column-count/custom-column synchronization.
- Building while the desktop application is running can lock binaries.
