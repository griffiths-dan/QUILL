# Quill

Quill designs and prints the labels on microscope slides. Lay the label out once in the Template Designer, type the batch's values on Layout, send the batch to the Print Queue and print from there. Every slide goes to the SlideMate AS through its Windows printer driver.

The **HELP** button in the top right corner (or F1) puts this book where the tab's content is and stays lit while it is there. Press it again, or Escape, and the tab you were on comes back as you left it. Turn the pages with the arrows at either side, the Left and Right keys, or the contents list at the top.

Each screen has one yellow button, its main action: Save, Send to Print Queue, Print All, Reprint Selected. Yellow text marks what is selected: the tab you are on, a selected field or slide, a switch that is on.

---

## The window and the workflow

| Part | What it holds |
|---|---|
| Top bar | The logo, QUILL and the version, the five tabs, the Quill folder's name (its full path is the tooltip), **HELP**, and the window buttons. This bar is the window's title bar: drag it to move the window, double-click it to maximize |
| Tab content | The tab's own panels |
| Status bar | The short line along the bottom of the window. What just happened shows in white and fades after a few seconds: "Saved “Cortex”", "8 slides added to Print Queue", "Printed 8 slides". A problem shows in red and stays until the next message: "Error: no printer connected", "Error: Print Queue full", "Error: DPI must be 72–1200". Hover the line for the reason |

| Tab | What it does |
|---|---|
| **Template Designer** | Where the fields sit on the label, how wide each box is, what font it prints in |
| **Layout** | The batch: the template, a value for each field, the slide numbers and letters, a preview of every slide, Send to Print Queue |
| **Print Queue** | Slides waiting to print, with the count on the tab |
| **History** | Every slide printed since Quill opened, and Reprint |
| **Settings** | The version, the printer, the default template, the label size |

Start to finish:

1. **Template Designer**: Load a template, or press New and Add the fields the lab wants on a slide. Drag each one into place. Save.
2. **Layout**: pick the template, fill in its fields, set the slide number and letter ranges. Check the preview; click a tile to leave that slide out. Press **Send to Print Queue**.
3. **Print Queue**: load the hopper and press **Print All**, or select some slides and press **Print Selected**.
4. **History**: when a slide needs printing again, select it and press **Reprint Selected**. It goes back into the queue.

---

## 1. Template Designer

A template is a label layout: a name and a set of fields, each with a position, a width, a font and a justification. Templates hold no values. The values are typed on Layout for each batch.

**Load**, **Name**, **New**, **Save**, **Save As**, **Cancel** and **Delete** are at the top. Save, the maize button, overwrites the loaded template; if you changed the text in the Name box first, Save renames the template. Save As makes a copy under the name in the Name box. A name another template already has gets a question first: Replace that template, or Cancel and pick another name. Cancel throws away unsaved edits, after asking, and so does a Load or New that would lose them. Delete removes the loaded template for everyone who uses this computer; it asks first and cannot be undone. Windows file names ignore capital letters, so "brain" and "Brain" are the same template. Deleting the default template leaves the default empty until you pick another in Settings.

A template shown in red in the Load list has a file Quill could not read. Hover over it for the reason. It cannot be opened; replace its file in "Shared Templates" with a good copy, or delete the file.

### Fields

Press **Add** to put the kind of field picked in the dropdown onto the label: Experiment, Animal ID, Date, Initials, Slide Number, Slide Letter or Custom text. A new field takes the font of the field selected at the time and lands in the first free spot. The list under Add shows the fields in reading order; ✕ removes one.

The property panel edits the selected field:

- **Justify**: left, center or right inside the field's box.
- **Width (chars)**: the box width, counted in digits ("0") at the field's font. The box is a frame for placing and justifying text. Text wider than its box still prints at full size and spills past the frame; the ⚠ on a Layout tile points this out.
- **X position** and **Y position** in points from the top left corner of the printable area. The arrows nudge by one grid step.
- **Font**, **Size** (6 to 24 pt, 8 by default) and **Style** (the faces the font has).
- **Field name**, for a Custom field: the caption above its box on Layout.
- **Default text**: what the box shows on the canvas and what Layout prefills the field with. Change it there for one batch; the template is unchanged. Leave it empty and Layout starts that box empty.
- **Date format**, for a Date field: how the date prints, with presets to pick from. The date itself is entered on Layout.

With several fields selected (Ctrl+click adds one, Shift+click selects a run) font, size, style, justify and the nudge arrows apply to all of them. The other boxes edit the last one selected.

### The canvas

The canvas is the label at its real proportions. Drag a field to move it. Grab its left or right edge to make it wider or narrower by whole characters. X, Y and Width in the panel follow the drag. The arrow keys move the selection by one grid step, Shift+arrow by 1 pt, and Delete removes it (Quill asks when more than one would go).

Fields may touch but never overlap, and nothing may leave the printable area. A drop that would overlap is refused and the field goes back where it was. When a template is opened with fields past the label's edge, Quill pulls them inside and says "Error: fields outside label"; check the layout, then Save. A field outlined in red overlaps another or hangs off the edge, which can happen after a bigger font or a different label size; Save refuses until it is fixed and names the field.

The two arrows under the canvas, **↶** and **↷**, undo and redo field edits: a move, a resize, a font or text change, an added or removed field. Ctrl+Z and Ctrl+Y do the same when the caret is not in a text box. A drag or a run of typing is one step. Undo goes back as far as the last Load, New or Cancel, and does not touch the template's name or anything already saved.

**GRID** sets the grid spacing, 0 to 10 pt (0 hides it). **Snap to Grid** makes new moves land on it; fields already placed never shift. **Guides** snaps a dragged field to the edges and centers of the other fields and of the printable area, with a magenta line while it holds. Hold Alt during a drag to ignore the guides for that move. Grid, snap and guides are app settings, not part of the template.

---

## 2. Layout

Pick a **template**; **Manage…** goes to the Template Designer. Its fields appear as inputs.

- Text fields are prefilled with the template's default text. Change them for this batch; the template is untouched. The caption and outline of each box say where it stands: **amber** is default text nobody has looked at yet, **green** is a box you have clicked or tabbed into (whatever it says), **red** is empty. Send still works with red or amber boxes, but asks first, so "Animal ID" does not print on fifty slides by accident.
- The **Date** field opens a calendar and starts on today. Until you pick a date it follows the calendar, so a Quill left open overnight shows the new day. A date you pick stays until Quill closes or you change it.
- **Slide Number** and **Slide Letter** have Start, End and Count boxes that stay linked: change one and the others follow. A number alone prints 1 to N; a letter alone prints A to N; both together print sets (1A to 1H, then 2A to 2H, and so on). Numbers print as three digits (001). A batch holds 999 slides at most, the size of the Print Queue: a value that would go past that is set to the most that fits, and the status bar says "Error: 999 slides at most".

Every slide in the batch is previewed on the right at print scale. Click a tile to leave that slide out (red ✕) or put it back (green ✓). ⚠ on a tile means some text is wider than its box or runs past an edge of the label. The two **print order** buttons, **Slides** and **Sets**, each reverse an order when clicked; **SIZE** is tiles per row.

**Send to Print Queue (n)** sends the green slides. Enter in any field jumps to it. When the batch cannot be built (no template, or a template with no fields), the status bar says why, and says it again when you press Send. When some of these slides are already in the queue, Quill asks before adding them again. The queue holds 999 slides at most. A batch that does not fit whole is not added at all, and the status bar says "Error: Print Queue full"; print or remove some slides, then send again. Otherwise the status bar counts what was added.

After a send, Layout is ready for the next batch: what you typed stays, and the slide numbers move on to the next set of the same length (1 to 8 sent, 9 to 16 next). Letters stay as they are. Change anything that differs. Quill starts from the template's defaults again the next time it opens.

---

## 3. Print Queue

Slides wait here in the order they were sent; the tab shows how many. Click a tile to select it, Ctrl+click to add or remove one, Shift+click for a run, or press **Select All** (it turns into **Unselect All** once everything is selected).

- **Print Selected (n)** prints in the order you selected the slides.
- **Remove Selected (n)** takes them out without printing (asks when more than one).
- **Print All (n)** prints everything in the order it was sent and empties the queue. Ctrl+P does the same from any tab, after asking.
- **Clear Print Queue** removes everything, after asking.

While a batch is printing, the print, remove and clear buttons are off until it ends, so no slide is sent twice.

Every slide sent to the printer leaves the queue and appears on History. Quill cannot see the slide itself, so check each one as it comes out; a slide that printed badly or not at all is reprinted from History. The status bar counts the slides as they go and says when the printer cannot be reached.

---

## 4. History

Every slide printed since Quill opened, as tiles like the Print Queue's, in print order, with the time it printed under each one. Hovering a tile shows whether it was sent or failed. The list starts empty at each launch and is not kept on disk. It holds the newest 999 slides; older ones drop off the start.

Select tiles the same way as on the queue (click, Ctrl+click, Shift+click or **Select All**) and press **Reprint Selected (n)**: copies go to the end of the Print Queue, in the order you selected them, and print from there as usual. **Clear Print History** empties the list, after asking. **SIZE** is tiles per row, remembered separately from the queue's.

---

## 5. Settings

Quill keeps its files in the folder Quill.exe is in on this computer, for example C:\Quill. That folder is not a setting and cannot be changed; its name is in the top bar, with the full path when you hover over it. "Quill Settings" and "Shared Templates" inside it hold the settings and the templates, and they are the same for everyone who signs in to this computer. Quill makes the two folders the first time it runs.

Every setting saves itself: a box when you leave it or press Enter, a list when you pick from it. Each one saves on its own, so a value Quill refuses in one box never stops another from saving. The status bar confirms each save, or names the refused value in red; the last good value stays in force. There is no Save button.

- **App version**: the version of this copy of Quill.
- **Printer**: the Windows queue of the Pyramid Innovation driver for the SlideMate AS. Quill checks it at launch and whenever you change it, and says "Error: no printer connected" in the status bar when it is missing or offline (hover the line to see which). **Refresh** reads the Windows printer list again, for a printer installed while Quill is open. **Print Test Slide** sends one QUILL TEST slide to it. **Print Calibration Slide** prints a ruler pattern (a border at the nominal edges, a tick every 5 mm, a center cross) to measure size and offset against a ruler.
- **Default template**: the one Layout opens on. With none chosen, Layout opens on the first template in the list.
- **Label canvas**: width and height in millimeters, and the DPI. 22 × 22 mm at 300 DPI fits the SlideMate AS slide; 24 mm clips on the printer, and the driver's page is 1 inch, so 25.4 mm is the limit. Changing the size pulls any open template's fields inside the new edge.

When the status bar says "Error: settings file unreadable" at launch, settings.json is damaged. Quill runs on default settings and leaves the file alone; fix or delete it and start Quill again.

When it says "Error: Quill folder not writable" at launch, Windows does not let this login save in the Quill folder, so settings and templates cannot be saved. Hover the line for the folder. The person who looks after the computer can allow it: give the Users group permission to modify the Quill folder.

Two people signed in to the computer at once can both have Quill open. A setting one of them changes is kept when the other changes a different one.

---

## 6. Updates

A new Quill arrives as a zip named Quill_vX.Y.Z_YYYY-MM-DD.zip, kept in Lab Apps. To update, close Quill, extract the zip and copy the new Quill.exe over the one in the Quill folder on this computer. "Quill Settings" and "Shared Templates" are not in the zip, so templates and settings stay as they are. The version beside QUILL in the top bar shows which copy is running.

---

## 7. Shortcuts

| Keys | What they do |
|---|---|
| Ctrl+1 … Ctrl+5 | Template Designer, Layout, Print Queue, History, Settings |
| Ctrl+T | Template Designer |
| Ctrl+H | History |
| Ctrl+P | Print the whole queue, after asking |
| F1 | Help; Escape puts the tab back |
| Enter in a Layout field | Jumps to Send to Print Queue |
| Enter in a Settings box | Saves it |
| Arrow keys on the canvas | Nudge the selected fields one grid step; Shift+arrow 1 pt |
| Delete on the canvas | Removes the selected fields |
| Ctrl+Z, Ctrl+Y on Template Designer | Undo and redo a field edit |
| Ctrl+click, Shift+click | Add one to the selection, select a run (fields, tiles, rows) |
| Left, Right, Home, End in Help | Turn the pages |

A shortcut that switches tabs first keeps whatever was typed in a box, so nothing is lost with the tab. In every Quill dialog Enter is the safe answer and Escape closes; only a click proceeds with a delete, a clear or a print.

---

## 8. Worth knowing

- Text always prints at the size you chose. Quill never shrinks it to fit a box and never cuts it off at the box edge; ink stops only at the label's edge. The box decides where the text starts and how it is justified.
- Positions are in points, measured inside a 4 pt border around the printable area.
- The printer gets one print job per slide, each a 1 × 1 inch page with the label drawn at physical size. Nothing reaches the printer except through the Print Queue, Print Test Slide and Print Calibration Slide.
- Templates and settings are JSON files in the Quill folder, beside Quill.exe on this computer's own drive; nothing else is written there. To carry a template to another computer, copy its file from "Shared Templates". A template is listed under the name of its file, so a copy renamed in Windows shows under the new name.
