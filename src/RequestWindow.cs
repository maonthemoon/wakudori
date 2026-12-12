using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Wakudori
{
    // ほかのアプリから撮影を頼まれる, 見えないメッセージ専用の窓(H30. SPEC 5.5).
    // 頼む側はFindWindowEx(HWND_MESSAGE, 0, null, "Wakudori Request")で見つけ, WM_COPYDATAを送る.
    // 撮り終えてから返事をし, 戻り値はコマンドラインの終了コードと同じ.
    // ネットワークの口や名前付きパイプは開かない(同じPCの同じ利用者のアプリからだけ届く).
    internal sealed class RequestWindow : NativeWindow, IDisposable
    {
        public const string Title = "Wakudori Request";
        public const int CaptureKind = 1; // COPYDATASTRUCT.dwData
        private const int WM_COPYDATA = 0x004A;
        private static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        [StructLayout(LayoutKind.Sequential)]
        private struct COPYDATASTRUCT
        {
            public IntPtr dwData;
            public int cbData;
            public IntPtr lpData;
        }

        public RequestWindow()
        {
            CreateHandle(new CreateParams { Caption = Title, Parent = HWND_MESSAGE });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_COPYDATA)
            {
                m.Result = new IntPtr(HandleRequest(m.LParam));
                return;
            }
            base.WndProc(ref m);
        }

        private static int HandleRequest(IntPtr lParam)
        {
            try
            {
                COPYDATASTRUCT cds = (COPYDATASTRUCT)Marshal.PtrToStructure(lParam, typeof(COPYDATASTRUCT));
                if (cds.dwData.ToInt64() != CaptureKind || cds.cbData < 0 || cds.cbData % 2 != 0)
                    return CommandLine.BadArguments;
                string text = cds.cbData == 0 ? string.Empty : Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2);
                string error;
                CaptureRequest r = CaptureRequest.Parse(text, out error);
                if (r == null) return CommandLine.BadArguments;
                string saved;
                return CaptureService.Capture(r.Region, r.Out, r.Clipboard, new IntPtr(r.HideWindow), out saved, out error);
            }
            catch (Exception ex)
            {
                Program.LogError("RequestWindow", ex);
                return CommandLine.Failed;
            }
        }

        public void Dispose()
        {
            DestroyHandle();
        }
    }
}
