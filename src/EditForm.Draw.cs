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
            // 台の地と画像は, 倍率と位置が変わったときだけ描き直す. 縮めた画像を高い品質で毎回描くと,
            // ドラッグ中に描くのが追いつかず, 線や図形がカーソルから遅れて付いてくるため.
            Bitmap layer = StageLayer(imageRect);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(layer, new Rectangle(stage.Location, layer.Size), 0, 0, layer.Width, layer.Height, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;

            GraphicsState imageState = g.Save();
            using (Matrix transform = new Matrix(view.Scale, 0, 0, view.Scale, imageRect.Left, imageRect.Top))
                g.Transform = transform;
            g.SetClip(new Rectangle(Point.Empty, doc.ImageSize), CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            EditRender.Draw(g, doc, editingText);
            if (preview != null) EditRender.DrawPart(g, preview);
            g.Restore(imageState);

            if (doc.Selected != null && doc.Selected != editingText) DrawSelection(g);
            if (eraserRingAt.HasValue) DrawEraserReach(g, eraserRingAt.Value);
            DrawTextEntry(g);
            g.Restore(state);
        }

        // 消しゴムが届く広さの輪(H31). 乗せている間もこすっている間も同じ輪を出す. 白い縁と濃い線で, 明るい所でも暗い所でも見える.
        private void DrawEraserReach(Graphics g, Point center)
        {
            float r = EraserRadii96[eraserSize] * UiScale;
            RectangleF circle = new RectangleF(center.X - r, center.Y - r, r * 2, r * 2);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(46, Color.White)))
            using (Pen halo = new Pen(Color.White, 2.6f * UiScale))
            using (Pen ink = new Pen(Theme.Text, 1.1f * UiScale))
            {
                g.FillEllipse(veil, circle);
                g.DrawEllipse(halo, circle);
                g.DrawEllipse(ink, circle);
            }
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

            // つまみ(H24): クレイ色で塗った丸に白い縁(draw.io風). 線と矢印の両端は少し大きくし, 中に白い輪.
            // つかんでいるつまみは一回り大きくする. 当たりの広さ(HandleAt)は変えない.
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (SolidBrush fill = new SolidBrush(Theme.Accent))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            using (Pen rim = new Pen(Color.White, 1.5f * UiScale))
            using (Pen ring = new Pen(Color.White, UiScale))
            {
                foreach (EditHandlePoint handle in doc.HandlesOf())
                {
                    PointF p = view.ToScreen(handle.Position);
                    bool end = handle.Handle == EditHandle.Start || handle.Handle == EditHandle.End;
                    bool active = drag == DragKind.Resize && handle.Handle == dragHandle;
                    float r = (end || active ? 6 : 5) * UiScale;
                    g.FillEllipse(shadow, p.X - r, p.Y - r + 0.6f * UiScale, r * 2, r * 2);
                    g.FillEllipse(fill, p.X - r, p.Y - r, r * 2, r * 2);
                    g.DrawEllipse(rim, p.X - r, p.Y - r, r * 2, r * 2);
                    if (end)
                    {
                        float inner = 3 * UiScale;
                        g.DrawEllipse(ring, p.X - inner, p.Y - inner, inner * 2, inner * 2);
                    }
                }
            }
        }

        private Bitmap stageLayer;
        private RectangleF stageLayerImageRect;

        // 台の地, 画像, 画像の縁の線を描いた絵. 台の大きさか画像の倍率・位置が変わったら作り直す.
        private Bitmap StageLayer(RectangleF imageRect)
        {
            if (stageLayer != null && stageLayer.Size == stage.Size && stageLayerImageRect == imageRect) return stageLayer;
            if (stageLayer == null || stageLayer.Size != stage.Size)
            {
                if (stageLayer != null) stageLayer.Dispose();
                stageLayer = new Bitmap(stage.Width, stage.Height, PixelFormat.Format32bppPArgb);
            }
            stageLayerImageRect = imageRect;

            using (Graphics g = Graphics.FromImage(stageLayer))
            {
                g.PageUnit = GraphicsUnit.Pixel;
                g.TranslateTransform(-stage.Left, -stage.Top);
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
            }
            return stageLayer;
        }

        private void Redraw()
        {
            Invalidate(stage);
            UpdateToolbar();
        }
    }
}
