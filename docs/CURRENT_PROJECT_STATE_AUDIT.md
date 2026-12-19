# AEC PDF Studio — Current Project State Audit

Audit date: 2026-12-18

This audit is based on source inspection, solution build/test execution and an application smoke start with `C:\Users\Admin\Downloads\Floor_Plan.pdf`. No source code was modified.

## Status key

- **WORKING**: source and tests/runtime evidence support the feature.
- **PARTIALLY WORKING**: meaningful implementation exists but evidence or behavior remains incomplete.
- **UI ONLY**: controls/panel exist, but complete runtime or persistence behavior is not established.
- **BROKEN**: source/runtime evidence indicates a defect or nonfunctional path.
- **NOT IMPLEMENTED**: no substantive implementation found.

## Build and test baseline

- `dotnet build AecPdfStudio.slnx --nologo`: succeeded, 0 errors.
- `dotnet test AecPdfStudio.slnx --no-build --nologo`: 54 passed, 0 failed, 0 skipped.
- Warnings: NU1902/NU1903 for `System.Security.Cryptography.Pkcs 8.0.1`.
- Application smoke start: process exited with code 0 after the console host invocation. The application log recorded startup and opening `Floor_Plan.pdf` with 45 annotations and 5 layers.
- No automated WPF application-level UI test project or desktop automation harness was found. Unit/integration tests do not establish visual or pointer-interaction runtime behavior.
- The repository currently has source changes and staged generated-artifact removals; generated build outputs should not be used as audit evidence.

## 1. PDF preview and rendering

### Architecture

- PDFium P/Invoke/session: [PdfiumEngineService.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/Pdfium/PdfiumEngineService.cs), [PdfiumNative.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/Pdfium/PdfiumNative.cs).
- PDFium session contract: [IPdfEngineService.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/Services/IPdfEngineService.cs).
- Page/tab state: [DocumentTabViewModel.cs](/C:/New%20Architect/Application/src/AecPdfStudio.ViewModels/DocumentTabViewModel.cs), [WorkspaceCanvasControl.xaml.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Controls/WorkspaceCanvasControl.xaml.cs), [WorkspaceCanvasControl.xaml](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Controls/WorkspaceCanvasControl.xaml).
- Interactive overlay: [PageOverlayCanvas.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Controls/PageOverlayCanvas.cs), [SkiaAnnotationRenderer.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Rendering/SkiaAnnotationRenderer.cs).
- Native appearance/persistence: [PdfSharpPersistenceService.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/PdfSharp/PdfSharpPersistenceService.cs).

The architecture remains a hybrid: PDFium owns document/page bitmap/native annotation rendering and PDFium native `/AP` behavior; SkiaSharp draws the interactive overlay and draws annotations only when no valid native `/AP` is in use or when a markup needs an overlay drawing.

### Implemented

- Document open, page dimensions, bitmap rendering, zoom/rotation/pan, page navigation and PDFium annotation rendering flags.
- Native `/AP` preservation and appearance-dirty suppression for imported annotations.
- `/AP` transparency/extgstate/Multiply-related parsing and tests.
- Cloud/callout/arrowheads/multiline and resize-related rendering code/tests.
- Thumbnail/page and text-search paths.

### Status

| Feature | Status | Evidence/qualification |
|---|---|---|
| PDF opening/rendering | WORKING | PDFium tests and smoke log. |
| Page navigation/zoom/rotation/pan | WORKING | Source + ViewModel tests; not a complete visual harness. |
| Native PDF annotation rendering | PARTIALLY WORKING | Fidelity code/tests exist; exact cross-PDF/AP parity is not established. |
| Native `/AP` preservation | WORKING | Persistence/fidelity tests. |
| Skia overlay | WORKING | Source and coordinate/edit tests; visual/performance runtime not fully harnessed. |
| `/AP`-native + Skia hybrid | PARTIALLY WORKING | Source explicitly suppresses duplicate Skia drawing for unmodified native `/AP`; complex AP viewers remain PDF-dependent. |
| Large PDF/tile/performance behavior | NOT IMPLEMENTED | No tiled/virtualized PDFium worker or established performance test found. |

### Persistence and bugs

- Native `/AP` is preserved for unmodified annotations, with appearance dirty/suppression handling.
- The main known limitation is PDFium/AP fidelity varies by PDF feature and platform/native behavior; tests are not a substitute for pixel/visual QA.
- No application-level visual regression harness was found.

### Tests

- PDFium and rendering: [PdfiumEngineServiceTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/PdfiumEngineServiceTests.cs), [Milestone3ARenderingFidelityTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/Milestone3ARenderingFidelityTests.cs), persistence integration tests.
- Missing: automated visual snapshots, DPI/high-DPI, tiled performance, many PDF/AP variants and real WPF interaction.

## 2. Annotation creation, editing and persistence

### Architecture

- Data models: [AnnotationModels.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/Models/AnnotationModels.cs).
- Editing/commands/undo: [UndoRedoManager.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/Annotations/UndoRedoManager.cs), [DocumentTabViewModel.cs](/C:/New%20Architect/Application/src/AecPdfStudio.ViewModels/DocumentTabViewModel.cs).
- Main tool command surface: [MainViewModel.cs](/C:/New%20Architect/Application/src/AecPdfStudio.ViewModels/MainViewModel.cs).
- Canvas interaction: [PageOverlayCanvas.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Controls/PageOverlayCanvas.cs).
- Persistence: [PdfSharpPersistenceService.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/PdfSharp/PdfSharpPersistenceService.cs).

### Implemented

- 21 annotation subtype enum and many creation/editing paths.
- Selection/multi-selection, move/resize/rotate, copy/paste, delete, group/ungroup, undo/redo and properties in source.
- PDFsharp load/save for standard and application annotations, appearances, replies/popups, OCG assignment and many geometry fields.
- Relationship data was recently added separately (`AnnotationRelationshipModel`, raw records retained).

### Status

| Feature | Status | Evidence/qualification |
|---|---|---|
| Annotation creation tools | PARTIALLY WORKING | Broad source/test coverage; exact pointer/WPF runtime not UI-automated. |
| Move/resize/rotate | PARTIALLY WORKING | Unit/coordinate tests and canvas source; drag runtime/hit-test edge cases unverified. |
| Copy/paste/group/undo/redo | PARTIALLY WORKING | Source/tests exist; full UI runtime not automated. |
| Properties and inline editing | PARTIALLY WORKING | Source and Markups tests; WPF control/runtime edge cases remain. |
| Unsupported annotation preservation | PARTIALLY WORKING | Preservation tests exist; exact arbitrary subtype coverage uncertain. |
| Save/reopen | WORKING | Multiple persistence integration tests and round-trip suite. |
| Replies/popups/references | PARTIALLY WORKING | Dedicated tests/source exist; PDF variants remain incompletely covered. |
| Relationship direction | PARTIALLY WORKING | Targeted synthetic tests, but Bluebeam PDF relationship semantics need broader PDF fixtures/live validation. |

### Persistence/save-reopen

- Dedicated round-trip, 21 subtype, OCG, original date, reply/popup, image, quadpoints and repeated open/save tests exist.
- [Milestone3DRelationshipMetadataTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/Milestone3DRelationshipMetadataTests.cs) adds relationship/array/date/type fixtures.
- Save/reopen should remain the baseline; exact unsupported object preservation needs broader PDF corpus tests.

### Missing coverage

- Real pointer drag/resize/rotate UI automation.
- Mixed reply/group semantics across arbitrary PDFs.
- Corrupt/unsupported dictionaries and malformed references.
- Appearance persistence under every 21 subtype and complex `/AP`.

## 3. PDF layers and OCG

### Architecture

- OCG models: [LayerAndToolChestModels.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/Models/LayerAndToolChestModels.cs).
- Layer extraction/persistence: [PdfSharpPersistenceService.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/PdfSharp/PdfSharpPersistenceService.cs).
- PDFium OCG visibility/native hidden annotation handling: [PdfiumEngineService.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/Pdfium/PdfiumEngineService.cs).
- Lock/visibility orchestration: [DocumentTabViewModel.cs](/C:/New%20Architect/Application/src/AecPdfStudio.ViewModels/DocumentTabViewModel.cs).
- Layers UI: [LayersPanelControl.xaml](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Controls/LayersPanelControl.xaml).

### Implemented

- `/OCProperties`, OCG extraction, `/ON`/`/OFF`, `/Locked`, print/export usage and persistence source.
- PDFium page-content and annotation hidden-state handling.
- Separate layer visibility and lock model properties.
- Lock propagation to annotation effective-lock state.
- Print/export filtering and active markup layer behavior.

### Status

| Feature | Status | Evidence/qualification |
|---|---|---|
| OCG extraction | WORKING | Persistence/layer tests and floor-plan 5-layer smoke log. |
| Screen visibility | PARTIALLY WORKING | Dedicated PDFium tests; PDFium `/Annot /OC` limitations are handled by hidden-state synchronization. |
| Lock persists/blocks editing | WORKING | Source/tests for lock edit blocking. |
| Lock separate from visibility | WORKING | Source properties remain separate. |
| Revu-compatible lock semantics | PARTIALLY WORKING | Not live-verified in this session; source behavior may differ. |
| Print/export permissions | PARTIALLY WORKING | Source/export tests, print-specific runtime remains less complete. |
| Layer create/rename/delete/assign | PARTIALLY WORKING | UI/commands/source exist; arbitrary PDF/reopen edge cases need runtime and tests. |
| Save/reopen OCG | WORKING | Persistence/layer integration tests. |

### Known bugs/incomplete areas

- Upstream PDFium behavior for annotation `/OC` required application-side hidden-state synchronization.
- Hidden/locked/layer-assignment combinations need live arbitrary-PDF and WPF verification.
- Revu lock/visibility and rename/default-state behavior has not been live-verified.
- Actual print service/runtime should not be inferred from export-only tests.

## 4. Revu-compatible Markups List

### Architecture

- ViewModel/filter/group pipeline: [MarkupsListViewModel.cs](/C:/New%20Architect/Application/src/AecPdfStudio.ViewModels/MarkupsListViewModel.cs).
- Markups XAML/data grid: [BottomMarkupsPanelControl.xaml](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Controls/BottomMarkupsPanelControl.xaml).
- Dynamic columns: [BottomMarkupsPanelControl.xaml.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Desktop/Controls/BottomMarkupsPanelControl.xaml.cs).
- Presentation model: [AnnotationItemViewModel.cs](/C:/New%20Architect/Application/src/AecPdfStudio.ViewModels/AnnotationItemViewModel.cs).
- PDF metadata: [PdfSharpPersistenceService.cs](/C:/New%20Architect/Application/src/AecPdfStudio.Core/PdfSharp/PdfSharpPersistenceService.cs).

### Implemented

- Subject/default grouping, filters, search, sort/order/group options and bidirectional canvas/list selection source.
- Dynamic custom column names and annotation custom values.
- `/BSIColumnData` positional preservation added in the targeted milestone.
- Derived relationship model separate from raw annotation records.
- Creation/modification date properties and improved PDF date parsing.
- Type glyph/icon approximation and Layer visibility/lock glyphs.

### Status

| Feature | Status | Evidence/qualification |
|---|---|---|
| Markups List population | WORKING | 45-row Floor_Plan tests/source and smoke log. |
| Subject grouping/count | PARTIALLY WORKING | Raw `/Subj` grouping works; Revu Bluebeam nested presentation not implemented/verified. |
| Search/filter/sort | PARTIALLY WORKING | Source/tests; WPF collection-view edge cases need UI/runtime. |
| Canvas/list synchronization | PARTIALLY WORKING | Source/tests; visual scroll/selection runtime not fully automated. |
| Inline editing | PARTIALLY WORKING | Source/tests; lock/beginning-edit runtime needs UI verification. |
| Custom columns | PARTIALLY WORKING | Named `/AppExt`/dictionary and model keys exist; `/BSIAnnotColumns` and `/BSIColumnData` positional metadata need schema validation. |
| Dates | PARTIALLY WORKING | Independent fields/timezone-aware parser; exact Revu date source/format remains unverified. |
| Annotation type icons | UI ONLY/PARTIAL | Enum/text glyph UI exists; not established Revu icon fidelity. |
| Layer column | UI ONLY/PARTIAL | Glyph/name presentation exists; exact Revu indicator semantics unverified. |
| Export CSV/PDF summary | PARTIALLY WORKING | Source/tests; layer/metadata/custom-column real output should be visually verified. |

### Previous fixes check

- Native `/AP` preservation: **present**.
- Layer visibility: **present** and PDFium-specific hidden state handling.
- Missing/lock checkboxes: source and dark theme exist; runtime visual confirmation absent.
- Markups empty-list and Subject grouping fixes: source/test fixes are present.
- Custom-column hardcoded 3C defaults: current source [MarkupsListViewModel.cs](/C:/New%20Architect/Application/src/AecPdfStudio.ViewModels/MarkupsListViewModel.cs) is not initialized with Discipline/CostCode; dynamic/extracted names are used.
- Metadata 17 milestone: relationship/positional array/date/type changes are present.

## Tests inventory

Key suites:

- [Milestone3ARenderingFidelityTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/Milestone3ARenderingFidelityTests.cs)
- [Milestone3BTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/Milestone3BTests.cs)
- [Milestone3CMetadataTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/Milestone3CMetadataTests.cs)
- [Milestone3DRelationshipMetadataTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/Milestone3DRelationshipMetadataTests.cs)
- [PhaseBLayerTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/PhaseBLayerTests.cs)
- [PdfPersistenceAndEngineIntegrationTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/PdfPersistenceAndEngineIntegrationTests.cs)
- [PdfiumEngineServiceTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/PdfiumEngineServiceTests.cs)
- [AnnotationAndCoordinateTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/AnnotationAndCoordinateTests.cs)
- [MainViewModelTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/MainViewModelTests.cs)
- [DocumentServiceTests.cs](/C:/New%20Architect/Application/tests/AecPdfStudio.Tests/DocumentServiceTests.cs)

Missing test coverage:

- WPF UI automation and visual snapshots.
- Live installed-Revu comparison.
- PDF/AP and custom metadata corpus beyond fixtures.
- Layer print/lock/rename/default-state runtime matrix.
- Pointer hit-testing/drag/resize/rotation E2E.
- Close/save/reopen from the actual desktop shell, not only service tests.

## Prioritized roadmap

### P0 — correct baseline/runtime evidence

1. Establish desktop smoke/UI harness (headless where possible; approved local desktop automation where necessary).
2. Verify save/close/reopen and Markups List/Layer behavior in the real WPF shell.
3. Resolve build/runtime lock on `AecPdfStudio.Desktop`; ensure normal builds while app is running.

### P1 — accurate preview

1. Add visual pixel/AP regression corpus and native-vs-Skia comparison.
2. Add DPI/performance/large-PDF and tile or scheduling strategy if current redraw behavior fails thresholds.
3. Audit PDFium native annotation hiding and OCG behavior across arbitrary PDFs.

### P2 — annotations/persistence

1. Complete pointer E2E for create/edit/resize/rotate and save/reopen.
2. Expand malformed/unsupported PDF and reply/group fixtures.
3. Validate relationship direction and persistence across save/reopen.

### P3 — OCG/layers

1. Create live arbitrary-PDF layer matrix for visibility/lock/print/export/rename/assign.
2. Decide Revu-compatible lock semantics only after live verification.
3. Remove any source/UI states that imply lock forces visibility.

### P4 — Revu-compatible Markups List

1. Complete-list and scroll/collapse/filters comparison in AEC and Revu.
2. Implement only verified Bluebeam nested Subject presentation; do not automatically fold Cloud+.
3. Resolve custom-column schema from actual PDF metadata; do not invent names.
4. Verify date source/format/timezone and exact type/layer iconography live.
