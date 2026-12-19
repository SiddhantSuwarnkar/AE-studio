# AEC PDF Studio

AEC PDF Studio is a Windows .NET 10 WPF PDF and AEC review application using PDFium, PDFsharp and SkiaSharp.

## Features

Verified by repository source/tests:

- PDFium PDF opening and rendering.
- Annotation creation/editing/persistence paths.
- OCG/layer models and persistence.
- Markups List, filters, grouping and canvas synchronization source.
- Measurement annotations/calibration source.
- SQLite Tool Chest.
- Core PDF bookmark/page operations.
- PDF save/export-related infrastructure.

Manual UI and exact external-viewer parity require separate validation.

## Technology

- C# / .NET 10
- WPF / CommunityToolkit.Mvvm
- PDFium
- PDFsharp
- SkiaSharp
- SQLite
- Serilog
- xUnit / Shouldly

## Build

```powershell
cd "C:\New Architect\Application"
dotnet build ".\AecPdfStudio.slnx" -c Release
dotnet test ".\AecPdfStudio.slnx" -c Release
```

## Run

```powershell
dotnet run --project ".\src\AecPdfStudio.Desktop\AecPdfStudio.Desktop.csproj"
```

## Self-contained publish

```powershell
dotnet publish ".\src\AecPdfStudio.Desktop\AecPdfStudio.Desktop.csproj" `
  -c Release -r win-x64 --self-contained true `
  -o ".\publish\Phase7-win-x64"
```

The Phase 7 publish is at `C:\New Architect\Application\publish\Phase7-win-x64`.

## Known limitations

See [KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md). PDFsharp rewrites PDFs, signatures/certifications may invalidate after edits, PDFium annotation OCG behavior has limitations, and external-viewer/Revu parity is not guaranteed.
