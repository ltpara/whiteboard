# Whiteboard

A Windows classroom whiteboard editor built with C#, WPF, and .NET Framework 4.8. The interface uses an original visual theme and a lesson-preparation layout with a page rail, central canvas, toolbars, and a properties panel.

## Implemented

- Start at a local courseware home with recent documents, a searchable local library, card/list views, sorting, page counts, and new/open actions.
- Rename a courseware from its editor title bar or home card menu (updating the document title); editor renames support undo and redo. Create numbered copies with matching titles, or move a courseware to the Windows Recycle Bin after confirmation.
- Return from the editor to the home screen without closing the application; new documents default to the local library folder.
- Create, open, and save local `.wboard` documents.
- Store versioned document data in a ZIP package, with validation and replace-safe saves.
- Add, switch, duplicate, rename, and reorder pages by dragging their thumbnails; page changes support undo and redo.
- Rename pages and choose a page background from the properties panel; both actions support undo and redo.
- Draw freehand strokes with a mouse or stylus, erase strokes, and undo or redo both actions.
- Present pages in full-screen teaching mode with previous/next controls, touch-friendly page-thumbnail navigation, classroom ink tools, and keyboard shortcuts.
- Collapse either side panel to give the canvas more space; panel state is restored after leaving full-screen teaching mode.
- Collapse and restore the teaching toolbar. The visible toolbar reserves space below the page, and editor zoom controls return when teaching or preview ends.
- Choose the teaching pen color and width from touch-sized controls; the chosen style applies to new classroom strokes.
- Use a translucent yellow highlighter in teaching mode; its wide strokes are saved with the document and support undo and redo.
- Save a recovery snapshot in the background every 30 seconds; explicit Save updates the courseware file. Each editor session has an isolated recovery file and an exclusive lease, including when multiple app instances are running. Recover abandoned snapshots after an unexpected shutdown; legacy drafts remain supported.
- Reject edits that exceed page, object, ink, image or table limits while preserving undo/redo history. Editing uses a conservative page-size budget; saved packages also enforce their exact read limits.
- Reuse unchanged page thumbnails to reduce redraw work on large documents.
- Keep bounded local diagnostic logs for file operations, recovery, export, startup, and unhandled application errors in `%LOCALAPPDATA%\Whiteboard\Logs`; logs are not uploaded.
- Add text, rectangle, ellipse, line, and arrow objects; select, move, resize, and rotate them with direct canvas handles.
- Copy and paste selected objects using the editor buttons or Ctrl+C/Ctrl+V; pasted copies are offset and support undo/redo.
- Reorder selected objects one layer at a time or move them to the top or bottom layer, with undo and redo.
- Lock selected objects to prevent dragging, resizing, or rotation while keeping them selectable and editable in the properties panel.
- Use object and blank-canvas context menus for copy, paste, insert, page settings, lock, layer ordering, grouping, and delete actions.
- Ctrl-click objects to multi-select, or group objects for persistent group selection; move, copy, paste, and delete work on the selection as one undoable action.
- Align multi-selected objects by edges or centers, and distribute three or more objects evenly along either axis.
- Undo or redo each object move, resize, or rotation as one editing step.
- Insert basic tables and edit their cell content from the properties panel.
- Adjust shape fills, line and arrow colors and widths, and text/table colors and font sizes from the properties panel, with undo and redo.
- Set the page aspect ratio to widescreen, standard, or square; page dimensions persist in the document and support undo/redo. Content outside a smaller page is cropped from view and preserved for restoring the page size.
- Set a solid-color or embedded image background for each page; changing, replacing, or clearing the image supports undo and redo.
- Edit selected objects' X/Y position and width/height in the properties panel, with undo and redo.
- Insert PNG, JPEG, BMP, and GIF images; image bytes are embedded in the document package.
- Zoom the canvas, fit the page to the work area, and export the current page as a PNG image or all pages as one PDF.
- Pan the canvas with touch and pinch with two fingers to zoom; touch gestures on objects continue to select and move them.
- Preview the document in a read-only full-screen view; navigate with the toolbar or arrow keys and exit with Esc.
- Configure a page-specific pair-matching activity, preserve it with the document, and run it during teaching with shuffled answers, match feedback, and replay.
- Configure page-specific multiple-question, multiple-choice activities with two to four options, saved answers, immediate feedback, shuffled choices, score tracking, and replay.
- Insert editable mind maps with a center topic, four grouped branches, and arrow connectors.
- Insert grouped math subject tools for a labeled coordinate grid and an integer number line.
- Draw straight lines and directional arrows by dragging from their start to end points. Direction persists through save, copy, thumbnail rendering, and schema migration.
- Import `.pptx` slide decks into editable whiteboard pages, including supported text, common shapes, tables, and embedded PNG/JPEG/BMP/GIF images.
- Build a portable Windows x64 release ZIP or a per-user Windows installer with uninstall support and Start menu shortcuts.
- Edit text directly on the canvas when inserting a text box, double-clicking it, pressing F2, or choosing the properties-panel edit button. Enter adds a line. Esc or Ctrl+Enter finishes the edit. The properties panel stays synchronized and completed edits support undo/redo.
- Format selected characters with installed fonts, decimal font sizes, custom colors, bold, italic, underline, strikethrough, superscript, and subscript. Use the format painter or clear character formatting. Text boxes grow as content wraps.
- Set paragraph alignment, vertical alignment, indentation, bullets, numbering, line spacing, and either vertical column order. Apply shadow, reflection, opacity, outline, gradient, and skew effects to selected characters, including 16 style choices.
- Hide text with a mask during preparation and scratch it open with the teaching eraser. Mask erasure supports undo and redo within a teaching session. Entering teaching again resets the mask.
- Preserve rich text through undo/redo, document saves, recovery, object copying, internal text copying, thumbnails, and PNG/PDF rendering. External text paste supports RTF and Unicode text.
- Use `Ctrl+S`, `Ctrl+Z`, `Ctrl+Y` / `Ctrl+Shift+Z`, `Delete`, and `Esc` for common editing actions.
- Use Ctrl+A to select all objects, Ctrl+G to group or ungroup, and arrow keys to nudge the selection; Shift+arrow moves it farther.
- See unsaved-change state and a save prompt before leaving a modified document.

Additional classroom activity types and more advanced editing tools are planned for later iterations. The current build includes page-specific matching and choice activities, a basic mind-map template, and editable math coordinate-grid and number-line tools.

## Requirements

- Windows 10 version 1903 or later, or Windows 11.
- .NET Framework 4.8 runtime. It is included with supported Windows versions.
- Visual Studio with the .NET desktop development workload and .NET Framework 4.8 targeting pack to build from source.

## Build and verify

From a Developer PowerShell or a terminal with the .NET SDK available:

```powershell
dotnet build .\Whiteboard.sln
dotnet run --project .\Whiteboard.Core.Tests\Whiteboard.Core.Tests.csproj
dotnet run --project .\Whiteboard.App.Tests\Whiteboard.App.Tests.csproj
pwsh -File .\scripts\Build-PortableRelease.ps1
pwsh -File .\scripts\Build-Installer.ps1
```

For repeatable synthetic performance measurements, append `-- --benchmark` to either verification command. These measure document I/O and hidden-window rendering, not touch latency or classroom-device performance. See `docs/验收记录.md` for the measured baseline and outstanding device checks.

The desktop application output is `Whiteboard.App\bin\Debug\net48\Whiteboard.App.exe` after a Debug build. `scripts/Build-PortableRelease.ps1` creates a portable x64 ZIP under `artifacts/`. `scripts/Build-Installer.ps1` creates a per-user Windows installer; it requires Inno Setup 7.1.1 and does not need administrator rights to install. The installer adds a Start menu shortcut, an uninstall entry, and optional desktop-shortcut and `.wboard` file-association tasks. Uninstall restores the previous `.wboard` registration; if Windows Default apps was explicitly changed to open files with Whiteboard, choose a new handler there after uninstalling. Confirm the preferred `.wboard` handler in Default apps if Windows asks you to choose one. The core verification program checks document package round-tripping, schema version 1 through 5 migrations, replacement saves, recent-document ordering and limits, data validation, multi-page PDF structure and failure handling, matching activity state, and undo/redo behavior.

## Document package

Each `.wboard` file is a ZIP archive containing a manifest, one JSON file per page, and embedded image assets. Canvas coordinates use a 960 × 540 logical page. The current schema is version 12. Versions 1 through 11 are upgraded when opened, including legacy ink pressure, line direction, line styles, and default object opacity. Files saved in schema 12 require this build or a newer compatible reader. Saves enforce the same JSON limits as reads (1 MiB for the manifest, 8 MiB per page) before replacing an existing file. Application verification runs without opening windows and checks draft confirmation, page-size undo/redo, rich text editing, clipboard boundaries, vertical caret movement, mask erasure, selection and stroke editing, opacity and rotation history, solid and extended dash styles, geometric arrowheads, line-style history, subject diagrams, choice activities, and selection-free PNG rendering using isolated temporary data.

PowerPoint import converts supported slide content into editable `.wboard` objects. The import currently handles text formatting, rectangles, ellipses, solid, dashed, and dotted straight connectors with common arrowheads, tables, solid backgrounds, and embedded PNG/JPEG/BMP/GIF images. Unsupported PowerPoint content is counted and reported after import. Animation, SmartArt, audio/video, OLE objects, and complex theme effects are not represented by the current whiteboard model.

Append `-- --text-gallery` to the application verification command to generate a sample `.wboard`, a canvas PNG, and a home-preview PNG in `.build/`. Text feature coverage and remaining device checks are recorded in `docs/开发进度.md`.
