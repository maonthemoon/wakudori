using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace Wakudori
{
    internal static class EditRender
    {
        // 書き込みを画像のピクセル座標で描く. 画像と表示倍率は呼び出し側で用意する.
        public static void Draw(Graphics g, EditDoc doc, EditPart hidden = null)
        {
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            foreach (EditPart part in doc.Parts)
                if (part != hidden) DrawPart(g, part);
            g.Restore(state);
        }

        public static SizeF MeasureText(Graphics g, string text, float size)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (Font font = Theme.BodyBold(size))
            using (StringFormat format = TextFormat())
                return g.MeasureString(text, font, PointF.Empty, format);
        }

        internal static StringFormat TextFormat()
        {
            return new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces);
        }

        internal static void DrawPart(Graphics g, EditPart part)
        {
            if (part.IsShape)
            {
                DrawShape(g, part);
            }
            else if (part.Kind == EditPartKind.Text)
            {
                using (Font font = Theme.BodyBold(part.FontSize))
                using (SolidBrush ink = new SolidBrush(part.Color))
                using (StringFormat format = TextFormat())
                    g.DrawString(part.Text, font, ink, part.Start, format);
            }
            else
            {
                using (Pen pen = Stroke(part))
                {
                    if (part.Kind == EditPartKind.Pen)
                    {
                        if (part.Points.Count > 1) g.DrawLines(pen, part.Points.ToArray());
                        else DrawDot(g, part.Points[0], pen);
                    }
                    else if (part.Start == part.End) DrawDot(g, part.Start, pen);
                    else if (part.Kind == EditPartKind.Arrow) DrawArrow(g, part, pen);
                    else g.DrawLine(pen, part.Start, part.End);
                }
            }
        }

        private static Pen Stroke(EditPart part)
        {
            return new Pen(part.Color, part.StrokeWidth)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
        }

        private static void DrawShape(Graphics g, EditPart part)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                if (part.Kind == EditPartKind.Ellipse) path.AddEllipse(part.Bounds);
                else if (part.Kind == EditPartKind.Triangle) path.AddPolygon(part.TrianglePoints());
                else path.AddRectangle(part.Bounds);

                if (!part.FillColor.IsEmpty)
                    using (SolidBrush fill = new SolidBrush(part.FillColor)) g.FillPath(fill, path);
                if (!part.Color.IsEmpty)
                    using (Pen pen = Stroke(part)) g.DrawPath(pen, path);
            }
        }

        private static void DrawDot(Graphics g, PointF center, Pen pen)
        {
            float w = pen.Width;
            using (SolidBrush brush = new SolidBrush(pen.Color))
                g.FillEllipse(brush, center.X - w / 2, center.Y - w / 2, w, w);
        }

        private static void DrawArrow(Graphics g, EditPart part, Pen pen)
        {
            PointF[] head = part.ArrowHeadPoints();
            float dx = part.End.X - part.Start.X, dy = part.End.Y - part.Start.Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            PointF foot = part.ArrowShaftEnd(); // head[1]は三角の片方の角. そこまで引くと線が横にずれる
            if (length > Math.Max(pen.Width * 3, 10)) g.DrawLine(pen, part.Start, foot);
            using (SolidBrush brush = new SolidBrush(pen.Color))
                g.FillPolygon(brush, head);
        }
    }
}
