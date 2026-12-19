# Phase 6 — Document Management and PDF Workflows

## Implemented

- Core PDF document-management service for bookmarks, nested bookmark round-trip, page insert/delete/reorder/rotate/duplicate/extract, merge and split.
- PDFsharp-based structural page operations and PDF outline read/write.
- Core models for bookmark hierarchy and page operation results.
- Dependency injection registration for `IPdfDocumentManagementService`.

## Existing functionality reused

- PDFsharp document/page infrastructure.
- Existing PDFium/PDFsharp rendering and persistence architecture.
- Existing document tabs/page navigation and thumbnails.
- Existing OCG/layer persistence remains separate and unchanged.

## Tests

Added `Phase6DocumentManagementTests` covering:

- Extract, merge, split and delete page counts.
- Rotate/reorder/duplicate page state.
- Nested bookmark persistence.
- Page insertion.

## Validation

- Build: succeeded, 0 errors.
- Tests: 92 passed, 0 failed, 0 skipped.
- Warnings: 18 in the captured build, including NU1902/NU1903 advisories, existing nullable warnings, PDFsharp obsolete test XUnit assignments and SkiaSharp obsolete text API warnings.

## Known limitations

- No complete WPF document-management UI was added; core operations are not surfaced through a full page-management/bookmark-management panel.
- Page duplicate implementation is PDFsharp-dependent and annotations/content preservation should be considered not guaranteed until broader fixtures validate it.
- Insert/merge/extract add imported PDF pages through PDFsharp and may not preserve all unknown objects, forms, signatures or external references.
- Bookmarks read/write support is limited to PDF outlines with page destinations; unsupported destinations should be handled conservatively.
- Existing WPF placeholder bookmarks panel and planned document management UI remain incomplete.
- Digital signatures and byte-range certifications are not preserved by document rewrites.
- Annotation preservation during destructive page operations is not guaranteed by this core-only implementation.
