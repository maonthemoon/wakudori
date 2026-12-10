using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Wakudori
{
    internal sealed partial class EditForm
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.PageUnit = GraphicsUnit.Pixel;
            if (e.ClipRectangle.IntersectsWith(toolbar)) DrawToolbar(g);
            if (e.ClipRectangle.IntersectsWith(stage)) DrawStage(g);
            base.OnPaint(e); // 窓の外周に1pxの線を引く
        }

        private void DrawStage(Graphics g)
        {
            RectangleF imageRect = view.ImageRect;
            GraphicsState state = g.Save();
            g.SetClip(stage, CombineMode.Intersect);
            using (SolidBrush bg = new SolidBrush(Theme.BgMuted)) g.FillRectangle(bg, stage);

            // 補間で画像の端の外を参照するときは, 端のピクセルを延ばす.
            g.InterpolationMode = view.Scale < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (ImageAttributes attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(original, new[]
                {
                    imageRect.Location,
                    new PointF(imageRect.Right, imageRect.Top),
                    new PointF(imageRect.Left, imageRect.Bottom)
                }, new RectangleF(PointF.Empty, original.Size), GraphicsUnit.Pixel, attributes);
            }

            g.PixelOffsetMode = PixelOffsetMode.Default;
            using (Pen border = new Pen(Theme.Border))
                g.DrawRectangle(border, imageRect.X - 0.5f, imageRect.Y - 0.5f, imageRect.Width + 1, imageRect.Height + 1);

            GraphicsState imageState = g.Save();
            using (Matrix transform = new Matrix(view.Scale, 0, 0, view.Scale, imageRect.Left, imageRect.Top))
                g.Transform = transform;
            g.SetClip(new Rectangle(Point.Empty, doc.ImageSize), CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            EditRender.Draw(g, doc, editingText);
            if (preview != null) EditRender.DrawPart(g, preview);
            g.Restore(imageState);

            if (doc.Selected != null && doc.Selected != editingText) DrawSelection(g);
            DrawTextEntry(g);
            g.Restore(state);
        }

        private void DrawSelection(Graphics g)
        {
            RectangleF bounds = doc.Selected.Bounds;
            PointF topLeft = view.ToScreen(bounds.Location);
            float width = bounds.Width * view.Scale, height = bounds.Height * view.Scale;
            using (Pen outline = new Pen(Theme.TextTertiary, UiScale) { DashPattern = new[] { 4f, 3f } })
            {
                if (width == 0 || height == 0)
                    g.DrawLine(outline, topLeft, new PointF(topLeft.X + width, topLeft.Y + height));
                else
                    g.DrawRectangle(outline, topLeft.X, topLeft.Y, width, height);
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            float size = HandleSize96 * UiScale;
            using (Pen border = new Pen(Theme.Accent, 1.5f * UiScale))
            {
                foreach (EditHandlePoint handle in doc.HandlesOf())
                {
                    PointF p = view.ToScreen(handle.Position);
                    RectangleF box = new RectangleF(p.X - size / 2, p.Y - size / 2, size, size);
                    using (GraphicsPath path = Theme.RoundedRect(box, 1.5f * UiScale))
                    {
                        g.FillPath(Brushes.White, path);
                        g.DrawPath(border, path);
                    }
                }
            }
        }

        private void Redraw()
        {
            Invalidate(stage);
            UpdateToolbar();
        }
    }
}
