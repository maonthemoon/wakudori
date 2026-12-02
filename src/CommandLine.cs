using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Wakudori
{
    // コマンドラインからの撮影(H21. SPEC 5.5). 窓やお知らせは出さず, 結果を標準出力, 理由を標準エラー, 成否を終了コードで返す.
    //   Wakudori.exe --capture <範囲名> [--out <ファイル>] [--clipboard]
    //   Wakudori.exe --list
    internal static class CommandLine
    {
        public const int Ok = 0;
        public const int BadArguments = 1;
        public const int RegionNotFound = 2;
        public const int OffScreen = 3;
        public const int Failed = 4;

        private const string Usage = "使い方: Wakudori.exe --capture <範囲名> [--out <ファイル>] [--clipboard]\n       Wakudori.exe --list";

        public static string ListLine(SavedRegion r)
        {
            return r.Name + "\t" + r.Bounds.X + "\t" + r.Bounds.Y + "\t" + r.Bounds.Width + "\t" + r.Bounds.Height;
        }

        // Mainから呼ぶ. 終了コードを返す
        public static int Run(string[] args)
        {
            TextWriter stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            TextWriter stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                string error;
                CommandLineArgs o = CommandLineArgs.Parse(args, out error);
                if (o == null)
                {
                    stderr.WriteLine(error + "\n" + Usage);
                    return BadArguments;
                }

                RegionStore store = RegionStore.Load(RegionStore.DefaultPath, out error);
                if (error != null)
                {
                    stderr.WriteLine("範囲のファイルを読めません: " + error);
                    return RegionNotFound;
                }
                if (o.List)
                {
                    foreach (SavedRegion r in store.Regions) stdout.WriteLine(ListLine(r));
                    return Ok;
                }

                SavedRegion region = store.Regions.Find(r => string.Equals(r.Name, o.Capture, StringComparison.Ordinal));
                if (region == null)
                {
                    stderr.WriteLine("「" + o.Capture + "」という名前の範囲はありません. --listで名前を確かめてください.");
                    return RegionNotFound;
                }
                Rectangle[] monitors = Array.ConvertAll(Screen.AllScreens, s => s.Bounds);
                if (!CommandLineArgs.IsOnScreen(region.Bounds, monitors))
                {
                    stderr.WriteLine("範囲「" + o.Capture + "」は今の画面の外にあります. 選択画面で範囲を合わせ直してください.");
                    return OffScreen;
                }

                using (Bitmap bmp = CaptureOutput.CaptureScreen(region.Bounds))
                {
                    if (o.Clipboard) CaptureOutput.CopyToClipboard(bmp);
                    string path = null;
                    if (o.Out != null)
                    {
                        path = Path.GetFullPath(o.Out);
                        string dir = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        bmp.Save(path, ImageFormat.Png);
                    }
                    else if (!o.Clipboard)
                    {
                        string settingsError;
                        AppSettings settings = AppSettings.Load(out settingsError);
                        path = CaptureOutput.SavePng(bmp, settings.SaveDir, region.Name, DateTime.Now);
                    }
                    if (path != null) stdout.WriteLine(path);
                }
                return Ok;
            }
            catch (Exception ex)
            {
                Program.LogError("CommandLine", ex);
                stderr.WriteLine("撮れませんでした: " + ex.Message);
                return Failed;
            }
        }
    }
}
