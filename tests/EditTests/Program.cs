using System;
using System.Drawing;
using System.Linq;
using Wakudori;

internal static class Program
{
    private static int fail;

    private static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) fail++;
    }

    private static bool Near(float actual, float expected)
    {
        return Math.Abs(actual - expected) < 0.001f;
    }

    private static bool Near(PointF actual, PointF expected)
    {
        return Near(actual.X, expected.X) && Near(actual.Y, expected.Y);
    }

    private static EditPart Shape(EditDoc doc, EditPartKind kind)
    {
        return EditPart.FromDrag(kind, new PointF(10, 20), new PointF(50, 40), doc.Defaults, false);
    }

    private static void Placement()
    {
        EditDoc doc = new EditDoc(new Size(200, 100));
        PointF start = new PointF(50, 30);
        EditPart square = EditPart.FromDrag(EditPartKind.Rect, start, new PointF(30, 40), doc.Defaults, true);
        Check(square.Bounds == new RectangleF(30, 30, 20, 20), "Shift makes a square in the drag direction");
        Check(!doc.Add(EditPart.FromDrag(EditPartKind.Ellipse, start, new PointF(52, 32), doc.Defaults, false)) &&
            !doc.Add(EditPart.FromDrag(EditPartKind.Line, start, new PointF(52, 32), doc.Defaults, true)) &&
            !doc.CanUndo && !doc.Dirty && doc.Parts.Count == 0, "small drags leave the document alone");
        EditPart thin = EditPart.FromDrag(EditPartKind.Rect, start, new PointF(53, 30), doc.Defaults, false);
        Check(thin.Bounds.Width == 3 && thin.Bounds.Height > 0, "long enough axis allows a thin shape");
        EditPart hidden = EditPart.FromDrag(EditPartKind.Rect, start, new PointF(30, 40), doc.Defaults, true, true);
        Check(doc.Add(hidden) && hidden.Kind == EditPartKind.Rect && hidden.Bounds == new RectangleF(30, 30, 20, 10) &&
            hidden.Color.IsEmpty && hidden.FillColor.ToArgb() == Color.Black.ToArgb(), "Shift hides the dragged area with a black rectangle");
        EditPart arrow = EditPart.FromDrag(EditPartKind.Arrow, start, new PointF(58, 36), doc.Defaults, true);
        Check(arrow.Start == start && Near(arrow.End, new PointF(57.071068f, 37.071068f)), "Shift snaps a new arrow and keeps its length");
    }

    private static void HitTesting()
    {
        EditDoc doc = new EditDoc(new Size(200, 100));
        EditPart rect = Shape(doc, EditPartKind.Rect);
        doc.Add(rect);
        Check(doc.HitTest(new PointF(30, 30), 1) == null && doc.HitTest(new PointF(30, 17.5f), 1) == rect &&
            doc.HitTest(new PointF(30, 17.5f), 0) == null, "unfilled rectangle hits its stroke with the supplied tolerance");
        EditPart ellipse = Shape(doc, EditPartKind.Ellipse);
        doc.Add(ellipse);
        Check(doc.HitTest(new PointF(30, 20), 0) == ellipse, "top part wins where strokes overlap");
        Check(doc.HitTest(new PointF(42, 23), 1) == ellipse && doc.HitTest(new PointF(42, 27), 1) == null,
            "ellipse stroke follows the curved edge");
        doc.SetFillColor(Color.Yellow);
        Check(doc.HitTest(new PointF(24, 30), 0) == ellipse && doc.HitTest(new PointF(12.5f, 22.5f), 0) == null,
            "ellipse fill excludes the corners of its bounding rectangle");

        EditPart triangle = Shape(doc, EditPartKind.Triangle);
        doc.Add(triangle);
        Check(doc.HitTest(new PointF(30, 35), 0) == ellipse && doc.HitTest(new PointF(39, 30), 0) == triangle,
            "triangle stroke follows its sloping sides");
        doc.SetFillColor(Color.Green);
        Check(doc.HitTest(new PointF(30, 35), 0) == triangle && doc.HitTest(new PointF(20, 26), 0) == ellipse,
            "triangle fill hits its interior");

        EditPart pen = EditPart.CreatePen(new PointF(10, 80), doc.Defaults);
        pen.AddPoint(new PointF(80, 80));
        doc.Add(pen);
        doc.Select(pen);
        Check(doc.Selected == null && doc.HitTest(new PointF(40, 80), 4) == null, "pen cannot be selected");
        EditPart copy = pen.Clone();
        pen.AddPoint(new PointF(90, 81));
        Check(copy.Points.Count == 2 && copy.Points[1] == new PointF(80, 80), "pen clone owns its points");

        EditPart line = EditPart.FromDrag(EditPartKind.Line, new PointF(10, 60), new PointF(30, 80), doc.Defaults, false);
        doc.Add(line);
        Check(doc.HitTest(new PointF(22, 68), 1) == line && doc.HitTest(new PointF(25, 65), 1) == null &&
            doc.HitTest(new PointF(32, 82), 1) == line && doc.HitTest(new PointF(33, 83), 1) == null,
            "line hits by distance to the segment and its endpoints");

        EditPart arrow = EditPart.FromDrag(EditPartKind.Arrow, new PointF(10, 10), new PointF(40, 10), doc.Defaults, false);
        Check(arrow.HitTest(new PointF(31, 14), 0), "arrow head interior is selectable beyond its shaft");
        Check(arrow.HitTest(new PointF(29.5f, 15), 1), "arrow head tolerance includes points near its base");
    }

    private static void Resizing()
    {
        EditDoc doc = new EditDoc(new Size(200, 100));
        EditPart ellipse = Shape(doc, EditPartKind.Ellipse);
        doc.Add(ellipse);
        Check(doc.HandlesOf().Length == 8 && doc.HandleAt(new PointF(29, 19), 1) == EditHandle.Top &&
            doc.HandleAt(new PointF(29, 17), 1) == EditHandle.None &&
            doc.HandleAt(new PointF(50, 40), 0) == EditHandle.BottomRight, "shapes have corner and side handles with a supplied hit size");

        EditPart original = ellipse.Clone();
        doc.BeginChange();
        doc.ResizeSelected(original, EditHandle.TopLeft, new PointF(5, 10), false);
        Check(ellipse.Bounds == new RectangleF(5, 10, 45, 30), "dragging a corner fixes the opposite corner");
        doc.ResizeSelected(original, EditHandle.TopLeft, new PointF(80, 45), false);
        Check(ellipse.Bounds == new RectangleF(50, 40, 30, 5), "dragging across the fixed corner flips both dimensions");
        doc.ResizeSelected(original, EditHandle.TopLeft, new PointF(50, 40), false);
        Check(ellipse.Bounds == new RectangleF(48, 38, 2, 2), "a resized shape has a minimum width and height");
        doc.ResizeSelected(original, EditHandle.BottomRight, new PointF(50, 60), true);
        Check(ellipse.Bounds == new RectangleF(10, 20, 80, 40), "Shift keeps the original ratio throughout a corner drag");
        doc.ResizeSelected(original, EditHandle.Left, new PointF(60, 80), true);
        Check(ellipse.Bounds == new RectangleF(50, 20, 10, 20), "a side handle flips one dimension and ignores Shift");

        EditPart thin = EditPart.FromDrag(EditPartKind.Rect, new PointF(10, 20), new PointF(30, 21), doc.Defaults, false);
        doc.Add(thin);
        original = thin.Clone();
        doc.BeginChange();
        doc.ResizeSelected(original, EditHandle.Right, new PointF(50, 21), false);
        Check(thin.Bounds == new RectangleF(10, 19.5f, 40, 2), "a side drag preserves the midpoint of the fixed edge of a thin shape");

        EditPart arrow = EditPart.FromDrag(EditPartKind.Arrow, new PointF(0, 0), new PointF(20, 20), doc.Defaults, false);
        doc.Add(arrow);
        original = arrow.Clone();
        doc.BeginChange();
        doc.ResizeSelected(original, EditHandle.End, new PointF(8, 6), true);
        Check(doc.HandlesOf().Length == 2 && doc.HandleAt(new PointF(0, 0), 1) == EditHandle.Start &&
            arrow.Start == new PointF(0, 0) && Near(arrow.End, new PointF(7.071068f, 7.071068f)),
            "dragging the arrow's end with Shift fixes the start and snaps diagonally");
        doc.ResizeSelected(original, EditHandle.Start, new PointF(10, 25), false);
        Check(arrow.Start == new PointF(10, 25) && arrow.End == new PointF(20, 20), "dragging the start fixes the end");
    }

    private static void Moving()
    {
        EditDoc doc = new EditDoc(new Size(100, 80));
        EditPart rect = Shape(doc, EditPartKind.Rect);
        doc.Add(rect);
        EditPart original = rect.Clone();
        doc.BeginChange();
        doc.MoveSelected(original, -500, 500);
        Check(RectangleF.Intersect(rect.Bounds, new RectangleF(0, 0, 100, 80)) == new RectangleF(0, 72, 8, 8),
            "a moved shape keeps eight pixels visible at the left and bottom");
        doc.MoveSelected(original, 500, -500);
        Check(RectangleF.Intersect(rect.Bounds, new RectangleF(0, 0, 100, 80)) == new RectangleF(92, 0, 8, 8),
            "a moved shape keeps eight pixels visible at the right and top");
        doc.MoveSelected(original, 2, 3);
        Check(rect.Bounds == new RectangleF(12, 23, 40, 20), "movement resumes from the drag origin after hitting a limit");

        EditPart text = EditPart.CreateText(new PointF(30, 30), "i", doc.Defaults);
        text.SetTextSize(new SizeF(5, 20));
        doc.Add(text);
        original = text.Clone();
        doc.BeginChange();
        doc.MoveSelected(original, 500, 500);
        Check(text.Bounds == new RectangleF(95, 72, 5, 20), "a narrow part keeps its full width visible");
    }

    private static void History()
    {
        EditDoc doc = new EditDoc(new Size(200, 100));
        Check(!doc.Dirty && !doc.Undo() && !doc.Redo(), "new document is clean with empty history");
        EditPart rect = Shape(doc, EditPartKind.Rect);
        doc.Add(rect);
        Check(doc.Dirty, "placing makes the document dirty");
        doc.MarkClean();
        Check(!doc.Dirty, "save or copy marks the document clean");

        EditPart original = rect.Clone();
        doc.BeginChange();
        doc.MoveSelected(original, 2, 1);
        doc.MoveSelected(original, 5, 5);
        original = rect.Clone();
        doc.BeginChange();
        doc.ResizeSelected(original, EditHandle.Right, new PointF(70, 35), false);
        doc.ResizeSelected(original, EditHandle.Right, new PointF(75, 35), false);
        Color before = rect.Color;
        doc.SetColor(Color.Red);
        doc.DeleteSelected();
        doc.MarkClean();
        Check(doc.Undo() && doc.Dirty && doc.Selected == null && doc.Parts.Count == 1 && doc.Parts[0].Color == Color.Red,
            "undo restores a deletion, deselects, and makes the document dirty");
        Check(doc.Undo() && doc.Parts[0].Color == before, "undo restores the previous color");
        Check(doc.Undo() && doc.Parts[0].Bounds == new RectangleF(15, 25, 40, 20), "undo groups one resize drag");
        Check(doc.Undo() && doc.Parts[0].Bounds == new RectangleF(10, 20, 40, 20), "undo groups one move drag");
        Check(doc.Undo() && doc.Parts.Count == 0 && !doc.Undo(), "undo restores the initially empty part list");
        Check(doc.Redo() && doc.Parts[0].Bounds == new RectangleF(10, 20, 40, 20) &&
            doc.Redo() && doc.Parts[0].Bounds == new RectangleF(15, 25, 40, 20) &&
            doc.Redo() && doc.Parts[0].Bounds == new RectangleF(15, 25, 60, 20), "redo restores placement, movement, and resizing in order");
        doc.Select(doc.Parts[0]);
        doc.MarkClean();
        Check(doc.Redo() && doc.Dirty && doc.Selected == null && doc.Parts[0].Color == Color.Red &&
            doc.Redo() && doc.Parts.Count == 0 && !doc.Redo(), "redo reapplies color and deletion, deselects, and makes the document dirty");
        doc.Undo();
        doc.Select(doc.Parts[0]);
        doc.SetColor(Color.Blue);
        Check(!doc.Redo() && doc.Parts[0].Color == Color.Blue, "a new edit discards redo");
    }

    // 消しゴム(H29): ペンは触れた所だけ, ほかは丸ごと. 1回のドラッグは元に戻す1回
    private static void Eraser()
    {
        EditDoc doc = new EditDoc(new Size(200, 100));
        EditPart pen = EditPart.CreatePen(new PointF(10, 50), doc.Defaults);
        pen.AddPoint(new PointF(190, 50)); // 2点だけの長い線. 間を細かく分けて切れるか
        doc.Add(pen);
        doc.BeginChange();
        Check(doc.EraseAt(new PointF(100, 50), 8), "erasing the middle of a pen line changes the document");
        doc.EndChange();
        Check(doc.Parts.Count == 2 && doc.Parts.All(x => x.Kind == EditPartKind.Pen && x.Color == pen.Color && x.StrokeWidth == pen.StrokeWidth),
            "a pen line is split into two lines with the same style");
        RectangleF left = doc.Parts[0].Bounds, right = doc.Parts[1].Bounds;
        Check(Near(left.Left, 10) && left.Right < 90 && left.Right > 80 && right.Left > 110 && right.Left < 120 && Near(right.Right, 190),
            "the gap is the eraser radius plus half the stroke width on each side");
        Check(doc.Undo() && doc.Parts.Count == 1 && doc.Parts[0].Points.Count == 2, "undo brings back the whole line");

        doc.BeginChange();
        Check(!doc.EraseAt(new PointF(100, 70), 8), "missing the line changes nothing");
        foreach (float x in new[] { 60f, 64f, 68f }) doc.EraseAt(new PointF(x, 52), 8);
        doc.EndChange();
        Check(doc.Parts.Count == 2 && doc.Undo() && doc.Parts.Count == 1 && doc.Parts[0].Points.Count == 2 &&
            doc.Undo() && doc.Parts.Count == 0, "several erase points in one drag are undone at once (the next undo removes the line)");

        EditDoc shapes = new EditDoc(new Size(200, 100));
        EditPart rect = EditPart.FromDrag(EditPartKind.Rect, new PointF(20, 20), new PointF(80, 80), shapes.Defaults, false);
        EditPart arrow = EditPart.FromDrag(EditPartKind.Arrow, new PointF(100, 10), new PointF(180, 10), shapes.Defaults, false);
        EditPart text = EditPart.CreateText(new PointF(100, 40), "ab", shapes.Defaults);
        EditPart hidden = EditPart.FromDrag(EditPartKind.Rect, new PointF(120, 70), new PointF(160, 90), shapes.Defaults, true, true);
        shapes.Add(rect); shapes.Add(arrow); shapes.Add(text); shapes.Add(hidden);
        shapes.Select(rect);
        shapes.BeginChange();
        Check(!shapes.EraseAt(new PointF(50, 50), 8) && shapes.Parts.Count == 4, "the inside of an unfilled rectangle is not touched");
        Check(shapes.EraseAt(new PointF(50, 26), 8) && !shapes.Parts.Contains(rect) && shapes.Selected == null,
            "touching the edge removes the whole rectangle and clears the selection");
        Check(shapes.EraseAt(new PointF(140, 13), 8) && !shapes.Parts.Contains(arrow), "an arrow is removed whole");
        Check(shapes.EraseAt(new PointF(98, 45), 8) && !shapes.Parts.Contains(text), "text is touched within the radius of its box");
        Check(shapes.EraseAt(new PointF(140, 80), 8) && shapes.Parts.Count == 0, "the Shift black rectangle is removed by its inside");
        shapes.EndChange();
        Check(shapes.Dirty && shapes.Undo() && shapes.Parts.Count == 4, "one undo restores everything erased in the drag");
    }

    // 文字のサイズの入力欄(H32): 6〜200の整数だけ
    private static void FontSizeInput()
    {
        float size;
        Check(EditDefaults.TryParseFontSize("40", out size) && size == 40 && EditDefaults.TryParseFontSize(" 6 ", out size) && size == 6 &&
            EditDefaults.TryParseFontSize("200", out size) && size == 200, "font size accepts integers from 6 to 200");
        Check(!EditDefaults.TryParseFontSize("5", out size) && !EditDefaults.TryParseFontSize("201", out size) &&
            !EditDefaults.TryParseFontSize("abc", out size) && !EditDefaults.TryParseFontSize("24.5", out size) &&
            !EditDefaults.TryParseFontSize("-10", out size) && !EditDefaults.TryParseFontSize("", out size) &&
            !EditDefaults.TryParseFontSize(null, out size), "font size rejects out of range, decimals, signs and text");
    }

    // 太さは道具ごとに覚える(H32)
    private static void WidthsPerTool()
    {
        EditDoc doc = new EditDoc(new Size(200, 100));
        doc.SetStrokeWidth(EditPartKind.Pen, 8);
        EditPart pen = EditPart.CreatePen(new PointF(10, 10), doc.Defaults);
        Check(pen.StrokeWidth == 8 && Shape(doc, EditPartKind.Rect).StrokeWidth == 4 &&
            EditPart.FromDrag(EditPartKind.Line, new PointF(0, 0), new PointF(50, 50), doc.Defaults, false).StrokeWidth == 4,
            "changing the pen width leaves other tools at their own width");
        doc.SetStrokeWidth(EditPartKind.Rect, 2);
        Check(Shape(doc, EditPartKind.Rect).StrokeWidth == 2 && Shape(doc, EditPartKind.Ellipse).StrokeWidth == 4 &&
            EditPart.CreatePen(new PointF(10, 10), doc.Defaults).StrokeWidth == 8, "each shape tool keeps its own width");
        EditPart rect = Shape(doc, EditPartKind.Rect);
        doc.Add(rect);
        doc.SetStrokeWidth(EditPartKind.Rect, 8);
        Check(rect.StrokeWidth == 8 && doc.Defaults.StrokeWidthOf(EditPartKind.Rect) == 2,
            "with a part selected, the width changes the part and not the tool");
    }

    // 塗りは次の1つだけ. 2つ目からの図形はいつも塗りなし
    private static void FillDoesNotStick()
    {
        EditDoc doc = new EditDoc(new Size(200, 100));
        Check(doc.Defaults.FillColor.IsEmpty && Shape(doc, EditPartKind.Rect).FillColor.IsEmpty, "shapes start unfilled");
        doc.SetFillColor(Color.Yellow);
        EditPart first = Shape(doc, EditPartKind.Rect);
        doc.Add(first);
        Check(first.FillColor == Color.Yellow, "fill chosen with no selection applies to the next shape");
        doc.Select(null);
        EditPart second = Shape(doc, EditPartKind.Ellipse);
        doc.Add(second);
        Check(second.FillColor.IsEmpty && doc.Defaults.FillColor.IsEmpty, "the shape after that is unfilled again");

        doc.Select(first);
        doc.SetFillColor(Color.Green);
        doc.Select(null);
        EditPart third = Shape(doc, EditPartKind.Triangle);
        Check(first.FillColor == Color.Green && third.FillColor.IsEmpty, "changing the fill of a selected shape does not change the next shape");

        doc.SetFillColor(Color.Red);
        EditPart pen = EditPart.CreatePen(new PointF(10, 80), doc.Defaults);
        pen.AddPoint(new PointF(80, 80));
        doc.Add(pen);
        Check(Shape(doc, EditPartKind.Rect).FillColor.IsEmpty, "a pending fill is dropped when a non-shape is placed first");

        doc.SetFillColor(Color.Red);
        EditPart hidden = EditPart.FromDrag(EditPartKind.Rect, new PointF(0, 0), new PointF(20, 30), doc.Defaults, true, true);
        doc.Add(hidden);
        Check(hidden.FillColor.ToArgb() == Color.Black.ToArgb() && Shape(doc, EditPartKind.Rect).FillColor.IsEmpty,
            "a Shift rectangle stays black and also uses up the pending fill");
        Check(doc.Undo() && Shape(doc, EditPartKind.Rect).FillColor.IsEmpty, "undo does not bring back a used fill");
    }

    private static void StylesAndText()
    {
        EditDoc doc = new EditDoc(new Size(200, 100), 1.25f);
        Check(doc.Defaults.StrokeWidths.SequenceEqual(new[] { 3, 5, 10 }) &&
            doc.Defaults.FontSizes.SequenceEqual(new[] { 18, 23, 30, 40, 60, 80 }), "choices are rounded to image pixels for the monitor scale");
        doc.SetColor(Color.Red);
        doc.SetFillColor(Color.Yellow);
        doc.SetStrokeWidth(EditPartKind.Rect, 10);
        doc.SetFontSize(40);
        EditPart rect = Shape(doc, EditPartKind.Rect);
        Check(rect.Color == Color.Red && rect.FillColor == Color.Yellow && rect.StrokeWidth == 10 && !doc.Dirty,
            "changes with no selection apply to the next placement");
        doc.Add(rect);
        doc.SetColor(Color.Blue);
        doc.SetStrokeWidth(EditPartKind.Rect, 3);
        doc.SetFillColor(Color.Green);
        Check(rect.Color == Color.Blue && rect.FillColor == Color.Green && rect.StrokeWidth == 3 &&
            Shape(doc, EditPartKind.Rect).Color == Color.Red, "style changes affect the selected part and preserve placement defaults");
        EditPart hidden = EditPart.FromDrag(EditPartKind.Rect, new PointF(0, 0), new PointF(20, 30), doc.Defaults, true, true);
        doc.Add(hidden);
        doc.SetColor(Color.Green);
        Check(hidden.Color.IsEmpty && hidden.FillColor == Color.Green, "color changes the fill of a shape without a stroke");

        EditPart text = EditPart.CreateText(new PointF(70, 10), "a\r\nbbb\n", doc.Defaults);
        doc.Add(text);
        Check(Near(text.Bounds.Width, 72) && Near(text.Bounds.Height, 168) && doc.HandlesOf().Length == 0,
            "unmeasured text uses the longest line and counts a trailing newline");
        text.SetTextSize(new SizeF(40, 50));
        Check(doc.HitTest(new PointF(85, 35), 0) == text && doc.HitTest(new PointF(111, 35), 4) == null,
            "measured text uses its measured rectangle for hits");
        doc.SetText("bb");
        doc.SetFontSize(20);
        Check(text.Text == "bb" && Near(text.Bounds.Width, 24) && Near(text.Bounds.Height, 28),
            "editing text and changing size refresh the estimate");
        Check(doc.Undo() && doc.Parts[2].FontSize == 40 && doc.Parts[2].Text == "bb" &&
            doc.Undo() && doc.Parts[2].Text == "a\r\nbbb\n" && doc.Parts[2].Bounds.Size == new SizeF(40, 50),
            "undo restores text size and content, including the measured rectangle");
        EditPart symbol = EditPart.CreateText(new PointF(70, 10), "\U0001F600", doc.Defaults);
        Check(Near(symbol.Bounds.Width, 24), "the text estimate treats a surrogate pair as one character");
    }

    private static void ViewAndWindow()
    {
        RectangleF stage = new RectangleF(10, 20, 400, 300);
        EditView view = new EditView(stage, new Size(800, 400));
        Check(view.FitScale == 0.5f && view.ImageRect == new RectangleF(10, 70, 400, 200), "initial fit centers a downscaled image");
        view.Pan(-10, -100);
        Check(view.ImageRect == new RectangleF(10, 70, 400, 200), "pan keeps the smaller axis centered");
        PointF cursor = new PointF(160, 170);
        PointF anchor = view.ToImage(cursor);
        view.Zoom(cursor, 1);
        Check(view.Scale == 0.625f && Near(view.ToImage(cursor), anchor) && Near(view.ToScreen(anchor), cursor),
            "the wheel zooms by one step and preserves the cursor anchor");
        view.Pan(-10000, 10000);
        Check(view.ImageRect == new RectangleF(-90, 45, 500, 250), "pan clamps a larger axis and centers a smaller axis");
        view.Zoom(cursor, 100);
        Check(view.Scale == 4, "zoom stops at four times image size");
        view.Pan(10000, -10000);
        Check(view.ImageRect.Left == stage.Left && view.ImageRect.Bottom == stage.Bottom, "both axes clamp once the image is larger");
        view.Zoom(cursor, -100);
        Check(Near(view.Scale, 0.5f) && Near(view.ImageRect.Left, 10) && Near(view.ImageRect.Top, 70) &&
            Near(view.ImageRect.Width, 400) && Near(view.ImageRect.Height, 200), "zoom stops at fit when fit is above the floor");
        view = new EditView(stage, new Size(10000, 10000));
        Check(Near(view.Scale, 0.03f), "opening fits even a very large image");
        view.Zoom(cursor, -100);
        Check(Near(view.Scale, 0.03f), "zooming out below the lower limit does not enlarge a very large image");
        view.Zoom(cursor, 100);
        Check(view.Scale == 4, "zooming in from below one tenth remains available");
        view.Zoom(cursor, -100);
        Check(Near(view.Scale, 0.1f), "after zooming in, the lower limit becomes one tenth");
        view = new EditView(stage, new Size(100, 200));
        Check(view.ImageRect == new RectangleF(160, 70, 100, 200), "fit does not enlarge a smaller image");

        view = new EditView(new RectangleF(10, 20, 400, 300), new Size(800, 400));
        view.SetStage(new RectangleF(0, 0, 1000, 800));
        Check(view.FitScale == 1f && view.Scale == 1f && view.ImageRect == new RectangleF(100, 200, 800, 400),
            "enlarging the stage of an unzoomed view grows the image up to actual size and centers it");
        view.SetStage(new RectangleF(0, 0, 200, 300));
        Check(view.FitScale == 0.25f && view.Scale == 0.25f && view.ImageRect == new RectangleF(0, 100, 200, 100),
            "shrinking the stage of an unzoomed view shrinks the image");
        view = new EditView(new RectangleF(10, 20, 400, 300), new Size(4000, 2000));
        view.Zoom(new PointF(160, 170), 8);
        float zoomed = view.Scale;
        PointF middle = view.ToImage(new PointF(210, 170));
        view.SetStage(new RectangleF(0, 0, 600, 500));
        Check(view.Scale == zoomed && Near(view.ToImage(new PointF(300, 250)), middle),
            "a zoomed view keeps its scale and the image point at the stage center");
        view.SetStage(new RectangleF(5, 5, 300, 200));
        Check(view.Scale == zoomed && Near(view.ToImage(new PointF(155, 105)), middle),
            "shrinking the stage of a zoomed view keeps the center point too");

        Rectangle workArea = new Rectangle(-1000, 100, 1001, 703);
        Rectangle center = new Rectangle(-800, 240, 601, 422);
        Check(EditLayout.PlaceWindow(workArea, 0, 1) == center, "window is rounded to sixty percent and centered on its monitor");
        Check(EditLayout.PlaceWindow(workArea, 2, 1.5f) == new Rectangle(-728, 312, 601, 422),
            "each open window adds a scaled offset to both axes");
        Check(EditLayout.PlaceWindow(workArea, 4, 1.5f) == center, "cascade returns to center if its offset would leave the work area");
    }

    private static void ClickDoesNotChangeHistory()
    {
        EditDoc doc = new EditDoc(new Size(100, 100));
        EditPart part = Shape(doc, EditPartKind.Rect);
        doc.Add(part);
        doc.SetColor(Color.Red);
        doc.Undo();
        doc.Select(doc.Parts[0]);
        doc.MarkClean();
        EditPart original = doc.Selected.Clone();
        Check(doc.CanRedo, "setup has a redo entry");
        doc.BeginChange();
        doc.MoveSelected(original, 0, 0);
        doc.EndChange();
        Check(!doc.Dirty && doc.CanRedo, "selecting and releasing without movement leaves history and dirty state unchanged");
    }

    private static void PenClickAndOutsidePoints()
    {
        EditDoc doc = new EditDoc(new Size(100, 100));
        EditPart dot = EditPart.CreatePen(new PointF(50, 50), doc.Defaults);
        Check(doc.Add(dot) && doc.Undo() && doc.Parts.Count == 0 && doc.Redo() && doc.Parts.Count == 1,
            "a one point pen click is one undoable part");
        EditPart pen = EditPart.CreatePen(new PointF(10, -12), doc.Defaults);
        pen.AddPoint(new PointF(90, -12));
        Check(pen.Points.Count == 2 && pen.Points[0].Y == -12 && pen.Points[1].Y == -12,
            "pen points outside the image are retained without clamping");
    }

    // 矢印の線は, 先の三角の付け根の真ん中(始点と終点を結ぶ線の上)で終わる
    private static void ArrowShaft()
    {
        EditDoc doc = new EditDoc(new Size(200, 200));
        EditPart arrow = EditPart.FromDrag(EditPartKind.Arrow, new PointF(10, 10), new PointF(110, 60), doc.Defaults, false);
        PointF end = arrow.ArrowShaftEnd();
        PointF[] head = arrow.ArrowHeadPoints();
        float dx = 100, dy = 50;
        float cross = (end.X - 10) * dy - (end.Y - 10) * dx;
        Check(Math.Abs(cross) < 0.01f, "arrow shaft ends on the line from start to end");
        Check(Near(end, new PointF((head[1].X + head[2].X) / 2, (head[1].Y + head[2].Y) / 2)), "arrow shaft ends at the middle of the head base");
        float back = (float)Math.Sqrt((110 - end.X) * (110 - end.X) + (60 - end.Y) * (60 - end.Y));
        Check(Near(back, Math.Max(arrow.StrokeWidth * 3, 10)), "arrow shaft stops one head length before the tip");
    }

    private static int Main()
    {
        Placement();
        HitTesting();
        Resizing();
        Moving();
        History();
        StylesAndText();
        FillDoesNotStick();
        WidthsPerTool();
        FontSizeInput();
        Eraser();
        ViewAndWindow();
        ClickDoesNotChangeHistory();
        PenClickAndOutsidePoints();
        ArrowShaft();
        Console.WriteLine(fail == 0 ? "ALL PASS" : fail + " FAILED");
        return fail == 0 ? 0 : 1;
    }
}
