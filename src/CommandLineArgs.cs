using System;
using System.Drawing;

namespace Wakudori
{
    // コマンドラインの引数(H21. SPEC 5.5). 画面やファイルに触らない部分だけをここに置く(テストのため)
    internal sealed class CommandLineArgs
    {
        public bool List;
        public string Capture;
        public string Out;
        public bool Clipboard;

        // 引数を読む. 誤りならnullと理由
        public static CommandLineArgs Parse(string[] args, out string error)
        {
            error = null;
            CommandLineArgs o = new CommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--list") o.List = true;
                else if (a == "--clipboard") o.Clipboard = true;
                else if (a == "--capture" || a == "--out")
                {
                    if (i + 1 >= args.Length || args[i + 1].Length == 0)
                    {
                        error = a + "のあとに" + (a == "--capture" ? "範囲名" : "ファイル") + "を書いてください.";
                        return null;
                    }
                    string v = args[++i];
                    if (a == "--capture")
                    {
                        if (o.Capture != null) { error = "--captureは1回の呼び出しで1つだけです."; return null; }
                        o.Capture = v;
                    }
                    else
                    {
                        if (o.Out != null) { error = "--outは1つだけです."; return null; }
                        o.Out = v;
                    }
                }
                else
                {
                    error = "知らない引数です: " + a;
                    return null;
                }
            }
            if (o.List && (o.Capture != null || o.Out != null || o.Clipboard)) error = "--listはほかの引数と一緒に使えません.";
            else if (!o.List && o.Capture == null) error = "--captureか--listを指定してください.";
            return error == null ? o : null;
        }

        // 範囲が今の画面の中にあるか. 四隅がどれかのモニターに入っていればよい(2つのモニターにまたがる範囲も撮れる)
        public static bool IsOnScreen(Rectangle r, Rectangle[] monitors)
        {
            if (r.Width <= 0 || r.Height <= 0) return false;
            Point[] corners = { r.Location, new Point(r.Right - 1, r.Top), new Point(r.Left, r.Bottom - 1), new Point(r.Right - 1, r.Bottom - 1) };
            foreach (Point p in corners)
            {
                bool inside = false;
                foreach (Rectangle m in monitors)
                    if (m.Contains(p)) { inside = true; break; }
                if (!inside) return false;
            }
            return true;
        }
    }
}
