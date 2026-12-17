# MILESTONE 2 COMPLETION REPORT: Annotation and Professional Review Engine

**Project:** AEC PDF Studio  
**Target Platform:** Windows 10/11, .NET 10, WPF, C#  
**Solution:** `C:\New Architect\Application\AecPdfStudio.slnx`

---

## 1. Implemented Features

### A. Interactive Annotation Engine (21 Subtypes)
Implemented in `SkiaAnnotationRenderer`, `PageOverlayCanvas`, `PdfCoordinateTransform`, `UndoRedoManager`, and `DocumentTabViewModel`:
- **Text & Notes:** `TextBox`, `Typewriter`, `Note`, `Callout`
- **Text Review & Ink:** `Highlight`, `Underline`, `Strikeout`, `Squiggly`, `Pen` (freehand ink), `Eraser`
- **Shapes & Stamps:** `Line`, `Arrow`, `Arc`, `Polyline`, `Rectangle`, `Ellipse`, `Polygon`, `Cloud`, `CloudPlus`, `Image`, `Stamp`
- **Manipulation & Lifecycle:** Single selection, Ctrl-click multi-selection, drag move, 8-handle resize, rotation handle, Copy (`Ctrl+C`), Paste (`Ctrl+V`), Paste in Place (`Ctrl+Shift+V`), Delete (`Del`), Group (`Ctrl+G`), Ungroup (`Ctrl+Shift+G`), Lock/Unlock, PDFium-backed Flatten All Markups (`Document > Flatten All Markups...`), and per-document Undo/Redo (`Ctrl+Z` / `Ctrl+Y`).
- **Coordinate System:** `PdfCoordinateTransform` converts between bottom-left PDF points and top-left screen pixels across zoom levels and 0°/90°/180°/270° page rotations.

### B. Dynamic Properties Toolbar & Properties Panel
- **Dynamic Properties Toolbar (`MainWindow.xaml`):** Switches dynamically based on the active tool or selected markup (`IsTextToolbarVisible` for TextBox/Typewriter/Note/Callout/TextMarkups; `IsShapeToolbarVisible` for shapes, lines, clouds, and ink), exposing Font Family, Font Size, Bold, Italic, Underline, Text Color, Stroke Color, Fill Color, Line Width, Line Style, Line Endings, and Opacity.
- **Properties Panel (`PropertiesPanelControl.xaml`):** Displays and edits the selected markup's Type, Subject, Author, Status, Layer assignment, Lock state, Comments/Text, Appearance, and Save to Tool Chest, alongside Document Information.
- **Right-Side Vertical Toolbars (`MainWindow.xaml`):** Dedicated vertical `TEXT` and `DRAW` toolbars using Segoe Fluent Icons for all 21 annotation subtypes.

### C. Genuine ISO 32000 PDF Persistence
Implemented in `PdfSharpPersistenceService` (`IPdfPersistenceService`):
- Reads and writes genuine PDF `/Annots` dictionaries with `/AP` (`/N`) Form XObject appearance streams so markups render in external PDF viewers as well as AEC PDF Studio.
- Preserves existing PDF pages, vector/text content, and metadata via atomic temp-file save (`File.Move(..., overwrite: true)`).
- Stores application-specific extended metadata (such as `CloudPlus`, `Squiggly`, `Arc`, `GroupId`, `RotationDegrees`, `Space`, and custom columns) in `/AppExt` alongside standard `/Annots` properties.
- Extracts pre-existing standard PDF annotations (`/Text`, `/FreeText`, `/Highlight`, `/Underline`, `/StrikeOut`, `/Squiggly`, `/Ink`, `/Line`, `/Square`, `/Circle`, `/Polygon`, `/PolyLine`, `/Stamp`) from imported PDFs without requiring `/AppExt`.

### D. Bidirectional Markups List
Implemented in `MarkupsListViewModel` and `BottomMarkupsPanelControl.xaml`:
- **Columns:** Subject, Page Label, Comments (editable), Author (editable), Date, Status (editable ComboBox), Color swatch, Layer, Space (editable), and Custom summary, plus dynamic column visibility toggling and `+ Custom Col`.
- **Synchronization & Navigation:** Automatically populated on document open, synchronized on annotation add/edit/delete, and clicking a row selects and navigates to the markup's page.
- **Filtering, Grouping & Export:** Live search, Status filter, Group By (`None`, `Subject`, `Author`, `Status`, `Layer`, `Page`), context menu (`Zoom to Markup`, `Copy`, `Delete`, `Group`, `Ungroup`, `Lock / Unlock`, `Save to Tool Chest`), CSV export (`ExportMarkupsCsvAsync`), and PDF Markup Summary report export (`ExportMarkupSummaryPdfAsync`).

### E. Real PDF Layers (Optional Content Groups)
Implemented in `LayersPanelControl.xaml`, `LayerItemViewModel`, and `PdfSharpPersistenceService`:
- Reads and writes ISO 32000 `/OCProperties` (`/OCGs`, `/D` `/ON` & `/OFF`, `/Usage` `/Print` & `/Export`) and per-annotation `/OC` layer references.
- Supports creating, renaming, deleting, assigning markups to layers, and toggling Visibility, Lock, Print, and Export flags.

### F. SQLite-Backed Tool Chest
Implemented in `SqliteToolChestService` (`IToolChestService`), `ToolChestViewModel`, and `ToolChestPanelControl.xaml`:
- Seeds all 8 default tool sets on first launch: `My Tools`, `Recents`, `Architect Review`, `Contractor Review`, `Engineer Review`, `General Measurements`, `Design Symbols`, `Construction Symbols`.
- Supports creating, renaming, and deleting tool sets, saving selected markups as presets, searching presets, toggling Drawing Mode vs Properties Mode, click-to-activate, and drag-and-drop onto the PDF page canvas.

### G. Format Painter & Native PDF Text Search
- **Format Painter:** Copies `AnnotationStyle` from a selected markup to the next clicked unlocked markup (`ToggleFormatPainterCommand` + `HandleCanvasClickForFormatPainter`).
- **Native Search:** `PdfiumEngineService.SearchTextAsync` (`FPDFText_*` APIs) with `SearchPanelControl.xaml` (`Ctrl+F`) supporting Match Case and click-to-navigate to hit pages.

---

## 2. Files Created and Modified

### Created
- `src/AecPdfStudio.Core/Models/AnnotationModels.cs`
- `src/AecPdfStudio.Core/Models/LayerAndToolChestModels.cs`
- `src/AecPdfStudio.Core/Annotations/PdfCoordinateTransform.cs`
- `src/AecPdfStudio.Core/Annotations/UndoRedoManager.cs`
- `src/AecPdfStudio.Core/Services/IPdfPersistenceService.cs`
- `src/AecPdfStudio.Core/Services/IToolChestService.cs`
- `src/AecPdfStudio.Core/PdfSharp/PdfSharpPersistenceService.cs`
- `src/AecPdfStudio.Core/Storage/SqliteToolChestService.cs`
- `src/AecPdfStudio.ViewModels/AnnotationItemViewModel.cs`
- `src/AecPdfStudio.ViewModels/LayerItemViewModel.cs`
- `src/AecPdfStudio.ViewModels/MarkupsListViewModel.cs`
- `src/AecPdfStudio.ViewModels/SearchPanelViewModel.cs`
- `src/AecPdfStudio.ViewModels/ToolChestViewModel.cs`
- `src/AecPdfStudio.Desktop/Rendering/SkiaAnnotationRenderer.cs`
- `src/AecPdfStudio.Desktop/Controls/PageOverlayCanvas.cs`
- `src/AecPdfStudio.Desktop/Controls/LayersPanelControl.xaml` & `.cs`
- `src/AecPdfStudio.Desktop/Controls/ToolChestPanelControl.xaml` & `.cs`
- `src/AecPdfStudio.Desktop/Controls/SearchPanelControl.xaml` & `.cs`
- `src/AecPdfStudio.Desktop/Services/TextInputDialog.xaml` & `.cs`
- `tests/AecPdfStudio.Tests/AnnotationAndCoordinateTests.cs`
- `tests/AecPdfStudio.Tests/PdfPersistenceAndEngineIntegrationTests.cs`

### Modified
- `src/AecPdfStudio.Core/AecPdfStudio.Core.csproj`
- `src/AecPdfStudio.Core/Models/WorkspacePanelKind.cs`
- `src/AecPdfStudio.Core/Models/DocumentTabModel.cs`
- `src/AecPdfStudio.Core/Pdfium/PdfiumNative.cs`
- `src/AecPdfStudio.Core/Pdfium/PdfiumEngineService.cs`
- `src/AecPdfStudio.Core/Services/IPdfEngineService.cs`
- `src/AecPdfStudio.Core/Services/IDocumentService.cs`
- `src/AecPdfStudio.Core/Services/DocumentService.cs`
- `src/AecPdfStudio.Core/Services/IUserInteractionServices.cs`
- `src/AecPdfStudio.ViewModels/PanelViewModels.cs`
- `src/AecPdfStudio.ViewModels/DocumentTabViewModel.cs`
- `src/AecPdfStudio.ViewModels/MainViewModel.cs`
- `src/AecPdfStudio.Desktop/AecPdfStudio.Desktop.csproj`
- `src/AecPdfStudio.Desktop/App.xaml.cs`
- `src/AecPdfStudio.Desktop/MainWindow.xaml` & `.cs`
- `src/AecPdfStudio.Desktop/Controls/WorkspaceCanvasControl.xaml`
- `src/AecPdfStudio.Desktop/Controls/BottomMarkupsPanelControl.xaml` & `.cs`
- `src/AecPdfStudio.Desktop/Controls/PropertiesPanelControl.xaml` & `.cs`
- `src/AecPdfStudio.Desktop/Controls/SidePanelHostControl.xaml`
- `src/AecPdfStudio.Desktop/Services/WpfUserInteractionServices.cs`
- `tests/AecPdfStudio.Tests/DocumentServiceTests.cs`
- `tests/AecPdfStudio.Tests/MainViewModelTests.cs`

---

## 3. PDF Library & Dependency Decisions

| Package | Version | License | Role & Decision Rationale |
|---|---|---|---|
| `bblanchon.PDFium.Win32` | `161.0.8206` | MIT / BSD-3-Clause | High-fidelity PDF rendering (`FPDF_RenderPageBitmap`), native text search (`FPDFText_*`), and annotation flattening (`FPDFPage_Flatten` + `FPDF_SaveAsCopy`). |
| `PDFsharp` | `6.2.4` | MIT | Chosen over `6.5.1` because PDFsharp `6.5.0+` switched to dual AGPL-3.0/Commercial licensing (`PdfSharpLicenseException`). `6.2.4` is the latest pure MIT release and provides full ISO 32000 `/Annots`, `/AP`, `/OCProperties`, and PDF Summary generation. |
| `SkiaSharp` | `3.119.0` | MIT | Interactive vector/ink annotation overlay rendered into WPF `WriteableBitmap` (chosen over `SkiaSharp.Views.WPF` to avoid `OpenTK` `NU1701` compatibility warnings). |
| `Microsoft.Data.Sqlite` | `11.0.1` | MIT | Local SQLite persistence for Tool Chest tool sets and presets. |

*Note on NuGet audit warnings:* `PDFsharp 6.2.4` transitively references `System.Security.Cryptography.Pkcs 8.0.1`, which emits `NU1902`/`NU1903` NuGet audit warnings during restore.

---

## 4. Build and Test Results

- **Build (`dotnet build Application\AecPdfStudio.slnx`):** 0 compilation errors across `Core`, `ViewModels`, `Desktop`, and `Tests`.
- **Automated Tests (`dotnet test Application\AecPdfStudio.slnx`):**
  - **Passed:** `27`, **Failed:** `0`, **Skipped:** `0`, **Total:** `27`.
  - Covers Stage 1/2 regression tests (`DocumentServiceTests`, `MainViewModelTests`) plus all 18 Milestone 2 test categories (`AnnotationAndCoordinateTests`, `PdfPersistenceAndEngineIntegrationTests`): coordinate transforms across 0°/90°/180°/270° and zoom, all 21 annotation subtypes, move/resize/rotate, undo/redo, grouping/ungrouping, copy/paste/paste-in-place, Dynamic Properties toolbar, Format Painter, Markups List sync/filter/group/CSV/PDF Summary export, OCG layer creation/visibility/print/export/persistence, 42"×30" engineering drawing, 5× repeated open/save/close cycles, PDFium text search, PDFium flattening, and SQLite Tool Chest persistence.
- **Desktop Launch Check:** `AecPdfStudio.Desktop.exe` launched cleanly (`MainWindowTitle=AEC PDF Studio`) with zero unhandled exceptions.

---

## 5. Features Not Implemented (Planned for Later Stages) & Known Limitations

- **Stage 4 (Measurement & AEC Tools):** `Measurements` panel and `[Measure: Stage 4]` toolbar button remain clearly marked placeholders.
- **Stage 5 (Advanced PDF):** `Compare Documents`, `OCR`, `Forms`, `Bookmarks` panel, and `File > Print` remain clearly marked placeholders.
- **PDF Interoperability Limitations:**
  - Standard PDF readers (including PDFium) render the generated `/AP` Form XObject appearance streams for all 21 subtypes.
  - Extended AEC properties not part of standard ISO 32000 dictionaries (`CloudPlus` callout linkage, `GroupId`, `Space`, custom columns, `RotationDegrees`) are stored in `/AppExt` and ignored gracefully by third-party viewers while remaining intact in AEC PDF Studio.
  - Visual testing in external desktop viewers (e.g., Adobe Acrobat / Microsoft Edge) was not automated; independent engine verification was performed via `bblanchon.PDFium.Win32` rendering saved `/Annots` + `/AP` streams and verifying non-blank rendered pixel output.

---

## 6. Git Commit Hashes

- `7d99ebf` — Stage 1: Application shell
- `1b9a263` — Stage 2: PDFium viewer & dark engineering UI
- `5824e44` — Milestone 2: Annotation and Professional Review Engine (`src/`, `tests/`, `.gitignore`)

---

## 7. Manual Testing Instructions

1. Run `dotnet run --project C:\New Architect\Application\src\AecPdfStudio.Desktop\AecPdfStudio.Desktop.csproj`.
2. Click **Open** (`Ctrl+O`) to open any single-page or multi-page PDF.
3. Select tools from the right-side **TEXT** and **DRAW** toolbars (e.g., `Rectangle`, `Cloud`, `Callout`, `TextBox`, `Highlight`, `Pen`) and place markups on the page. Observe the **Dynamic Properties Toolbar** switching between text and shape controls.
4. Select markups to move, resize (8 handles), rotate (top handle), edit properties in the right **Properties** panel, or copy style with **Format Painter**.
5. Inspect the bottom **Markups List** (`Search`, `Status`, `Group By`, inline `Comments`/`Status` editing, `Export CSV`, `PDF Summary`).
6. Open the **Layers** left panel to create layers, assign markups, and toggle Visibility/Lock/Print/Export.
7. Open the **Tool Chest** left panel to activate or drag-and-drop presets from the 8 seeded tool sets, or save a selected markup to `My Tools`.
8. Save (`Ctrl+S` or `Ctrl+Shift+S`), close the tab (`Ctrl+W`), and reopen the saved PDF to verify all annotations, appearance streams, and OCG layers persist.
