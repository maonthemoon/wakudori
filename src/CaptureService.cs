using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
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

            bool hidden = HideIfOverlapping(hideWindow, region.Bounds);
            Bitmap bmp;
            try
            {
                bmp = CaptureOutput.CaptureScreen(region.Bounds);
            }
            finally
            {
                // 見せるだけで前面にはしない. 前面に戻すのは頼んだアプリが自分で行う(後ろのアプリからは前面にできないため)
                if (hidden) ShowWindow(hideWindow, SW_SHOWNA);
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

        // 窓が見えていて範囲に重なっていれば隠し, 画面に反映されるまで待つ. 隠したらtrue.
        // 最小化と違って動きがないので待ちが短い. 頼んだアプリはWM_COPYDATAの返事を待つ間も
        // 送られたメッセージは処理するので, 別のプロセスの窓でもShowWindowで隠せる.
        private static bool HideIfOverlapping(IntPtr window, Rectangle bounds)
        {
            if (window == IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window)) return false;
            NativeMethods.RECT r;
            if (!GetWindowRect(window, out r)) return false;
            if (!Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom).IntersectsWith(bounds)) return false;
            ShowWindow(window, SW_HIDE);
            // 合成された画面に, 隠したあとの絵が出るまで待つ
            try
            {
                DwmFlush();
                DwmFlush();
            }
            catch (DllNotFoundException)
            {
                Thread.Sleep(50);
            }
            return true;
        }
    }
}
