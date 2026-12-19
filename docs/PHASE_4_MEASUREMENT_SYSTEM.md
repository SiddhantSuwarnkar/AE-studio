# Phase 4 — Measurement System

## Scope

Phase 4 adds Distance, Perimeter, Area and Count measurements to the existing annotation architecture. It does not replace PDFium, SkiaSharp, PDFsharp or the Markups List.

## Implemented source

- `AnnotationSubtype.Distance`, `Perimeter`, `Area`, and `Count`.
- `PageMeasurementCalibration`, `MeasurementUnit`, and measurement fields on `AnnotationModel`.
- `MeasurementCalculator` for PDF-coordinate distance, perimeter/closed area and calibration conversion.
- Page calibration data propagated through document review/load/save data.
- PDF catalog `/AECPageMeasurementCalibrations` read/write.
- Measurement annotation `/SubtypeEx` and geometry persistence.
- Measurements panel buttons for the four tools and page calibration inputs.
- SkiaSharp overlay rendering for measurement lines and count markers.
- Markups List type-name mappings for measurement subtypes.
- Existing undo/redo architecture remains the mutation mechanism.

## Files changed

- `src/AecPdfStudio.Core/Models/AnnotationModels.cs`
- `src/AecPdfStudio.Core/Annotations/MeasurementCalculator.cs`
- `src/AecPdfStudio.Core/Models/DocumentTabModel.cs`
- `src/AecPdfStudio.Core/Services/IPdfPersistenceService.cs`
- `src/AecPdfStudio.Core/Services/IDocumentService.cs`
- `src/AecPdfStudio.Core/Services/DocumentService.cs`
- `src/AecPdfStudio.Core/PdfSharp/PdfSharpPersistenceService.cs`
- `src/AecPdfStudio.ViewModels/DocumentTabViewModel.cs`
- `src/AecPdfStudio.ViewModels/MainViewModel.cs`
- `src/AecPdfStudio.ViewModels/AnnotationItemViewModel.cs`
- `src/AecPdfStudio.Desktop/Controls/SidePanelHostControl.xaml`
- `src/AecPdfStudio.Desktop/Controls/PageOverlayCanvas.cs`
- `src/AecPdfStudio.Desktop/Rendering/SkiaAnnotationRenderer.cs`
- `tests/AecPdfStudio.Tests/Phase4MeasurementTests.cs`
- Legacy All21 subtype test filters in `AnnotationAndCoordinateTests.cs` and `PdfPersistenceAndEngineIntegrationTests.cs`.

## Validation

Fresh build:

- 0 errors.
- 16 warnings in the latest capture: 6 NU1902/NU1903 package advisories, 2 existing Milestone 3D nullable warnings, and 8 SkiaSharp obsolete-API warnings from measurement labels.

Fresh test run:

- 88 passed.
- 0 failed.
- 0 skipped.

## Tests added

`Phase4MeasurementTests` covers:

- PDF-coordinate distance/perimeter/area math.
- Calibration unit conversion and formatting.
- Rotation/zoom independence at the calculation layer.
- Large-format calibration scaling.
- Measurement and page calibration save/reopen.
- Count and undo/redo model behavior.
- Markups List type-name integration.

## Manual UI validation

Not verified. No WPF desktop interaction or visual capture was used to validate:

- Measurement panel layout.
- Calibration inputs.
- Canvas placement workflows.
- Measurement value label rendering.
- 1920x1080 or 1280x760 layouts.
- Save/reopen from the desktop shell.

## Limitations

- A two-point canvas calibration workflow is implemented, but actual WPF interaction is not manually verified.
- Canvas workflows are basic: Distance completes at two points; Perimeter/Area finish with right/double-click; Count finishes with right-click.
- Unit suffixes are generic and area formatting is limited.
- Measurement labels use SkiaSharp text APIs that currently trigger obsolete-API warnings.
- Live PDF rotation/zoom UI behavior was not manually verified.
- Save/reopen persistence is covered for measurement geometry/calibration in tests, but actual desktop-shell save/reopen needs UI/runtime verification.
