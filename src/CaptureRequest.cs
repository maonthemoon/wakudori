using System;
using System.Globalization;

namespace Wakudori
{
    // 常駐しているWakudoriへの撮影の頼み(H30. SPEC 5.5). WM_COPYDATAで受け取る文字列を読む.
    // 1行に1つ「名前=値」. 改行は\nか\r\n.
    //   capture=範囲名      (必須) 保存した範囲の名前
    //   out=ファイル        (任意) PNGで保存する場所. 同じ名前は上書き
    //   clipboard=1         (任意) クリップボードにも入れる(0か1)
    //   hide=窓のハンドル   (任意) 10進の数. その窓が範囲に重なっていれば, 撮る間だけ隠す
    // outもclipboardもなければ, コマンドラインと同じく保存先に「日時_範囲名.png」で保存する.
    internal sealed class CaptureRequest
    {
        public string Region;
        public string Out;
        public bool Clipboard;
        public long HideWindow;

        public static CaptureRequest Parse(string text, out string error)
        {
            error = null;
            CaptureRequest r = new CaptureRequest();
            foreach (string raw in (text ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            {
                if (raw.Length == 0) continue;
                int eq = raw.IndexOf('=');
                if (eq <= 0)
                {
                    error = "「名前=値」の形ではない行があります: " + raw;
                    return null;
                }
                string key = raw.Substring(0, eq), value = raw.Substring(eq + 1);
                switch (key)
                {
                    case "capture": r.Region = value; break;
                    case "out": r.Out = value.Length == 0 ? null : value; break;
                    case "clipboard":
                        if (value != "0" && value != "1") { error = "clipboardは0か1です: " + value; return null; }
                        r.Clipboard = value == "1";
                        break;
                    case "hide":
                        long h;
                        if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out h))
                        {
                            error = "hideは窓のハンドル(10進の数)です: " + value;
                            return null;
                        }
                        r.HideWindow = h;
                        break;
                    default:
                        error = "知らない名前です: " + key;
                        return null;
                }
            }
            if (string.IsNullOrEmpty(r.Region))
            {
                error = "capture(範囲名)がありません.";
                return null;
            }
            return r;
        }
    }
}
