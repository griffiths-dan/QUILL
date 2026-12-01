using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Quill.App.Services;
using Quill.App.ViewModels;

namespace Quill.App.Views;

/// <summary>
/// The Template Designer's live label canvas. Sizes itself to the label's aspect
/// ratio, draws the label with the designer grid (0–10 pt, 0 = none), and lets
/// the user drag field boxes (snapped per the grid settings) or grab a box's
/// left/right edge to resize its width in characters — the untouched edge stays
/// put. Overlapping drops are refused; overlapping or off-label boxes outline
/// red. All geometry comes from LabelMetrics, so this is exactly what prints.
/// Boxes display their editable default text (usually the field name); real
/// values are substituted at print time.
/// </summary>
public sealed class LabelCanvasControl : FrameworkElement
{
    private const double EdgeGripPx = 9; // label-space tolerance for edge grabs

    private TemplateDesignerViewModel? _vm;

    // Current view transform (label px -> control px)
    private double _scale = 1, _ox, _oy;

    private enum DragKind { Move, ResizeLeft, ResizeRight }

    // Smart alignment guides (à la PowerPoint): while dragging, edges/centers that
    // line up with another field's — or the printable area's — snap into place and
    // draw a guide line. The rules live in the view model (AlignDelta / MoveGuides /
    // ResizeGuides, off with its GuidesOn); positions here are points from the
    // printable area's corner.
    private readonly List<(bool Vertical, double Pt)> _guides = new();
    private TemplateDesignerViewModel.AlignContext? _align;   // this drag's targets; null with guides off

    // Drag state
    private FieldViewModel? _dragField;
    private DragKind _dragKind;
    private Point _dragStart;                       // control coords
    private double _grabDxPt, _grabDyPt;            // pointer offset inside the grabbed box (points)
    private double _fixedEdgePt;                    // the edge that must not move during a resize (points, from pad)
    private bool _dragging;
    private double _dragX, _dragY;                  // candidate position (points)
    private int _dragChars;                         // candidate width (chars)
    private bool _dragValid;
    private List<FieldViewModel> _group = new();    // >1 entries: the whole selection moves together
    private double _dragDx, _dragDy;                // group delta (points)
    private bool _endingPress;                      // EndPress is running (its own capture release re-enters it)
    private bool _altUsedInDrag;                    // swallow that Alt's key-up so it doesn't open the system menu
    private bool _collapseOnRelease;                // plain click on a multi-selection: collapse if no drag follows

    public LabelCanvasControl()
    {
        ClipToBounds = true;
        Focusable = true;   // so Delete reaches the canvas after a click
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is TemplateDesignerViewModel old) old.CanvasChanged -= OnCanvasChanged;
            _vm = e.NewValue as TemplateDesignerViewModel;
            if (_vm is not null) _vm.CanvasChanged += OnCanvasChanged;
            InvalidateMeasure();
            InvalidateVisual();
        };
        SizeChanged += (_, _) => InvalidateVisual();
    }

    private void OnCanvasChanged() => Dispatcher.Invoke(() => { InvalidateMeasure(); InvalidateVisual(); });

    // Every color comes from Theme.xaml (the harness merges it into Application.Resources
    // too); the fallback only matters for a control hosted with no theme at all.
    private Color ThemeColor(string brushKey, Color fallback) =>
        TryFindResource(brushKey) is SolidColorBrush b ? b.Color : fallback;

    /// <summary>Ask for exactly the width the label needs at the available height.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        double aspect = _vm is null || _vm.LabelPxH <= 0 ? 1.2 : _vm.LabelPxW / _vm.LabelPxH;
        double h = double.IsInfinity(availableSize.Height) ? 400 : availableSize.Height;
        double w = h * aspect;
        if (!double.IsInfinity(availableSize.Width) && w > availableSize.Width)
        {
            w = availableSize.Width;
            h = w / aspect;
        }
        return new Size(w, h);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_vm is null || ActualWidth < 40 || ActualHeight < 40) return;

        double labelW = _vm.LabelPxW, labelH = _vm.LabelPxH;
        const double margin = 4;
        _scale = Math.Min((ActualWidth - 2 * margin) / labelW, (ActualHeight - 2 * margin) / labelH);
        if (_scale <= 0 || double.IsNaN(_scale)) return;
        _ox = (ActualWidth - labelW * _scale) / 2;
        _oy = (ActualHeight - labelH * _scale) / 2;

        dc.PushTransform(new TranslateTransform(_ox, _oy));
        dc.PushTransform(new ScaleTransform(_scale, _scale));
        double hairline = 1 / _scale;
        var labelRect = new Rect(0, 0, labelW, labelH);

        // CanvasGridBrush, not BorderBrush: the app's hairline colour is near-black since the
        // 2026-12-01 restyle and would draw a heavy grid on the white label.
        var border = ThemeColor("CanvasGridBrush", Color.FromRgb(0x00, 0x4E, 0x96));
        var navy = ThemeColor("NavyTextBrush", Color.FromRgb(0x00, 0x27, 0x4C));
        var maize = ThemeColor("MaizeBrush", Color.FromRgb(0xFF, 0xCB, 0x05));
        var danger = ThemeColor("DangerBrush", Color.FromRgb(0xDC, 0x26, 0x26));
        var guide = ThemeColor("CanvasGuideBrush", Color.FromRgb(0xE6, 0x00, 0x7E));
        static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

        dc.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(border), 2 * hairline), labelRect);

        double pad = LabelMetrics.PadPx(_vm.Dpi);
        double ptPx = LabelMetrics.PtPx(_vm.Dpi);
        double gridPx = _vm.GridSizePt * ptPx;

        // The usable (printable) area, inside the border; the grid fills it exactly
        // from its top-left corner (2026-09-11).
        var usable = new Rect(pad, pad, labelW - 2 * pad, labelH - 2 * pad);
        var gridPen = new Pen(new SolidColorBrush(WithAlpha(border, 70)), hairline);
        gridPen.Freeze();
        if (gridPx > 0.5)
        {
            for (double y = usable.Top; y <= usable.Bottom + 0.01; y += gridPx)
                dc.DrawLine(gridPen, new Point(usable.Left, y), new Point(usable.Right, y));
            for (double x = usable.Left; x <= usable.Right + 0.01; x += gridPx)
                dc.DrawLine(gridPen, new Point(x, usable.Top), new Point(x, usable.Bottom));
        }
        var edgePen = new Pen(new SolidColorBrush(WithAlpha(border, 140)), hairline);
        edgePen.Freeze();
        dc.DrawRectangle(null, edgePen, usable);

        var boxPen = new Pen(new SolidColorBrush(WithAlpha(navy, 60)), hairline);
        boxPen.Freeze();
        var badPen = new Pen(new SolidColorBrush(danger), 2 * hairline);
        badPen.Freeze();

        bool groupDrag = _dragging && _dragKind == DragKind.Move && _group.Count > 1;
        var boxes = _vm.Fields.Select(f =>
        {
            bool isDragged = _dragging && (ReferenceEquals(f, _dragField) || (groupDrag && _group.Contains(f)));
            var box = !isDragged ? _vm.BoxFor(f)
                : groupDrag ? _vm.BoxFor(f, f.X + _dragDx, f.Y + _dragDy)
                : _vm.BoxFor(f, _dragX, _dragY, _dragKind == DragKind.Move ? null : _dragChars);
            return (Field: f, Box: box);
        }).ToList();
        var problem = new HashSet<FieldViewModel>();
        for (int i = 0; i < boxes.Count; i++)
        {
            if (!labelRect.Contains(boxes[i].Box)) problem.Add(boxes[i].Field);
            for (int j = i + 1; j < boxes.Count; j++)
                if (_vm.BoxesOverlap(boxes[i].Box, boxes[j].Box))
                {
                    problem.Add(boxes[i].Field);
                    problem.Add(boxes[j].Field);
                }
        }

        foreach (var (f, box) in boxes)
        {
            bool isDragged = _dragging && ReferenceEquals(f, _dragField);
            dc.DrawRectangle(null, problem.Contains(f) || (isDragged && !_dragValid) ? badPen : boxPen, box);

            var text = f.DefaultText;
            if (text.Length > 0)
            {
                // Full font size always, like the print renderer; clipped only at
                // the physical label edge.
                var typeface = LabelMetrics.MakeTypeface(f.FontFamily, f.FontStyleName);
                var ft = LabelMetrics.Format(text, typeface, LabelMetrics.FontPx(f.FontSize, _vm.Dpi));
                dc.PushClip(new RectangleGeometry(labelRect));
                dc.DrawText(ft, new Point(LabelMetrics.TextX(f.Justify, ft.Width, box), box.Y));
                dc.Pop();
            }

            if (f.IsSelected || isDragged)
            {
                var pen = new Pen(new SolidColorBrush(maize), 2 * hairline)
                {
                    DashStyle = isDragged ? DashStyles.Solid : DashStyles.Dash,
                };
                var selRect = box;
                selRect.Inflate(2 * hairline + 1, 2 * hairline + 1);
                dc.DrawRectangle(null, pen, selRect);
                // Small edge grips so the resize affordance is visible (primary field only)
                if (!ReferenceEquals(f, _vm.SelectedField)) continue;
                var grip = new SolidColorBrush(maize);
                double gw = 3 * hairline, gh = Math.Min(box.Height / 2, 12 * hairline);
                dc.DrawRectangle(grip, null, new Rect(box.Left - gw / 2, box.Y + (box.Height - gh) / 2, gw, gh));
                dc.DrawRectangle(grip, null, new Rect(box.Right - gw / 2, box.Y + (box.Height - gh) / 2, gw, gh));
            }
        }

        // Alignment guides while dragging
        if (_dragging && _guides.Count > 0)
        {
            // Magenta (CanvasGuideBrush): maize vanished against the white label, and red already means "problem".
            var guidePen = new Pen(new SolidColorBrush(guide), 1.5 * hairline)
            {
                DashStyle = new DashStyle(new double[] { 4, 3 }, 0),
            };
            foreach (var (vertical, guidePt) in _guides)
            {
                double coord = pad + guidePt * ptPx;
                if (vertical) dc.DrawLine(guidePen, new Point(coord, 0), new Point(coord, labelH));
                else dc.DrawLine(guidePen, new Point(0, coord), new Point(labelW, coord));
            }
        }

        dc.Pop();
        dc.Pop();
    }

    private Point ToLabel(Point control) => new((control.X - _ox) / _scale, (control.Y - _oy) / _scale);

    /// <summary>Control coordinates of a position given in points from the printable area's corner (harness).</summary>
    public Point ControlPointForPt(double xPt, double yPt)
    {
        if (_vm is null) return default;
        double pad = LabelMetrics.PadPx(_vm.Dpi), pt = LabelMetrics.PtPx(_vm.Dpi);
        return new Point(_ox + (pad + xPt * pt) * _scale, _oy + (pad + yPt * pt) * _scale);
    }

    private (FieldViewModel Field, DragKind Kind)? HitTestField(Point labelPoint)
    {
        if (_vm is null) return null;
        double tol = EdgeGripPx / Math.Max(0.05, _scale); // constant size on screen

        // Pass 1: the box actually under the pointer wins, and its edge grips never
        // take more than a quarter of its width each — a one-character box still
        // has a middle to drag by.
        for (int i = _vm.Fields.Count - 1; i >= 0; i--)
        {
            var f = _vm.Fields[i];
            var box = _vm.BoxFor(f);
            if (!box.Contains(labelPoint)) continue;
            double inner = Math.Min(tol, box.Width / 4);
            if (labelPoint.X <= box.Left + inner) return (f, DragKind.ResizeLeft);
            if (labelPoint.X >= box.Right - inner) return (f, DragKind.ResizeRight);
            return (f, DragKind.Move);
        }

        // Pass 2: just outside a box — the outer half of an edge grip, or the 3 px halo.
        for (int i = _vm.Fields.Count - 1; i >= 0; i--)
        {
            var f = _vm.Fields[i];
            var box = _vm.BoxFor(f);
            bool insideY = labelPoint.Y >= box.Top - tol && labelPoint.Y <= box.Bottom + tol;
            if (!insideY) continue;
            if (labelPoint.X < box.Left && box.Left - labelPoint.X <= tol) return (f, DragKind.ResizeLeft);
            if (labelPoint.X > box.Right && labelPoint.X - box.Right <= tol) return (f, DragKind.ResizeRight);
            var grab = box;
            grab.Inflate(3, 3);
            if (grab.Contains(labelPoint)) return (f, DragKind.Move);
        }
        return null;
    }

    // ---- Pointer interaction. The mouse overrides only translate events into
    // PressAt / DragTo / Release, so the harness can drive exactly the same code
    // (including the real mouse capture) without synthetic input.

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_vm is null) return;
        PressAt(e.GetPosition(this),
                Keyboard.Modifiers.HasFlag(ModifierKeys.Shift),
                Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_vm is null) return;

        if (_dragField is null)
        {
            // Hover feedback: resize cursor near a box edge
            var hover = HitTestField(ToLabel(e.GetPosition(this)));
            Cursor = hover?.Kind is DragKind.ResizeLeft or DragKind.ResizeRight ? Cursors.SizeWE
                   : hover is not null ? Cursors.SizeAll : Cursors.Arrow;
            return;
        }
        // Alt held = ignore the guides for now (the grid still applies), so a grid line
        // that sits inside a guide's pull can still be reached without toggling Guides.
        DragTo(e.GetPosition(this), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Release();
    }

    /// <summary>Left button down at a control position: select, and arm a move or an edge resize.</summary>
    public void PressAt(Point control, bool shift, bool ctrl)
    {
        if (_vm is null) return;
        Focus();
        var p = ToLabel(control);

        ResetDrag();   // never carry state from an earlier press (e.g. after a lost capture)
        var hit = HitTestField(p);
        if (hit is null)
        {
            if (!shift && !ctrl) _vm.ClearSelection();
            InvalidateVisual();
            return;
        }
        var (field, kind) = hit.Value;
        if (shift || ctrl)
        {
            // Modifier clicks only change the selection; no drag starts.
            _vm.ClickSelect(field, shift, ctrl);
            return;
        }

        _collapseOnRelease = false;
        if (kind == DragKind.Move && field.IsSelected && _vm.SelectionCount > 1)
        {
            // Plain press on a multi-selection: drag the group; collapse to this
            // field only if the press is released without dragging.
            _group = _vm.Selected.ToList();
            _collapseOnRelease = true;
        }
        else
        {
            _group.Clear();
            _vm.SelectOnly(field);
        }
        _dragField = field;
        _dragKind = kind;
        _dragStart = control;
        double pad = LabelMetrics.PadPx(_vm.Dpi);
        double pt = LabelMetrics.PtPx(_vm.Dpi);
        _grabDxPt = (p.X - pad) / pt - field.X;
        _grabDyPt = (p.Y - pad) / pt - field.Y;
        var box = _vm.BoxFor(field);
        _fixedEdgePt = kind == DragKind.ResizeLeft ? (box.Right - pad) / pt : (box.Left - pad) / pt;
        _dragChars = field.WidthChars;
        _dragging = false;
        // Windows can refuse the capture (no foreground window: screen off, session idle).
        // The press still works while the pointer stays over the canvas; the drag state,
        // not IsMouseCaptured, is what says a press is in progress.
        CaptureMouse();
    }

    /// <summary>Pointer moved with the button held: update the candidate geometry, guides and live panel values.</summary>
    public void DragTo(Point control, bool ignoreGuides = false)
    {
        if (_vm is null || _dragField is null) return;   // a lost capture has already ended the press
        if (!_dragging && (control - _dragStart).Length < 4) return;
        IReadOnlyList<FieldViewModel> moving =
            _dragKind == DragKind.Move && _group.Count > 1 ? _group : new[] { _dragField };
        if (!_dragging) _align = _vm.BeginAlign(moving, _dragField);   // nothing else moves during a drag
        _dragging = true;
        if (ignoreGuides) _altUsedInDrag = true;

        var p = ToLabel(control);
        double pad = LabelMetrics.PadPx(_vm.Dpi);
        double pt = LabelMetrics.PtPx(_vm.Dpi);
        double pointerXPt = (p.X - pad) / pt;
        double pointerYPt = (p.Y - pad) / pt;
        _guides.Clear();
        var align = ignoreGuides ? null : _align;

        if (_dragKind == DragKind.Move)
        {
            // One path for a single field and a group: the grabbed field's pointer
            // position sets the delta. Alignment (guides on) beats the grid; the
            // result is held on the label and refused if it would overlap.
            double rawDx = pointerXPt - _grabDxPt - _dragField.X;
            double rawDy = pointerYPt - _grabDyPt - _dragField.Y;
            double snapDx = _vm.SnapX(_dragField.X + rawDx) - _dragField.X;
            double snapDy = _vm.SnapY(_dragField.Y + rawDy) - _dragField.Y;
            var (dx, dy) = _vm.AlignDelta(align, rawDx, rawDy, snapDx, snapDy, (cx, cy) =>
            {
                var (kx, ky) = _vm.ClampGroupDelta(moving, cx, cy);
                return !_vm.GroupOverlaps(moving, kx, ky);
            });
            (dx, dy) = _vm.ClampGroupDelta(moving, dx, dy);
            // The candidate is an absolute position in hundredths of a point (0.0035 mm):
            // readable in the X / Y boxes, and free of noise like 24.000000000000004 that
            // would be saved and break a row's Y-then-X reading order. The commit re-clamps.
            _dragX = Math.Round(_dragField.X + dx, 2);
            _dragY = Math.Round(_dragField.Y + dy, 2);
            _dragDx = _dragX - _dragField.X;
            _dragDy = _dragY - _dragField.Y;
            _dragValid = !_vm.GroupOverlaps(moving, _dragDx, _dragDy);
            _guides.AddRange(_vm.MoveGuides(align, _dragDx, _dragDy));

            var shown = _vm.SelectedField ?? _dragField;
            _vm.SetDragPreview(shown.X + _dragDx, shown.Y + _dragDy, shown.WidthChars);
        }
        else
        {
            // Resize: the grabbed edge follows the pointer in whole characters;
            // the opposite edge stays fixed.
            double charPt = LabelMetrics.CharPx(
                LabelMetrics.MakeTypeface(_dragField.FontFamily, _dragField.FontStyleName),
                _dragField.FontSize, _vm.Dpi) / pt;
            int chars = _dragKind == DragKind.ResizeRight
                ? (int)Math.Round((pointerXPt - _fixedEdgePt) / charPt)
                : (int)Math.Round((_fixedEdgePt - pointerXPt) / charPt);
            chars = Math.Max(1, chars);
            double x = _dragKind == DragKind.ResizeRight ? _fixedEdgePt : _fixedEdgePt - chars * charPt;
            if (x < 0) { chars = Math.Max(1, (int)Math.Floor(_fixedEdgePt / charPt)); x = _fixedEdgePt - chars * charPt; }
            chars = _vm.FitChars(_dragField, x, chars);   // never past the right edge
            _dragX = x;
            _dragY = _dragField.Y;
            _dragChars = chars;
            _dragValid = !_vm.OverlapsAnother(_dragField, x, _dragField.Y, chars);
            double movingEdgePt = _dragKind == DragKind.ResizeRight ? x + chars * charPt : x;
            _guides.AddRange(_vm.ResizeGuides(align, movingEdgePt));
            _vm.SetDragPreview(x, _dragField.Y, chars);
        }
        InvalidateVisual();
    }

    /// <summary>Left button up: commit the drag (or collapse a multi-selection on a plain click).</summary>
    public void Release() => EndPress(commit: true);

    /// <summary>
    /// Capture can vanish mid-drag (a dialog, Alt+Tab, Delete's confirm). The press
    /// is abandoned: nothing is committed and no stale delta survives to the next click.
    /// </summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndPress(commit: false);
    }

    /// <summary>
    /// The one way a press ends. Releasing the capture raises LostMouseCapture
    /// synchronously, i.e. re-enters this method: _endingPress makes that inner call a
    /// no-op, so the commit can never be wiped by our own release whatever order the
    /// statements below are in (2026-09-17: it was, and no drag or resize ever saved).
    /// </summary>
    private void EndPress(bool commit)
    {
        if (_endingPress || _dragField is null && !IsMouseCaptured) return;
        _endingPress = true;
        try
        {
            // A field removed mid-drag (Delete + confirm) is never moved or re-selected.
            if (commit && _vm is not null && _dragField is not null && _vm.Fields.Contains(_dragField))
            {
                if (_dragging && _dragKind == DragKind.Move)
                {
                    // Singles and groups commit the same way; the delta is already snapped / aligned.
                    var moving = _group.Count > 1 ? _group.Where(_vm.Fields.Contains).ToList() : new List<FieldViewModel> { _dragField };
                    _vm.TryMoveGroup(moving, _dragDx, _dragDy);
                }
                else if (_dragging) _vm.TryResize(_dragField, _dragX, _dragChars);
                else if (_collapseOnRelease) _vm.SelectOnly(_dragField);
            }
            ResetDrag();
            if (IsMouseCaptured) ReleaseMouseCapture();
            InvalidateVisual();
        }
        finally { _endingPress = false; }
    }

    private void ResetDrag()
    {
        _dragField = null;
        _dragging = false;
        _group.Clear();
        _collapseOnRelease = false;
        _guides.Clear();
        _align = null;
        _vm?.ClearDragPreview();   // the panel's X / Y / WIDTH fall back to the real values
    }

    // Alt is the drag's ignore-guides key; left alone, its release would send focus to
    // the window's system menu mid-edit.
    private bool SwallowAltWhileDragging(KeyEventArgs e)
    {
        if (e.Key != Key.System || e.SystemKey is not (Key.LeftAlt or Key.RightAlt)) return false;
        if (_dragField is null && !_altUsedInDrag) return false;
        if (e.IsUp) _altUsedInDrag = false;   // usually released after the mouse button
        e.Handled = true;
        return true;
    }

    // Alt+Tab mid-drag: that Alt's key-up goes to another window, so the latch must not wait for it.
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _altUsedInDrag = false;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        SwallowAltWhileDragging(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (SwallowAltWhileDragging(e)) return;
        if (e.Key == Key.Delete && _vm is not null)
        {
            _vm.RemoveSelectedCommand.Execute(null);
            e.Handled = true;
        }
        else if (NudgeKey(e.Key, (Keyboard.Modifiers & ModifierKeys.Shift) != 0))
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// Arrow keys move the selection like the panel's nudge arrows: one grid step
    /// (1 pt with no grid), or exactly 1 pt with Shift (audit W8, 2026-10-11). Public so
    /// the harness's canvastest drives the same path. Returns false for any other key.
    /// </summary>
    public bool NudgeKey(Key key, bool shift)
    {
        if (_vm is null || _dragging) return false;
        // Exact deltas, never re-snapped: a key press moves one axis by one step and
        // leaves the other axis alone (TryMove would pull an off-grid Y back onto the grid).
        double step = shift ? 1 : _vm.StepPt;
        switch (key)
        {
            case Key.Left: _vm.Nudge(-step, 0, snap: false); return true;
            case Key.Right: _vm.Nudge(step, 0, snap: false); return true;
            case Key.Up: _vm.Nudge(0, -step, snap: false); return true;
            case Key.Down: _vm.Nudge(0, step, snap: false); return true;
            default: return false;
        }
    }
}
