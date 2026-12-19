# Known Limitations

- PDFsharp 6.2.4 rewrites PDFs rather than providing an equivalent full incremental-save path.
- Existing digital signatures and byte-range certifications cannot remain valid after document rewrites.
- PDFium has annotation-level OCG visibility limitations handled by application-side synchronization where implemented.
- External PDF viewer and Bluebeam Revu compatibility are not guaranteed.
- Revu-specific Markups List presentation and exact live behavior remain unverified.
- WPF UI/desktop interaction has not been fully automated or manually validated.
- Large-document performance and memory behavior require profiling.
- Document-management core operations exist without complete WPF page/bookmark management workflows.
- Clean-machine packaging validation and installer validation are not complete.
- Phase 7 release warnings include package advisories, nullable warnings, obsolete PDFsharp test API and obsolete SkiaSharp text APIs.
- Phase 8 Bluebeam parity is partial; Tool Chest previews, measurement recalculation, bookmark reorder/nested UI and panel runtime parity remain incomplete.
