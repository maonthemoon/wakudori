"""撮った画像をパワポにまとめる流れの速さを, Wakudoriを使う場合と使わない場合で比べる(H21. Windowsで動かす).

  python tools/bench/capture_bench.py --exe out\\Wakudori.exe [--n 20] [--out 出力フォルダー]

同じ範囲をN回撮り, 1枚ずつスライドに貼ってpptxにする. 方法は4つ.
  A 枠取りなし: PythonのPIL.ImageGrabで座標を指定して撮る(座標はプログラムに書く)
  B 枠取りなし: PrintScreenのキーを送り, クリップボードの画面全体から切り抜く(VBAでよくある流れ)
  C Wakudori: --capture <名前> --out <ファイル> で撮り, そのファイルを貼る
  D Wakudori: --capture <名前> --clipboard で撮り, クリップボードから貼る
撮るたびに試験用の窓の色を変え, 撮った画像の色と大きさで正しく撮れたかも確かめる.
注意: %APPDATA%\\Wakudori\\regions.json を上書きする(Actionsの使い捨ての環境で動かす前提).
"""
import argparse
import ctypes
import json
import os
import statistics
import subprocess
import sys
import time
import tkinter as tk
import winreg
from pathlib import Path

from PIL import Image, ImageGrab
from pptx import Presentation
from pptx.util import Emu

ctypes.windll.shcore.SetProcessDpiAwareness(2)  # 物理ピクセルの座標で扱う
user32 = ctypes.windll.user32
REGION = "bench"
X, Y, W, H = 200, 160, 640, 360
COLORS = ["#d97757", "#6a9bcc", "#788c5d", "#a39ab8", "#c4463a"]


def show_target():
    root = tk.Tk()
    root.overrideredirect(True)
    root.attributes("-topmost", True)
    root.geometry(f"{W}x{H}+{X}+{Y}")
    root.configure(bg=COLORS[0])
    root.update()
    return root


def set_color(root, i):
    root.configure(bg=COLORS[i % len(COLORS)])
    root.update()
    time.sleep(0.08)  # 画面に出るのを待つ(測る時間には入れない)


def color_ok(img, i):
    want = COLORS[i % len(COLORS)]
    r, g, b = img.convert("RGB").getpixel((img.width // 2, img.height // 2))
    return img.size == (W, H) and f"#{r:02x}{g:02x}{b:02x}" == want


def wait_clipboard_change(seq, timeout=3.0):
    end = time.perf_counter() + timeout
    while time.perf_counter() < end:
        if user32.GetClipboardSequenceNumber() != seq:
            return True
        time.sleep(0.005)
    return False


def press_printscreen():
    # PrintScreenは拡張キー(スキャンコード0x37)として送る
    VK_SNAPSHOT, EXTENDED, KEYUP = 0x2C, 0x1, 0x2
    user32.keybd_event(VK_SNAPSHOT, 0x37, EXTENDED, 0)
    user32.keybd_event(VK_SNAPSHOT, 0x37, EXTENDED | KEYUP, 0)


def grab_clipboard_image(retries=20):
    for _ in range(retries):
        img = ImageGrab.grabclipboard()
        if isinstance(img, Image.Image):
            return img
        time.sleep(0.02)
    return None


def method_a(i, out):
    img = ImageGrab.grab(bbox=(X, Y, X + W, Y + H), all_screens=True)
    img.save(out)
    return img


def method_b(i, out):
    seq = user32.GetClipboardSequenceNumber()
    press_printscreen()
    if not wait_clipboard_change(seq):
        raise RuntimeError("PrintScreenでクリップボードが変わらない")
    full = grab_clipboard_image()
    if full is None:
        raise RuntimeError("クリップボードに画像がない")
    # 画面全体の左上は仮想スクリーンの左上
    vx, vy = user32.GetSystemMetrics(76), user32.GetSystemMetrics(77)
    img = full.crop((X - vx, Y - vy, X - vx + W, Y - vy + H))
    img.save(out)
    return img


def wakudori(exe, *args):
    r = subprocess.run([exe, *args], capture_output=True)
    return r.returncode, r.stdout.decode("utf-8", "replace"), r.stderr.decode("utf-8", "replace")


def method_c(exe):
    def run(i, out):
        code, so, se = wakudori(exe, "--capture", REGION, "--out", str(out))
        if code != 0:
            raise RuntimeError(f"終了コード{code}: {se.strip()}")
        return Image.open(out)
    return run


def method_d(exe):
    def run(i, out):
        code, so, se = wakudori(exe, "--capture", REGION, "--clipboard")
        if code != 0:
            raise RuntimeError(f"終了コード{code}: {se.strip()}")
        img = grab_clipboard_image()
        if img is None:
            raise RuntimeError("クリップボードに画像がない")
        img.save(out)
        return img
    return run


def build_pptx(paths, out):
    prs = Presentation()
    prs.slide_width, prs.slide_height = Emu(12192000), Emu(6858000)  # 16:9
    blank = prs.slide_layouts[6]
    for p in paths:
        s = prs.slides.add_slide(blank)
        s.shapes.add_picture(str(p), Emu(609600), Emu(457200), width=Emu(10972800))
    prs.save(out)


def bench(name, fn, root, n, outdir):
    d = outdir / name
    d.mkdir(parents=True, exist_ok=True)
    times, ok, errors, paths = [], 0, [], []
    for i in range(n):
        set_color(root, i)
        p = d / f"{i + 1:03d}.png"
        t = time.perf_counter()
        try:
            img = fn(i, p)
            times.append(time.perf_counter() - t)
            ok += color_ok(img, i)
            paths.append(p)
        except Exception as e:  # 失敗も結果に残す
            errors.append(str(e))
    t = time.perf_counter()
    if paths:
        build_pptx(paths, outdir / f"{name}.pptx")
    pptx = time.perf_counter() - t
    return {"name": name, "n": n, "times": times, "ok": ok, "errors": errors, "pptx": pptx}


def ms(v):
    return f"{v * 1000:.0f}"


def main():
    sys.stdout.reconfigure(encoding="utf-8")  # Actionsの既定(cp1252)では日本語を出せない
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True)
    ap.add_argument("--n", type=int, default=20)
    ap.add_argument("--out", default="bench-out")
    a = ap.parse_args()
    exe = str(Path(a.exe).resolve())
    outdir = Path(a.out).resolve()
    outdir.mkdir(parents=True, exist_ok=True)

    # PrintScreenでSnipping Toolを開かず, 画面全体をクリップボードに入れる設定にする
    with winreg.CreateKey(winreg.HKEY_CURRENT_USER, r"Control Panel\Keyboard") as k:
        winreg.SetValueEx(k, "PrintScreenKeyForSnippingEnabled", 0, winreg.REG_DWORD, 0)

    cfg = Path(os.environ["APPDATA"]) / "Wakudori"
    cfg.mkdir(parents=True, exist_ok=True)
    (cfg / "regions.json").write_text(json.dumps(
        {"regions": [{"name": REGION, "x": X, "y": Y, "width": W, "height": H}]}), encoding="utf-8")

    checks = []
    code, so, se = wakudori(exe, "--list")
    checks.append(("--listに範囲が出る", code == 0 and so.strip() == f"{REGION}\t{X}\t{Y}\t{W}\t{H}"))
    code, so, se = wakudori(exe, "--capture", "ない名前")
    checks.append(("ない名前は終了コード2", code == 2 and "ない名前" in se))
    code, so, se = wakudori(exe, "--foo")
    checks.append(("知らない引数は終了コード1", code == 1))

    root = show_target()
    # 1回目(起動直後)だけ別に測る. ファイルがキャッシュに乗る前の起動の目安
    set_color(root, 0)
    t = time.perf_counter()
    code, so, se = wakudori(exe, "--capture", REGION, "--out", str(outdir / "first.png"))
    first = time.perf_counter() - t
    checks.append(("1回目の--captureが成功する", code == 0 and so.strip() == str(outdir / "first.png")))

    results = [
        bench("A_ImageGrab", method_a, root, a.n, outdir),
        bench("B_PrintScreen", method_b, root, a.n, outdir),
        bench("C_Wakudori_out", method_c(exe), root, a.n, outdir),
        bench("D_Wakudori_clipboard", method_d(exe), root, a.n, outdir),
    ]
    root.destroy()

    labels = {
        "A_ImageGrab": "A 枠取りなし(Python ImageGrab, 座標を書く)",
        "B_PrintScreen": "B 枠取りなし(PrintScreen→クリップボード→切り抜き)",
        "C_Wakudori_out": "C Wakudori --out",
        "D_Wakudori_clipboard": "D Wakudori --clipboard",
    }
    lines = ["## 撮ってパワポにまとめる速さ", "",
             f"同じ範囲({W}x{H})を{a.n}回撮り, 1枚ずつスライドに貼った. 1枚の時間は撮影から画像ファイルができるまで.", "",
             "| 方法 | 1枚(中央値, ms) | 1枚(最大, ms) | 撮影の合計(s) | pptx作成(s) | 正しく撮れた |", "|---|--:|--:|--:|--:|--:|"]
    for r in results:
        t = r["times"]
        if t:
            lines.append(f"| {labels[r['name']]} | {ms(statistics.median(t))} | {ms(max(t))} | {sum(t):.2f} | {r['pptx']:.2f} | {r['ok']}/{r['n']} |")
        else:
            lines.append(f"| {labels[r['name']]} | - | - | - | - | 0/{r['n']} |")
    lines += ["", f"Wakudoriの1回目(起動直後)の--capture: {ms(first)} ms", "", "### 動きの確認", ""]
    lines += [f"- {'PASS' if ok else 'FAIL'} {name}" for name, ok in checks]
    for r in results:
        for e in sorted(set(r["errors"])):
            lines.append(f"- エラー({r['name']}): {e}")
    text = "\n".join(lines)
    (outdir / "result.md").write_text(text, encoding="utf-8")
    print(text)
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with open(summary, "a", encoding="utf-8") as f:
            f.write(text + "\n")
    bad = [n for n, ok in checks if not ok] + [r["name"] for r in results if r["name"].startswith(("C_", "D_")) and r["ok"] != r["n"]]
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
