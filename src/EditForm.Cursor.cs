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

        // 消しゴムのカーソル(H29). 色によらないので1回だけ作る. 形はモック(dev/mock-src/edit-eraser.html)の案.
        private Cursor eraserCursor;
        private IntPtr eraserCursorHandle;
        private bool eraserCursorFailed;

        private Cursor EraserCursor()
        {
            if (eraserCursor != null) return eraserCursor;
            if (eraserCursorFailed) return Cursors.Cross;
            float k = UiScale;
            int size = Math.Max(16, (int)Math.Ceiling(24 * k));
            // ゴムの先の角(消す点)を絵の左下に置き, 右上へ斜めに伸ばす.
            PointF tip = new PointF(3 * k, size - 3 * k);
            eraserCursor = CreateCursor(size, tip, "CreateEraserCursor", out eraserCursorHandle, delegate(Graphics g)
            {
                g.RotateTransform(-45);
                using (GraphicsPath body = Theme.RoundedRect(new RectangleF(0, -5, 21, 10), 2))
                using (GraphicsPath rubber = Theme.RoundedRect(new RectangleF(0, -5, 8, 10), 2))
                using (Pen halo = new Pen(Color.White, 3f) { LineJoin = LineJoin.Round })
                using (Pen outline = new Pen(Theme.Text, 1.2f) { LineJoin = LineJoin.Round })
                using (Pen band = new Pen(Color.FromArgb(0x2F, 0x74, 0xD0), 1.6f))
                using (SolidBrush white = new SolidBrush(Color.White))
                using (SolidBrush pink = new SolidBrush(Color.FromArgb(0xF4, 0xA3, 0xA0)))
                {
                    g.DrawPath(halo, body); // 暗い所でも縁が見えるよう, 外側に白い縁を付ける
                    g.FillPath(white, body);
                    g.FillPath(pink, rubber);
                    g.FillRectangle(pink, 4, -5, 4, 10);
                    g.DrawLine(band, 11, -5, 11, 5);
                    g.DrawLine(band, 17, -5, 17, 5);
                    g.DrawLine(outline, 8, -5, 8, 5);
                    g.DrawPath(outline, body);
                }
            });
            if (eraserCursor == null) eraserCursorFailed = true;
            return eraserCursor ?? Cursors.Cross;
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
