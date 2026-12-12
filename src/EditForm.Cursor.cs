using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Wakudori
{
    // ペンの道具のカーソル(H28): ペンの絵. ペン先が線の引かれる点で, 先は今の色で塗る.
    internal sealed partial class EditForm
    {
        private Cursor penCursor;
        private IntPtr penCursorHandle;
        private Color penCursorColor;

        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("user32.dll")]
        private static extern bool GetIconInfo(IntPtr hIcon, out IconInfo info);
        [DllImport("user32.dll")]
        private static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("user32.dll")]
        private static extern bool DestroyCursor(IntPtr hCursor);

        // 今の色のペンのカーソル. 色が変わったら作り直す.
        private Cursor PenCursor()
        {
            Color color = doc.Defaults.Color;
            if (penCursor != null && penCursorColor.ToArgb() == color.ToArgb()) return penCursor;
            IntPtr handle;
            Cursor made = CreatePenCursor(color, out handle);
            if (made == null) return Cursors.Cross; // 作れなければ前の十字
            DisposePenCursor(); // 前のカーソルとそのハンドルを消してから, 新しいハンドルを持つ
            penCursor = made;
            penCursorHandle = handle;
            penCursorColor = color;
            return penCursor;
        }

        private Cursor CreatePenCursor(Color color, out IntPtr handle)
        {
            float k = UiScale;
            int size = Math.Max(16, (int)Math.Ceiling(24 * k));
            // ペン先(描く点)を絵の左下に置く. 形はモック(dev/mock-src/edit-pen-cursor.html)のB.
            PointF tip = new PointF(2 * k, size - 3 * k);
            return CreateCursor(size, tip, "CreatePenCursor", out handle, delegate(Graphics g)
            {
                PointF[] body = { new PointF(0, 0), new PointF(2, -6), new PointF(13, -17), new PointF(17, -13), new PointF(6, -2) };
                PointF[] nib = { new PointF(0, 0), new PointF(2, -6), new PointF(6, -2) };
                using (Pen outline = new Pen(Theme.Text, 1.2f) { LineJoin = LineJoin.Round })
                using (Pen thin = new Pen(Theme.Text, 1f) { LineJoin = LineJoin.Round })
                using (SolidBrush white = new SolidBrush(Color.White))
                using (SolidBrush ink = new SolidBrush(color))
                {
                    g.FillPolygon(white, body);
                    g.DrawPolygon(outline, body);
                    g.FillPolygon(ink, nib);
                    g.DrawPolygon(thin, nib);
                    g.DrawLine(thin, 11, -15, 15, -11);
                }
            });
        }

        // 絵をdrawで描き(原点がhotspot, 拡大率100%の座標), hotspotの位置のカーソルにする. 作れなければnull.
        private Cursor CreateCursor(int size, PointF hotspot, string name, out IntPtr cursorHandle, Action<Graphics> draw)
        {
            cursorHandle = IntPtr.Zero;
            float k = UiScale;
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                using (Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        g.TranslateTransform(hotspot.X, hotspot.Y);
                        g.ScaleTransform(k, k);
                        draw(g);
                    }
                    hIcon = bmp.GetHicon();
                }
                IconInfo info;
                if (!GetIconInfo(hIcon, out info)) return null;
                try
                {
                    info.fIcon = false;
                    info.xHotspot = (int)Math.Round(hotspot.X);
                    info.yHotspot = (int)Math.Round(hotspot.Y);
                    IntPtr handle = CreateIconIndirect(ref info);
                    if (handle == IntPtr.Zero) return null;
                    cursorHandle = handle;
                    return new Cursor(handle);
                }
                finally
                {
                    if (info.hbmMask != IntPtr.Zero) NativeMethods.DeleteObject(info.hbmMask);
                    if (info.hbmColor != IntPtr.Zero) NativeMethods.DeleteObject(info.hbmColor);
                }
            }
            catch (Exception ex)
            {
                Program.LogError(name, ex);
                return null;
            }
            finally
            {
                if (hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(hIcon);
            }
        }

        // 消しゴムのカーソル(H29). 色によらないので1回だけ作る. 形はモック(dev/mock-src/edit-eraser.html)のB.
        private Cursor eraserCursor;
        private IntPtr eraserCursorHandle;
        private bool eraserCursorFailed;

        private Cursor EraserCursor()
        {
            if (eraserCursor != null) return eraserCursor;
            if (eraserCursorFailed) return Cursors.Cross;
            float k = UiScale;
            int size = Math.Max(16, (int)Math.Ceiling(24 * k));
            // 帯の消しゴムのボタンと同じ形を1.25倍にする(モックのB). ゴムの端の真ん中が消す点で, 絵は右上へ伸びる.
            PointF tip = new PointF(4 * k, size - 5 * k);
            eraserCursor = CreateCursor(size, tip, "CreateEraserCursor", out eraserCursorHandle, delegate(Graphics g)
            {
                g.ScaleTransform(1.25f, 1.25f);
                g.TranslateTransform(-4.3f, -11.6f); // ボタンの絵の16×16の座標で, ゴムの端の真ん中
                DrawEraserShape(g, true);
            });
            if (eraserCursor == null) eraserCursorFailed = true;
            return eraserCursor ?? Cursors.Cross;
        }

        // 帯の消しゴムのボタンと同じ形(16×16の座標). 白地にピンクのゴム. haloなら外側に白い縁(暗い所でも見えるよう)
        private static readonly PointF[] EraserBody = { new PointF(6.2f, 13.5f), new PointF(2.4f, 9.7f), new PointF(8.9f, 3.2f), new PointF(12.7f, 7f) };
        private static readonly PointF[] EraserRubber = { new PointF(6.2f, 13.5f), new PointF(2.4f, 9.7f), new PointF(5.3f, 6.8f), new PointF(9.1f, 10.6f) };

        private static void DrawEraserShape(Graphics g, bool halo, float line = 1.1f)
        {
            using (Pen white3 = new Pen(Color.White, 3f) { LineJoin = LineJoin.Round })
            using (Pen outline = new Pen(Theme.Text, line) { LineJoin = LineJoin.Round })
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush pink = new SolidBrush(Color.FromArgb(0xF4, 0xA3, 0xA0)))
            {
                if (halo) g.DrawPolygon(white3, EraserBody);
                g.FillPolygon(white, EraserBody);
                g.FillPolygon(pink, EraserRubber);
                g.DrawPolygon(outline, EraserRubber);
                g.DrawPolygon(outline, EraserBody);
            }
        }

        // 消しゴムの絵を, centerを中心にk倍で描く(大きさの選択肢. H31). 線の太さは倍率によらずlineにする
        private static void DrawEraserGlyph(Graphics g, PointF center, float k, float line)
        {
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(center.X, center.Y);
            g.ScaleTransform(k, k);
            g.TranslateTransform(-7.55f, -8.35f); // 絵の真ん中
            DrawEraserShape(g, false, line / k);
            g.Restore(state);
        }

        private void DisposeEraserCursor()
        {
            if (eraserCursor == null) return;
            if (Cursor == eraserCursor) Cursor = Cursors.Default;
            eraserCursor.Dispose();
            eraserCursor = null;
            if (eraserCursorHandle != IntPtr.Zero) DestroyCursor(eraserCursorHandle);
            eraserCursorHandle = IntPtr.Zero;
        }

        private void DisposePenCursor()
        {
            if (penCursor == null) return;
            IntPtr old = penCursorHandle;
            if (Cursor == penCursor) Cursor = Cursors.Default;
            penCursor.Dispose();
            penCursor = null;
            penCursorHandle = IntPtr.Zero;
            if (old != IntPtr.Zero) DestroyCursor(old);
        }
    }
}
