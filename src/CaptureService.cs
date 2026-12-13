using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Wakudori
{
    // 保存した範囲を名前で撮る. コマンドライン(H21)と常駐への頼み(H30)で同じものを使う.
    // 戻り値はCommandLineの終了コード(0成功, 2範囲がない, 3画面の外, 4失敗).
    internal static class CaptureService
    {
        private const int SW_HIDE = 0;
        private const int SW_SHOWNA = 8;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeMethods.RECT rect);
        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        // hideWindow: 範囲に重なっていれば, 撮る間だけ隠す窓(頼んだアプリの窓). IntPtr.Zeroなら隠さない.
        // savedPath: 保存したファイル(保存しなければnull). error: 失敗の理由.
        public static int Capture(string regionName, string outPath, bool clipboard, IntPtr hideWindow,
            out string savedPath, out string error)
        {
            savedPath = null;
            error = null;
            RegionStore store = RegionStore.Load(RegionStore.DefaultPath, out error);
            if (error != null)
            {
                error = "範囲のファイルを読めません: " + error;
                return CommandLine.RegionNotFound;
            }
            SavedRegion region = store.Regions.Find(r => string.Equals(r.Name, regionName, StringComparison.Ordinal));
            if (region == null)
            {
                error = "「" + regionName + "」という名前の範囲はありません. --listで名前を確かめてください.";
                return CommandLine.RegionNotFound;
            }
            Rectangle[] monitors = Array.ConvertAll(Screen.AllScreens, s => s.Bounds);
            if (!CommandLineArgs.IsOnScreen(region.Bounds, monitors))
            {
                error = "範囲「" + regionName + "」は今の画面の外にあります. 選択画面で範囲を合わせ直してください.";
                return CommandLine.OffScreen;
            }

            Bitmap before = null;
            bool hidden;
            try
            {
                hidden = HideIfOverlapping(hideWindow, region.Bounds, out before);
            }
            catch
            {
                if (before != null) before.Dispose();
                throw;
            }
            Bitmap bmp;
            try
            {
                bmp = hidden ? CaptureWhenSettled(region.Bounds, before) : CaptureOutput.CaptureScreen(region.Bounds);
            }
            finally
            {
                // 見せるだけで前面にはしない. 前面に戻すのは頼んだアプリが自分で行う(後ろのアプリからは前面にできないため)
                if (hidden) ShowWindow(hideWindow, SW_SHOWNA);
                if (before != null) before.Dispose();
            }
            using (bmp)
            {
                if (clipboard) CaptureOutput.CopyToClipboard(bmp);
                if (outPath != null)
                {
                    savedPath = Path.GetFullPath(outPath);
                    string dir = Path.GetDirectoryName(savedPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    bmp.Save(savedPath, ImageFormat.Png);
                }
                else if (!clipboard)
                {
                    string settingsError;
                    AppSettings settings = AppSettings.Load(out settingsError);
                    savedPath = CaptureOutput.SavePng(bmp, settings.SaveDir, region.Name, DateTime.Now);
                }
            }
            return CommandLine.Ok;
        }

        // 窓が見えていて範囲に重なっていれば, 隠す前の範囲の絵(before)を撮ってから隠す. 隠したらtrue.
        // 頼んだアプリはWM_COPYDATAの返事を待つ間も送られたメッセージは処理するので, 別のプロセスの窓でもShowWindowで隠せる.
        private static bool HideIfOverlapping(IntPtr window, Rectangle bounds, out Bitmap before)
        {
            before = null;
            if (window == IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window)) return false;
            NativeMethods.RECT r;
            if (!GetWindowRect(window, out r)) return false;
            if (!Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom).IntersectsWith(bounds)) return false;
            before = CaptureOutput.CaptureScreen(bounds);
            ShowWindow(window, SW_HIDE);
            return true;
        }

        // 隠した窓が消えきるまでの最大の待ち. 窓が消えるときのアニメーション(フェード)は0.2秒ほど
        private const int SettleTimeoutMs = 600;

        // 隠したあと, 範囲の絵が落ち着くまで待って撮る(H30. 2026-12-13). Windowsのアニメーションが有効だと,
        // 窓はフェードしながら消えるので, 決まった時間だけ待つと消えかけの窓が写る(会社PCで残像が出た).
        // 画面の合成を待つごとに撮り, 続けて2回同じで, しかも隠す前の絵と違えば消えきったとみなす.
        // 隠す前と同じ絵は, まだ消え始めていない. 範囲の中で動画などが動き続けていれば, 最大の待ちで撮る.
        private static Bitmap CaptureWhenSettled(Rectangle bounds, Bitmap before)
        {
            Stopwatch watch = Stopwatch.StartNew();
            WaitForFrame();
            WaitForFrame();
            Bitmap last = CaptureOutput.CaptureScreen(bounds);
            try
            {
                while (watch.ElapsedMilliseconds < SettleTimeoutMs)
                {
                    WaitForFrame();
                    Bitmap next = CaptureOutput.CaptureScreen(bounds);
                    bool settled = SamePixels(last, next) && !SamePixels(next, before);
                    last.Dispose();
                    last = next;
                    if (settled) break;
                }
                Bitmap result = last;
                last = null;
                return result;
            }
            finally
            {
                if (last != null) last.Dispose();
            }
        }

        // 画面の合成が1回終わるまで待つ
        private static void WaitForFrame()
        {
            try
            {
                if (DwmFlush() == 0) return;
            }
            catch (DllNotFoundException)
            {
            }
            catch (EntryPointNotFoundException)
            {
            }
            Thread.Sleep(16);
        }

        // 同じ大きさの2枚の絵の画素がすべて同じか(どちらも32bppArgb)
        private static bool SamePixels(Bitmap a, Bitmap b)
        {
            if (a.Size != b.Size) return false;
            Rectangle all = new Rectangle(Point.Empty, a.Size);
            BitmapData da = a.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData db = b.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = a.Width * 4;
                byte[] ra = new byte[rowBytes], rb = new byte[rowBytes];
                for (int y = 0; y < a.Height; y++)
                {
                    Marshal.Copy(new IntPtr(da.Scan0.ToInt64() + (long)y * da.Stride), ra, 0, rowBytes);
                    Marshal.Copy(new IntPtr(db.Scan0.ToInt64() + (long)y * db.Stride), rb, 0, rowBytes);
                    for (int x = 0; x < rowBytes; x++)
                        if (ra[x] != rb[x]) return false;
                }
                return true;
            }
            finally
            {
                a.UnlockBits(da);
                b.UnlockBits(db);
            }
        }
    }
}
