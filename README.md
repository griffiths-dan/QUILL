# Quill

Quill designs and prints the labels on microscope slides. It is a free Windows app for research
labs that print slides on an Epredia SlideMate AS.

You lay a label out once in the Template Designer: which fields it carries (experiment, animal ID,
date, initials, slide number, slide letter, your own text), where each one sits and what font it
prints in. For each batch you type the values, set the slide number and letter ranges, check a
preview of every slide, and send the batch to the print queue.

## What it does

- **Templates.** Drag fields into place on a canvas at the label's real proportions. Grid, snap and
  alignment guides; undo and redo. Fields may touch but never overlap, and nothing leaves the
  printable area.
- **Batches.** Slide numbers and letters count up on their own: 1 to N, A to N, or sets (1A to 1H,
  then 2A to 2H). After a batch is sent, the numbers move on to the next set.
- **What you see is what prints.** Every slide is previewed at print scale. Text always prints at
  the size you chose; it is never shrunk or cut to fit a box.
- **Print queue and history.** Slides wait in a queue of up to 999. Everything printed since the
  app opened is on History and can be reprinted from there.
- **One folder, every login.** Templates and settings are JSON files beside `Quill.exe`, the same
  for everyone who signs in to the computer.

## What it does not do

Quill cannot see the slide, so it does not know whether a slide printed well; you check each one
and reprint from History. It has no account, no server and no network access, and it does not
update itself. History is not kept after the app closes.

## What it needs

- Windows 10 or 11, 64-bit.
- An Epredia SlideMate AS slide printer with its Pyramid Innovation Windows driver installed. The
  driver and the printer's manuals come from the vendor and are not part of this repository.
  Quill prints through the Windows printer queue: each slide is one job, a 1 × 1 inch page with the
  label drawn at physical size. The label area is 22 × 22 mm at 300 DPI by default.

Quill has been used with this one printer model. Other printers are untested.

## Install

There is no release download yet; build `Quill.exe` from source (below). The result is one
self-contained file with no installer and no admin rights.

1. Put `Quill.exe` in a folder on a local drive outside Program Files, for example `C:\Quill`. Do
   not run it from a synced or network folder.
2. Double-click `Quill.exe`. It makes two folders beside itself, `Quill Settings` and
   `Shared Templates`.
3. **Settings**: pick the SlideMate's printer queue, then **Print Calibration Slide** to check the
   label size and position against a ruler.
4. **Template Designer**: press New, add the fields, drag them into place, Save.
5. **Layout**: pick the template, fill in the batch, **Send to Print Queue**, then print from the
   **Print Queue** tab.

**HELP** in the top bar, or F1, opens the full manual inside the app. The same text is
[docs/quill_help.md](docs/quill_help.md).

To update, close Quill and copy the new `Quill.exe` over the old one. Templates and settings stay
as they are.

## Where your data is

Everything stays on the computer, beside the app.

```
C:\Quill\
  Quill.exe
  Quill Settings\
    settings.json         printer, default template, label size
  Shared Templates\
    <template name>.json  one file per label template
```

A `settings.json` that cannot be read is never overwritten: Quill runs on defaults, refuses to save
settings and says so in the status bar. To carry a template to another computer, copy its file.

## Keyboard

| Shortcut | Action |
| --- | --- |
| Ctrl+1 … Ctrl+5 | Template Designer, Layout, Print Queue, History, Settings |
| Ctrl+T | Template Designer |
| Ctrl+H | History |
| Ctrl+P | Print the whole queue, after asking |
| F1 | Help; Escape puts the tab back |
| Ctrl+Z, Ctrl+Y | Undo, redo a field edit in the Template Designer |
| Enter in a Layout field | Jumps to Send to Print Queue |

## Problems and requests

Open an [issue](https://github.com/griffiths-dan/QUILL/issues). Say what you did, what you expected
and what happened, and give the version shown beside QUILL in the top bar. Do not attach files that
hold your lab's names or animals.

## Build from source

.NET 8 SDK on Windows.

```
powershell -NoProfile -ExecutionPolicy Bypass -File tools\verify.ps1     # build, unit tests, harness suites
powershell -NoProfile -ExecutionPolicy Bypass -File publish.ps1          # dist\Quill.exe
```

The scripts look for the SDK at `%LOCALAPPDATA%\Microsoft\dotnet`, then in Program Files.
`tools\make-deploy-zip.ps1` packs `dist\Quill.exe` with an install payload (install notes and the
vendor's driver) that is kept outside this repository; it is not needed to build or run the app.
Set `QUILL_STORAGE_ROOT` to point the app or the harness at a scratch data folder during development.

| Project | What |
|---|---|
| `Quill.Core` | models, counter generation, label composition, JSON storage, service interfaces (no WPF) |
| `Quill.App` | the WPF app (MVVM, CommunityToolkit.Mvvm, dependency injection); one renderer for preview and print |
| `Quill.Tests` | unit tests |
| `tools\RenderHarness` | off-screen renders of every screen, and the suites that drive the app through its view models |

`AppUpdater` and `UpdateScanner` are left from a self-update feature that was removed in 0.4.0; the
app no longer uses them.

## How to cite

Griffiths D. Quill: slide label design and printing for the SlideMate AS, version 0.4.2. 2026.
<https://github.com/griffiths-dan/QUILL>

## License

Copyright (C) 2026 Daniel Griffiths.

Quill is free software: you can redistribute it and/or modify it under the terms of the GNU General
Public License as published by the Free Software Foundation, version 3.

Quill is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the
implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public
License for more details: the file [`LICENSE`](LICENSE), or <https://www.gnu.org/licenses/>.

The app is built with the .NET runtime and WPF, Microsoft.Extensions.DependencyInjection and
CommunityToolkit.Mvvm (all MIT). Their notices are in
[`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt).

Epredia, SlideMate and Pyramid Innovation are names of their owners. Quill is not made, endorsed or
supported by them.
