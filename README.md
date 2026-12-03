# Whiteboard

A Windows classroom whiteboard application built with C#, WPF, and .NET Framework 4.8.

## Current status

This repository contains the initial desktop UI shell for the lesson editor. It establishes the main workspace layout:

- document title and primary actions;
- editing toolbar;
- page thumbnails;
- central 16:9 canvas;
- page properties panel;
- status bar.

The controls are visual placeholders at this stage. Document persistence, editing commands, pen input, and presentation mode are planned implementation work.

## Requirements

- Windows 10 version 1903 or later, or Windows 11;
- .NET Framework 4.8 runtime;
- Visual Studio with the .NET desktop development workload to build the solution.

## Build

Open `Whiteboard.sln` in Visual Studio and build the `Whiteboard.App` project.
