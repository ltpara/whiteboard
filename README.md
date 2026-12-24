# Whiteboard

独立 AI 教室组件的模块边界、宿主移植、模型目录与评分限制见 [AI 教室模块集成](docs/AI教室模块集成.md)。

A Windows classroom whiteboard editor built with C#, WPF, and .NET Framework 4.8. The interface uses an original visual theme and a lesson-preparation layout with a page rail, central canvas, toolbars, and a properties panel.

## Implemented

- Start at a local courseware home with recent documents, a searchable local library, card/list views, sorting, page counts, and new/open actions.
- Rename a courseware from its editor title bar or home card menu (updating the document title); editor renames support undo and redo. Create numbered copies with matching titles, or move a courseware to the Windows Recycle Bin after confirmation.
- Return from the editor to the home screen without closing the application; new documents default to the local library folder.
- Create, open, and save local `.wboard` documents. Use Save As (`Ctrl+Shift+S`) to choose a new file.
- Store versioned document data in a ZIP package, with validation and replace-safe saves.
- Browse numbered thumbnails and see the total page count. Use the ⋯ menu or right-click to move a page up or down, duplicate it, rename it, or delete it. Dragging also reorders pages. Page changes support undo and redo.
- Rename pages and choose a page background from the properties panel; both actions support undo and redo.
- Draw freehand strokes with a mouse or stylus, erase strokes, and undo or redo both actions.
- Preview individual effects or play a page sequence. Use 14 object effects, three page transitions, timed groups, visibility actions and links that return to the original step. Advance groups with Right, Page Down or Space.
- Present pages in full-screen teaching mode with previous/next controls, touch-friendly page-thumbnail navigation, classroom ink tools, and keyboard shortcuts. Teaching uses an isolated copy with its own history. Save a classroom copy with Ctrl+S. On exit, discard changes, keep selected categories as one undoable edit, or save a separate copy.
- Collapse either side panel to give the canvas more space; panel state is restored after leaving full-screen teaching mode.
- Collapse and restore the teaching toolbar. The visible toolbar reserves space below the page, and editor zoom controls return when teaching or preview ends.
- Choose the teaching pen color and width from touch-sized controls; the chosen style applies to new classroom strokes.
- Use a translucent yellow highlighter in teaching mode; its wide strokes support undo and redo and can be retained on exit.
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
- Embed PDF, TXT, DOCX, XLSX and PPTX attachments or add HTTP/HTTPS links. The app asks before opening a resource.
- Embed MP4 clips with a custom poster, trim points and playback speed. Switch to full screen and annotate paused frames. Silent video was verified locally. Continuous audio playback remains under test.
- Insert PNG, JPEG, BMP, and GIF images. The document embeds image bytes and plays animated GIFs in presentation and read-only preview modes.
- Zoom the canvas, fit the page to the work area, and export the current page as a PNG image or all pages as one PDF.
- Pan the canvas with touch and pinch with two fingers to zoom; touch gestures on objects continue to select and move them.
- Preview the document in a read-only full-screen view; navigate with the toolbar or arrow keys and exit with Esc.
- Configure a page-specific pair-matching activity, preserve it with the document, and run it during teaching with shuffled answers, match feedback, and replay.
- Configure page-specific multiple-question, multiple-choice activities with two to four options, saved answers, immediate feedback, shuffled choices, score tracking, and replay.
- Insert editable mind maps with a center topic, four grouped branches, and arrow connectors.
- Insert grouped math subject tools for a labeled coordinate grid and an integer number line.
- Add temporary straightedge and 45-degree set-square overlays; move and rotate them, then draw straight pen strokes or editable lines along their edges.
- Align a movable 180-degree protractor to read angles; adjust compass radius and create editable circles or clockwise/counterclockwise arcs.
- Draw straight lines and directional arrows by dragging from their start to end points. Direction persists through save, copy, thumbnail rendering, and schema migration.
- Import `.pptx` slide decks into editable whiteboard pages, including supported text, common shapes, tables, and embedded PNG/JPEG/BMP/GIF images.
- Build a portable Windows x64 release ZIP or a per-user Windows installer with uninstall support and Start menu shortcuts.
- Edit text directly on the canvas when inserting a text box, double-clicking it, pressing F2, or choosing the properties-panel edit button. Enter adds a line. Esc or Ctrl+Enter finishes the edit. The properties panel stays synchronized and completed edits support undo/redo.
- Format selected characters with installed fonts, decimal font sizes, custom colors, bold, italic, underline, strikethrough, superscript, and subscript. Use the format painter or clear character formatting. Text boxes grow as content wraps.
- Set paragraph alignment, vertical alignment, indentation, bullets, numbering, line spacing, and either vertical column order. Apply shadow, reflection, opacity, outline, gradient, and skew effects to selected characters, including 16 style choices.
- Hide text with a mask during preparation and scratch it open with the teaching eraser. Mask erasure supports undo and redo within a teaching session. Entering teaching again resets the mask.
- Preserve rich text through undo/redo, document saves, recovery, object copying, internal text copying, thumbnails, and PNG/PDF rendering. External text paste supports RTF and Unicode text.
- Insert editable math formula objects with a live preview; construct fractions, square roots, combined subscripts/superscripts, and common Greek symbols. Formula edits support copy/paste, undo/redo, and document save/reopen.
- Plot editable function graphs with a safe expression parser, adjustable x/y ranges and tick intervals, and live a/b/c parameter sliders for quadratic equations; parameter gestures support undo/redo, copy/paste, and save/reopen.
- Use `Ctrl+S`, `Ctrl+Z`, `Ctrl+Y` / `Ctrl+Shift+Z`, `Delete`, and `Esc` for common editing actions.
- Use Ctrl+A to select all objects, Ctrl+G to group or ungroup, and arrow keys to nudge the selection; Shift+arrow moves it farther.
- See unsaved-change state and a save prompt before leaving a modified document.

See `docs/开发任务清单.md` for the remaining roadmap, including additional subject tools, expanded courseware compatibility, and real-device acceptance. The current build includes mind maps, classroom activities, math instruments, media, and presentation tools.

## Requirements

- Windows 10 version 1903 or later, or Windows 11.
- .NET Framework 4.8 runtime. It is included with supported Windows versions.
- The offline AI worker includes its .NET runtime in release packages. A separate .NET 10 installation is unnecessary.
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

For repeatable synthetic performance measurements, append `-- --benchmark` to either verification command. These measure document I/O and hidden-window rendering, not touch latency or classroom-device performance. See `docs/验收记录.md` in the source repository for the measured baseline and outstanding device checks.

The desktop application output is `Whiteboard.App\bin\Debug\net48\Whiteboard.App.exe` after a Debug build. `scripts/Build-PortableRelease.ps1` creates a portable x64 ZIP under `artifacts/`. `scripts/Build-Installer.ps1` creates a per-user Windows installer; it requires Inno Setup 7.1.1 and does not need administrator rights to install. The installer adds a Start menu shortcut, an uninstall entry, and optional desktop-shortcut and `.wboard` file-association tasks. Uninstall restores the previous `.wboard` registration; if Windows Default apps was explicitly changed to open files with Whiteboard, choose a new handler there after uninstalling. Confirm the preferred `.wboard` handler in Default apps if Windows asks you to choose one. The core verification program checks document package round-tripping, schema version 1 through 5 migrations, replacement saves, recent-document ordering and limits, data validation, multi-page PDF structure and failure handling, matching activity state, and undo/redo behavior.

## Document package

Each `.wboard` file is a ZIP archive containing a manifest, one JSON file per page, and embedded image assets. Canvas coordinates use a 960 × 540 logical page. The current schema is version 21 and stores non-destructive picture edits, transitions, animation sequences, object actions, deduplicated embedded media, editable formula and function-graph objects, and constrained dynamic triangle geometry with live measurements. Versions 1 through 20 are upgraded in memory when opened, including legacy ink pressure, line direction, line styles, default object opacity, and default coefficients for legacy function graphs. Saving an older document prompts for a separate copy. Renaming or duplicating it on the home screen preserves its original format. Files saved in schema 21 require this build or a newer compatible reader. Saves enforce the same JSON limits as reads (1 MiB for the manifest, 8 MiB per page) before replacing an existing file. Default application verification runs without opening windows and checks draft confirmation, page-size undo/redo, rich text editing, clipboard boundaries, vertical caret movement, mask erasure, selection and stroke editing, opacity and rotation history, solid and extended dash styles, geometric arrowheads, line-style history, subject diagrams, choice activities, and selection-free PNG rendering using isolated temporary data.

PowerPoint import converts supported slide content into editable `.wboard` objects. The import currently handles text formatting, rectangles, ellipses, solid, dashed, and dotted straight connectors with common arrowheads, tables, solid backgrounds, and embedded PNG/JPEG/BMP/GIF images. Text placeholders inherit geometry from slide layouts and masters. When a position is unavailable, the importer keeps the text at an approximate position. The import summary lists pages with approximate placement or skipped objects. Animation, SmartArt, audio/video, OLE objects, and complex theme effects are not represented by the current whiteboard model.

Append `-- --text-gallery` to the application verification command to generate a sample `.wboard`, a canvas PNG, and a home-preview PNG in `.build/`. Text feature coverage and remaining device checks are recorded in `docs/开发进度.md`.
