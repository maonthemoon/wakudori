using System;

namespace Wakudori
{
    // 選択画面と編集の窓から, 設定画面とマニュアルを開く(Alt+S, Alt+M. H26).
    // 開く処理はトレイ(TrayApp)が持つので, 起動のときにトレイが登録する.
    internal static class AppCommands
    {
        public static Action OpenSettings;
        public static Action OpenManual;

        public static void Settings()
        {
            if (OpenSettings != null) OpenSettings();
        }

        public static void Manual()
        {
            if (OpenManual != null) OpenManual();
        }
    }
}
