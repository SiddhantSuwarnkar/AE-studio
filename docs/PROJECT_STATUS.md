# AEC PDF Studio — Project Status

Last updated: 2026-12-18

This document is the central project tracker for future development sessions. Read this file before starting work and update it after completing a phase or a validated milestone.

## Project overview

AEC PDF Studio is an independent Windows desktop PDF and AEC review application implemented in C#/.NET 10 WPF using MVVM. It is based on existing clean-room PDF and markup workflows, not proprietary Bluebeam source code.

## Technology stack

- C# and .NET 10
- WPF desktop UI
- CommunityToolkit.Mvvm
- PDFium, including `bblanchon.PDFium.Win32`
- PDFsharp
- SkiaSharp
- Microsoft.Data.Sqlite / SQLite
- Serilog
- xUnit and Shouldly

## Solution architecture

- `src/AecPdfStudio.Core`: models, PDFium/PDFsharp services, persistence, annotation commands and storage interfaces.
- `src/AecPdfStudio.ViewModels`: document, tools, panels and Markups List ViewModels.
- `src/AecPdfStudio.Desktop`: WPF application, controls, themes and SkiaSharp rendering.
- `tests/AecPdfStudio.Tests`: unit and integration tests.
- `AecPdfStudio.slnx`: solution entry point.

The existing hybrid PDF rendering architecture remains authoritative:

- PDFium renders PDF pages/native PDF annotations.
- SkiaSharp renders interactive overlays and fallbacks for application annotations.
- PDFsharp provides managed PDF annotation/layer persistence.

This architecture should not be replaced unless a demonstrated technical reason exists.

## Completed phases

### Foundation and PDF/OCG phases

Repository documentation and tests record completion of the PDF engine/UI, OGC/annotation persistence and annotation hardening milestones, including 2B rotated resizing work. Source and test suites should be used as the final validation record. Manual UI validation remains a separate, explicitly reported activity.

### Phase 3 — Markups List

Status: implemented in repository source and covered by focused automated tests. See [PHASE_3_MARKUPS_LIST.md](./PHASE_3_MARKUPS_LIST.md).

Actual fresh baseline at documentation time:

- Build: succeeded, 0 errors.
- Tests: 81 passed, 0 failed, 0 skipped.
- Fresh build warnings: 6 NU1902/NU1903 warnings for `System.Security.Cryptography.Pkcs 8.0.1`.
- The repository previously reported 8 warnings in project conversations; the exact fresh build captured for this tracker reported 6.
- Manual WPF UI validation: not verified.

## Current test baseline

Exact fresh result:

- 81 passed
- 0 failed
- 0 skipped

Automated validation includes PDFium, persistence, OCG, annotation and Markups List unit/integration coverage. It does not replace WPF UI automation or manual desktop validation.

## Known warnings and limitations

- `System.Security.Cryptography.Pkcs 8.0.1` has NU1902/NU1903 package advisories.
- No complete WPF UI automation harness was found.
- Manual 1920x1080 and 1280x760 validation is not verified.
- Exact Revu Markups List parity is not verified.
- Phase 3 inline edit runtime behavior needs WPF interaction verification.
- Multiple-row Markups List selection is not implemented.
- Column order/width/visibility persistence is not implemented.
- Bluebeam custom-column schema/naming remains limited when PDF definitions are unavailable.
- Desktop build/file-lock behavior can occur when the application is running.

## Phase 3 completion summary

Repository source and a focused test implement:

- Subject/Type/Page/Comments/Author/Date/Status/Color/Layer/Space table content.
- Existing dark-theme DataGrid and grouping.
- Type and Page filter choices.
- Existing text/status/subject/author/layer filters.
- Double-click Markup activation through the existing navigation event.
- Subject, Author, Comments and Status text edits routed through undo/redo.
- Existing canvas/list synchronization and document-tab attachment.
- Existing CSV/PDF Summary export controls/data path.

Not verified:

- Live WPF panel behavior and 1920x1080/1280x760 layout.
- Revu-equivalent icons, group presentation and exact Revu behavior.
- Runtime DataGrid edit-ending timing and double-click hit behavior.
- Exact save/reopen behavior for all newly edited text fields from the actual desktop shell.

## Remaining roadmap

1. Add a WPF UI/desktop validation harness or a documented manual test pass.
2. Add visual regression coverage for PDFium + Skia rendering.
3. Complete Markups List runtime verification and fix WPF-only edge cases.
4. Resolve or document remaining Revu Markups List differences from direct live comparison.
5. Add custom-column schema handling when supported PDF metadata exists.
6. Proceed to Phase 4 only after agreed Phase 3 UI/runtime acceptance.

## Next milestone

## Phase 4 — Measurement System

Status: implemented in repository source and covered by focused automated tests.

Fresh Phase 4 validation:

- Build: succeeded, 0 errors.
- Tests: 88 passed, 0 failed, 0 skipped.
- Fresh build warnings: 16 in the latest capture: 6 NU1902/NU1903 package advisories, 2 existing Milestone 3D nullable warnings, and 8 SkiaSharp obsolete-API warnings from measurement value labels.
- Manual WPF/UI and live measurement interaction: not verified.

## Phase 5 — Tool Chest and Advanced Annotations

Status: repository implementation expanded for preset rename/reset, properties-panel undo-aware text edits and existing Tool Chest/advanced property integration.

Fresh Phase 5 validation:

- Build: succeeded, 0 errors.
- Tests: 88 passed, 0 failed, 0 skipped.
- Build warnings: 8 in the captured build: 6 NU1902/NU1903 package advisories and 2 existing Milestone 3D nullable warnings.
- Manual WPF UI validation: not verified.

Next milestone:

**Phase 5 — determined by project owner after Phase 4 automated/UI validation.**

## Phase 6 — Document Management

Status: core PDF document-management operations implemented and tested; WPF document-management workflows remain incomplete.

Fresh Phase 6 validation:

- Build: succeeded, 0 errors.
- Tests: 92 passed, 0 failed, 0 skipped.
- Manual WPF UI validation: not verified.

## Phase 7 — Final Stabilization

Status: Release build/test and self-contained publish were performed; production readiness and clean-machine/manual UI validation remain incomplete.

- Release build: succeeded, 0 errors.
- Release tests: 92 passed, 0 failed, 0 skipped.
- Release build warnings: 24.
- Publish: `C:\New Architect\Application\publish\Phase7-win-x64`.
- Published executable launched on the development machine with `Floor_Plan.pdf`; clean-machine launch was not tested.
- No installer was created.

## Phase 8 — Bluebeam Feature Parity

Status: partial parity/UI-completion pass implemented; not complete.

- Markups List source implementation is present; exact Revu parity remains unverified.
- Tool Chest SQLite/preset source exists; graphical tile preview was improved.
- Measurement panel source/UI was expanded; recalculation and full Revu workflows remain incomplete.
- A bookmarks control was added and routed into the side-panel host.
- Debug build succeeded, 0 errors.
- Debug tests: 92 passed, 0 failed, 0 skipped.
- Release build: succeeded, 0 errors.
- Release tests: 92 passed, 0 failed, 0 skipped.
- Manual UI validation for this pass is not claimed.

## Tool Chest / Measurement validation correction

- SQLite Tool Chest default-group repair and measurement preset seeding were corrected.
- Independent X/Y measurement formulas were added.
- Debug build: succeeded, 0 errors.
- Debug tests: 93 passed, 0 failed, 0 skipped.
- Live desktop Tool Chest interaction was not verified because Computer Use is unavailable.
