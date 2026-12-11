using System;

namespace Wakudori
{
    // 画面に出すキーの名前. 設定ファイルにはHotkeyTextの名前(Oem1など)を書き, 画面にはここの名前を出す.
    internal static class KeyLabels
    {
        // 1つのキーの名前. 記号のキーは, 今のキーボードの配列での文字にする(Oem1ではなく「:」など)
        public static string Key(int vk)
        {
            if (vk == 0x1C) return "変換";
            if (vk == 0x1D) return "無変換";
            string name = HotkeyText.KeyName(vk) ?? "?";
            if (name.StartsWith("Oem", StringComparison.Ordinal))
            {
                uint ch = NativeMethods.MapVirtualKey((uint)vk, NativeMethods.MAPVK_VK_TO_CHAR) & 0x7FFFFFFF;
                if (ch > 0x20) return ((char)ch).ToString();
            }
            return name;
        }

        // 修飾キー, キーの順の名前の並び(キーを1つずつ描く画面用)
        public static string[] HotkeyParts(HotkeySpec h)
        {
            return HotkeyText.Parts(h, KeyName);
        }

        // "Ctrl+:"の形
        public static string Hotkey(HotkeySpec h)
        {
            return string.Join("+", HotkeyParts(h));
        }

        // 設定ファイルの形の文字列を画面に出す形にする. 読めなければそのまま返す
        public static string Hotkey(string stored)
        {
            HotkeySpec h;
            if (stored == null || !HotkeyText.TryParse(stored, out h)) return stored;
            return Hotkey(h);
        }

        // 名前のないキー(?)はHotkeyTextの"0x07"の形にまかせる
        private static string KeyName(int vk)
        {
            string name = Key(vk);
            return name == "?" ? null : name;
        }
    }
}
