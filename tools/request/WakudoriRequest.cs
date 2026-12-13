// 常駐しているWakudoriに, 保存した範囲を名前で撮らせる(C#. .NET Framework 4.x でも .NET 8 でも動く).
//   int code = WakudoriRequest.Capture("画面A", @"C:\work\a.png", false, IntPtr.Zero);  // 0なら成功
// 戻り値はWakudoriの終了コード(0 成功, 1 頼み方の誤り, 2 その名前の範囲がない, 3 範囲が画面の外, 4 撮影や保存の失敗).
// Wakudoriが起動していなければ, Wakudori.exe(Exe)を起動して撮る(撮るたびに起動するので遅い).
// 頼み方の決まりはWakudoriのマニュアルの「常駐しているWakudoriに頼む」にある.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public static class WakudoriRequest
{
    public static string Exe = @"C:\Tools\Wakudori\bin\Wakudori.exe"; // Wakudoriが起動していないときに使う

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT
    {
        public IntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendCopyData(IntPtr window, uint message, IntPtr wParam, ref COPYDATASTRUCT data,
        uint flags, uint timeout, out IntPtr result);

    // 常駐しているWakudoriに頼む. 終了コードを返す. Wakudoriが起動していないか返事がなければnull.
    // hide: この窓が範囲に重なっていれば, 撮る間だけ隠す(IntPtr.Zeroなら隠さない). 撮った後は見せるが前面には戻さない.
    // 隠した窓が消えきるまで待つ(最大0.4秒)ので, 自分の窓を自分で消せるなら(DWMWA_CLOAK), 消してからhideなしで頼む方が速い.
    public static int? Request(string region, string outPath, bool clipboard, IntPtr hide)
    {
        IntPtr window = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, "Wakudori Request"); // -3: メッセージ専用の窓から探す
        if (window == IntPtr.Zero) return null;

        StringBuilder text = new StringBuilder("capture=" + region);
        if (!string.IsNullOrEmpty(outPath)) text.Append("\nout=" + outPath);
        if (clipboard) text.Append("\nclipboard=1");
        if (hide != IntPtr.Zero) text.Append("\nhide=" + hide.ToInt64());
        byte[] bytes = Encoding.Unicode.GetBytes(text.ToString());
        IntPtr buffer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            COPYDATASTRUCT data = new COPYDATASTRUCT { dwData = new IntPtr(1), cbData = bytes.Length, lpData = buffer };
            IntPtr result;
            const uint WM_COPYDATA = 0x004A, SMTO_ABORTIFHUNG = 0x0002;
            if (SendCopyData(window, WM_COPYDATA, IntPtr.Zero, ref data, SMTO_ABORTIFHUNG, 10000, out result) == IntPtr.Zero)
                return null;
            return result.ToInt32();
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    // 常駐しているWakudoriに頼み, 起動していなければWakudori.exeで撮る. 終了コードを返す.
    public static int Capture(string region, string outPath, bool clipboard, IntPtr hide)
    {
        int? code = Request(region, outPath, clipboard, hide);
        if (code.HasValue) return code.Value;
        StringBuilder args = new StringBuilder("--capture \"" + region + "\"");
        if (!string.IsNullOrEmpty(outPath)) args.Append(" --out \"" + outPath + "\"");
        if (clipboard) args.Append(" --clipboard");
        using (Process p = Process.Start(new ProcessStartInfo(Exe, args.ToString()) { UseShellExecute = false }))
        {
            p.WaitForExit();
            return p.ExitCode;
        }
    }
}
