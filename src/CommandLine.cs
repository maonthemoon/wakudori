using System;
using System.Collections.Generic;
using System.Drawing;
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

        private const string Usage = "使い方: Wakudori.exe --capture <範囲名> [--out <ファイル>] [--clipboard]\n       Wakudori.exe --list [--out <ファイル>]";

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

                if (o.List)
                {
                    RegionStore store = RegionStore.Load(RegionStore.DefaultPath, out error);
                    if (error != null)
                    {
                        stderr.WriteLine("範囲のファイルを読めません: " + error);
                        return RegionNotFound;
                    }
                    if (o.Out == null)
                    {
                        foreach (SavedRegion r in store.Regions) stdout.WriteLine(ListLine(r));
                        return Ok;
                    }
                    // ファイルに書く(UTF-8, 印(BOM)なし, 改行はCRLF). VBAなどで標準出力を受け取りにくいため
                    string listPath = Path.GetFullPath(o.Out);
                    string listDir = Path.GetDirectoryName(listPath);
                    if (!string.IsNullOrEmpty(listDir)) Directory.CreateDirectory(listDir);
                    StringBuilder lines = new StringBuilder();
                    foreach (SavedRegion r in store.Regions) lines.Append(ListLine(r)).Append("\r\n");
                    File.WriteAllText(listPath, lines.ToString(), new UTF8Encoding(false));
                    stdout.WriteLine(listPath);
                    return Ok;
                }

                string path;
                int code = CaptureService.Capture(o.Capture, o.Out, o.Clipboard, IntPtr.Zero, out path, out error);
                if (code != Ok)
                {
                    stderr.WriteLine(error);
                    return code;
                }
                if (path != null) stdout.WriteLine(path);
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
