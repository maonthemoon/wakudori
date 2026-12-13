"""常駐しているWakudoriに, 保存した範囲を名前で撮らせる(Python 3. Windowsで動かす. 追加のパッケージは要らない).

使い方(ほかのプログラムから):
    from wakudori_request import capture
    code = capture("画面A", out=r"C:\\work\\a.png")   # 0なら成功

コマンドとして:
    python wakudori_request.py 画面A C:\\work\\a.png

戻り値はWakudoriの終了コード(0 成功, 1 頼み方の誤り, 2 その名前の範囲がない, 3 範囲が画面の外, 4 撮影や保存の失敗).
Wakudoriが起動していなければ, Wakudori.exe(WAKUDORI)を起動して撮る(撮るたびに起動するので遅い).
頼み方の決まりはWakudoriのマニュアルの「常駐しているWakudoriに頼む」にある.
"""
import ctypes
import subprocess
import sys
from ctypes import wintypes

WAKUDORI = r"C:\Tools\Wakudori\bin\Wakudori.exe"  # Wakudoriが起動していないときに使う

WM_COPYDATA = 0x004A
SMTO_ABORTIFHUNG = 0x0002
HWND_MESSAGE = wintypes.HWND(-3)


class COPYDATASTRUCT(ctypes.Structure):
    _fields_ = [("dwData", ctypes.c_size_t), ("cbData", wintypes.DWORD), ("lpData", ctypes.c_void_p)]


_user32 = ctypes.WinDLL("user32", use_last_error=True)
_user32.FindWindowExW.restype = wintypes.HWND
_user32.FindWindowExW.argtypes = [wintypes.HWND, wintypes.HWND, wintypes.LPCWSTR, wintypes.LPCWSTR]
_user32.SendMessageTimeoutW.restype = ctypes.c_size_t
_user32.SendMessageTimeoutW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, ctypes.POINTER(COPYDATASTRUCT),
                                        wintypes.UINT, wintypes.UINT, ctypes.POINTER(ctypes.c_size_t)]


def request(region, out=None, clipboard=False, hide=0, timeout_ms=10000):
    """常駐しているWakudoriに頼む. 終了コードを返す. Wakudoriが起動していないか返事がなければNone.
    hide: この窓(ハンドル)が範囲に重なっていれば, 撮る間だけ隠す. 撮った後は見せるが前面には戻さない.
    隠した窓が消えきるまで待つ(最大0.4秒)ので, 自分の窓を自分で消せるなら(DWMWA_CLOAK), 消してからhideなしで頼む方が速い."""
    window = _user32.FindWindowExW(HWND_MESSAGE, None, None, "Wakudori Request")
    if not window:
        return None
    lines = ["capture=" + region]
    if out:
        lines.append("out=" + out)
    if clipboard:
        lines.append("clipboard=1")
    if hide:
        lines.append("hide=%d" % hide)
    data = "\n".join(lines).encode("utf-16-le")
    buffer = ctypes.create_string_buffer(data, len(data))
    cds = COPYDATASTRUCT(1, len(data), ctypes.cast(buffer, ctypes.c_void_p))
    result = ctypes.c_size_t()
    if not _user32.SendMessageTimeoutW(window, WM_COPYDATA, 0, ctypes.byref(cds), SMTO_ABORTIFHUNG, timeout_ms,
                                       ctypes.byref(result)):
        return None
    return result.value


def capture(region, out=None, clipboard=False, hide=0):
    """常駐しているWakudoriに頼み, 起動していなければWakudori.exeで撮る. 終了コードを返す."""
    code = request(region, out, clipboard, hide)
    if code is not None:
        return code
    args = [WAKUDORI, "--capture", region]
    if out:
        args += ["--out", out]
    if clipboard:
        args.append("--clipboard")
    return subprocess.run(args).returncode


if __name__ == "__main__":
    if len(sys.argv) != 3:
        print("使い方: python wakudori_request.py <範囲名> <保存するファイル>", file=sys.stderr)
        sys.exit(1)
    sys.exit(capture(sys.argv[1], out=sys.argv[2]))
