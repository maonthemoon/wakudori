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
            Cursor made = CreatePenCursor(color);
            if (made == null) return Cursors.Cross; // 作れなければ前の十字
            DisposePenCursor();
            penCursor = made;
            penCursorColor = color;
            return penCursor;
        }

        private Cursor CreatePenCursor(Color color)
        {
            float k = UiScale;
            int size = Math.Max(16, (int)Math.Ceiling(24 * k));
            // ペン先(描く点)を絵の左下に置く. 形はモック(dev/mock-src/edit-pen-cursor.html)のB.
            PointF tip = new PointF(2 * k, size - 3 * k);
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
                        g.TranslateTransform(tip.X, tip.Y);
                        g.ScaleTransform(k, k);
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
                    }
                    hIcon = bmp.GetHicon();
                }
                IconInfo info;
                if (!GetIconInfo(hIcon, out info)) return null;
                try
                {
                    info.fIcon = false;
                    info.xHotspot = (int)Math.Round(tip.X);
                    info.yHotspot = (int)Math.Round(tip.Y);
                    IntPtr handle = CreateIconIndirect(ref info);
                    if (handle == IntPtr.Zero) return null;
                    penCursorHandle = handle;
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
                Program.LogError("CreatePenCursor", ex);
                return null;
            }
            finally
            {
                if (hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(hIcon);
            }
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
