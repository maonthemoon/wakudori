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

        // 消しゴムのカーソル(H31): 中心の小さな点だけ. 届く広さの輪はWakudoriが画像の上に描く(DrawEraserReach).
        // 大きな輪はWindowsのカーソルの大きさに収まらないため. 色によらないので1回だけ作る.
        private Cursor eraserCursor;
        private IntPtr eraserCursorHandle;
        private bool eraserCursorFailed;

        private Cursor EraserCursor()
        {
            if (eraserCursor != null) return eraserCursor;
            if (eraserCursorFailed) return Cursors.Cross;
            float k = UiScale;
            int size = Math.Max(16, (int)Math.Ceiling(16 * k));
            PointF center = new PointF(size / 2f, size / 2f);
            eraserCursor = CreateCursor(size, center, "CreateEraserCursor", out eraserCursorHandle, delegate(Graphics g)
            {
                using (SolidBrush ink = new SolidBrush(Theme.Text))
                using (Pen halo = new Pen(Color.White, 1f))
                {
                    g.FillEllipse(ink, -1.6f, -1.6f, 3.2f, 3.2f);
                    g.DrawEllipse(halo, -2.1f, -2.1f, 4.2f, 4.2f);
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
