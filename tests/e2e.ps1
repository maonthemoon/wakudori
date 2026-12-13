# 作ったexeを本物のWindowsで動かし, キーの動きを確かめる(GitHub Actionsのwindows-latestで動かす. H11).
#   pwsh -File tests\e2e.ps1 [-Exe out\Wakudori.exe]
# %APPDATA%\Wakudori\settings.json を書き換えるので, 自分のPCでは動かさない(Actionsの使い捨ての環境用).
# キーはSendInput(keybd_event)で送り, 結果は保存先にできたPNGと, 開いている画面で判定する.
param([string]$Exe = "out\Wakudori.exe")

$ErrorActionPreference = "Stop"
if ($env:GITHUB_ACTIONS -ne "true" -and $env:E2E_ALLOW_LOCAL -ne "1") {
    throw "e2eはGitHub Actionsで動かします. 使い捨ての仮想マシンで動かす場合は E2E_ALLOW_LOCAL=1 を付けてください."
}
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$Exe = (Resolve-Path $Exe).Path

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class E2E
{
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] static extern bool BitBlt(IntPtr dest, int x, int y,
        int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
    delegate bool EnumProc(IntPtr h, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendCopyData(IntPtr h, uint msg, IntPtr wParam,
        ref COPYDATASTRUCT data, uint flags, uint timeout, out IntPtr result);

    const uint KEYUP = 2;

    // 常駐しているWakudoriに撮影を頼む(H30). 戻り値はWakudoriの終了コード. 窓が見つからなければ-1, 返事がなければ-2
    public static int RequestCapture(string text)
    {
        IntPtr window = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, "Wakudori Request");
        if (window == IntPtr.Zero) return -1;
        IntPtr buffer = Marshal.StringToHGlobalUni(text);
        try
        {
            COPYDATASTRUCT data = new COPYDATASTRUCT { dwData = new IntPtr(1), cbData = text.Length * 2, lpData = buffer };
            IntPtr result;
            const uint WM_COPYDATA = 0x004A, SMTO_ABORTIFHUNG = 0x2;
            if (SendCopyData(window, WM_COPYDATA, IntPtr.Zero, ref data, SMTO_ABORTIFHUNG, 10000, out result) == IntPtr.Zero) return -2;
            return result.ToInt32();
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    // 透過ウィンドウの枠と札も含めて撮る.
    public static void CopyDesktop(IntPtr dest, int x, int y, int width, int height)
    {
        const uint SRCCOPY = 0x00CC0020;
        const uint CAPTUREBLT = 0x40000000;
        IntPtr source = GetDC(IntPtr.Zero);
        if (source == IntPtr.Zero) throw new InvalidOperationException("画面のDCを取得できません");
        try
        {
            if (!BitBlt(dest, 0, 0, width, height, source, x, y, SRCCOPY | CAPTUREBLT))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { ReleaseDC(IntPtr.Zero, source); }
    }

    // 修飾キーを押したまま, キーを1回押す
    public static void Press(byte vk, params byte[] mods)
    {
        foreach (byte m in mods) keybd_event(m, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, KEYUP, UIntPtr.Zero);
        for (int i = mods.Length - 1; i >= 0; i--) keybd_event(mods[i], 0, KEYUP, UIntPtr.Zero);
    }

    // 指定の位置で左クリックする.
    public static void Click(int x, int y)
    {
        const uint LEFTDOWN = 0x0002, LEFTUP = 0x0004;
        if (!SetCursorPos(x, y)) throw new InvalidOperationException("クリックの位置に移動できません");
        Thread.Sleep(100);
        mouse_event(LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(50);
        mouse_event(LEFTUP, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(100);
    }

    // 修飾キー(0なら無し)と左ボタンを押したまま, 途中を通って動かす.
    public static void Drag(int x1, int y1, int x2, int y2, byte modifier)
    {
        const uint LEFTDOWN = 0x0002, LEFTUP = 0x0004;
        if (!SetCursorPos(x1, y1)) throw new InvalidOperationException("ドラッグの始点に移動できません");
        if (modifier != 0) keybd_event(modifier, 0, 0, UIntPtr.Zero);
        Thread.Sleep(50);
        mouse_event(LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        try
        {
            const int steps = 10;
            for (int step = 1; step <= steps; step++)
            {
                Thread.Sleep(20);
                if (!SetCursorPos(x1 + (x2 - x1) * step / steps, y1 + (y2 - y1) * step / steps))
                    throw new InvalidOperationException("ドラッグ中にカーソルを移動できません");
            }
            Thread.Sleep(20);
        }
        finally
        {
            mouse_event(LEFTUP, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(50);
            if (modifier != 0) keybd_event(modifier, 0, KEYUP, UIntPtr.Zero);
        }
    }

    // ホットキーの窓にRestart Managerと同じ終了メッセージを送る.
    public static void SendEndSession(int pid, bool confirmed)
    {
        IntPtr window = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p != pid || IsWindowVisible(h)) return true;
            var title = new StringBuilder(256);
            GetWindowText(h, title, title.Capacity);
            if (title.ToString() != "Wakudori HotkeyWindow") return true;
            window = h;
            return false;
        }, IntPtr.Zero);
        if (window == IntPtr.Zero) throw new InvalidOperationException("ホットキーの窓が見つかりません");
        const uint WM_ENDSESSION = 0x0016;
        const int ENDSESSION_CLOSEAPP = 0x1;
        const uint SMTO_ABORTIFHUNG = 0x2;
        IntPtr result;
        IntPtr sent = SendMessageTimeout(window, WM_ENDSESSION, new IntPtr(confirmed ? 1 : 0),
            new IntPtr(ENDSESSION_CLOSEAPP), SMTO_ABORTIFHUNG, 2000, out result);
        if (!confirmed && sent == IntPtr.Zero) throw new InvalidOperationException("終了取り消しを送れません");
    }

    // 指定したプロセスの前面にある窓だけを返す.
    public static IntPtr ForegroundWindow(int pid)
    {
        IntPtr window = GetForegroundWindow();
        if (!IsWindowVisible(window)) return IntPtr.Zero;
        uint owner;
        GetWindowThreadProcessId(window, out owner);
        return owner == pid ? window : IntPtr.Zero;
    }

    public static RECT WindowBounds(IntPtr h)
    {
        RECT bounds;
        if (!GetWindowRect(h, out bounds)) throw new InvalidOperationException("窓の位置を取得できません");
        return bounds;
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    // 窓を最前面の一番上へ出す(前面にはしない). 会議アプリなどが前に出た場面を作る.
    public static void RaiseTopmost(IntPtr h)
    {
        const uint NOSIZE = 0x0001, NOMOVE = 0x0002, NOACTIVATE = 0x0010;
        SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, NOSIZE | NOMOVE | NOACTIVATE);
    }

    // 重なりの順で, そのプロセスの指定したタイトルの窓が, otherより上にあるか.
    public static bool IsAbove(int pid, string title, IntPtr other)
    {
        bool found = false;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (h == other) return false;
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p != pid || !IsWindowVisible(h)) return true;
            StringBuilder sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            if (sb.ToString() != title) return true;
            found = true;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    // そのプロセスの見えている窓: "タイトル|幅x高さ|前面なら*"
    public static string[] Windows(int pid)
    {
        List<string> list = new List<string>();
        IntPtr fg = GetForegroundWindow();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p != pid || !IsWindowVisible(h)) return true;
            StringBuilder sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            RECT r;
            GetWindowRect(h, out r);
            int w = r.Right - r.Left, ht = r.Bottom - r.Top;
            if (w <= 0 || ht <= 0) return true;
            list.Add(sb.ToString() + "|" + w + "x" + ht + "|" + (h == fg ? "*" : ""));
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }
}
"@

$VK = @{ Enter = 0x0D; Esc = 0x1B; Shift = 0x10; Ctrl = 0x11; Alt = 0x12; M = 0x4D; F12 = 0x7B; A = 0x41; B = 0x42; C = 0x43; E = 0x45; Q = 0x51; S = 0x53; W = 0x57; Z = 0x5A; One = 0x31; F2 = 0x71 }
$cfgDir = Join-Path $env:APPDATA "Wakudori"
$shots = Join-Path ([IO.Path]::GetTempPath()) ("wakudori-e2e-" + [Guid]::NewGuid().ToString("N"))
$screens = $env:E2E_SCREENS
if (-not $screens) { $screens = Join-Path ([IO.Path]::GetTempPath()) "e2e-screens" }
New-Item -ItemType Directory -Force -Path $cfgDir, $shots | Out-Null
$script:failed = 0
$script:proc = $null
$script:screenNumber = 0
$script:firstHotkeyAfterStart = $false

function Write-Settings([string]$captureKey, [string]$saveDir = $shots) {
    $s = [ordered]@{ hotkey = "Ctrl+F12"; saveDir = $saveDir }
    if ($captureKey) { $s.captureKey = $captureKey }
    $s | ConvertTo-Json | Set-Content -Encoding utf8NoBOM (Join-Path $cfgDir "settings.json")
}

function Get-Wins { @([E2E]::Windows($script:proc.Id)) }
# 選択画面と編集の窓を名前で分ける
function Test-Overlay([switch]$Foreground) {
    [bool](Get-Wins | Where-Object {
        $_ -match '^Wakudori\|(\d+)x' -and [int]$Matches[1] -ge 640 -and (-not $Foreground -or $_.EndsWith('|*'))
    })
}
function Test-Edit([switch]$Foreground) {
    [bool](Get-Wins | Where-Object {
        $_ -like 'Wakudori - 編集|*' -and (-not $Foreground -or $_.EndsWith('|*'))
    })
}
function Test-Settings { [bool](Get-Wins | Where-Object { $_ -like 'Wakudori - 設定|*' }) }
# お知らせ(小さな窓)
function Test-Notice([switch]$Foreground) {
    [bool](Get-Wins | Where-Object {
        $_ -match '^Wakudori\|(\d+)x' -and [int]$Matches[1] -lt 640 -and (-not $Foreground -or $_.EndsWith('|*'))
    })
}
function Test-Watch { [bool](Get-Wins | Where-Object { $_ -like 'Wakudori - 見張り中|*' }) }
function Test-WatchDone { [bool](Get-Wins | Where-Object { $_ -like 'Wakudori - 見張りを終えました|*' }) }
function Get-Shots { @(Get-ChildItem $shots -Filter *.png).Count }

function Wait-Until([scriptblock]$cond, [int]$ms = 10000) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $ms) {
        [System.Windows.Forms.Application]::DoEvents()
        if (& $cond) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return [bool](& $cond)
}

function Save-Screen([string]$name) {
    New-Item -ItemType Directory -Force -Path $screens | Out-Null
    $script:screenNumber++
    $safe = $name -replace '[\\/:*?"<>|\x00-\x1F]', '_'
    $path = Join-Path $screens ("{0:D2}_{1}.png" -f $script:screenNumber, $safe)
    $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bitmap = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $dc = $graphics.GetHdc()
            try { [E2E]::CopyDesktop($dc, $bounds.X, $bounds.Y, $bounds.Width, $bounds.Height) }
            finally { $graphics.ReleaseHdc($dc) }
        }
        finally { $graphics.Dispose() }
        $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally { $bitmap.Dispose() }
    Write-Host "  画面: $path"
}

function Check([string]$name, [bool]$ok, [switch]$Required) {
    if ($ok) { Write-Host "PASS $name" }
    else {
        if ($Required) { throw $name }
        Write-Host "FAIL $name"
        $script:failed++
        if ($script:proc) { Write-Host ("  窓: " + ((Get-Wins) -join " / ")) }
        try { Save-Screen "FAIL_$name" }
        catch { Write-Host "  画面を保存できません: $_" }
    }
}

function Open-FromHotkey([scriptblock]$expected) {
    $retry = $script:firstHotkeyAfterStart
    $script:firstHotkeyAfterStart = $false
    [E2E]::Press($VK.F12, $VK.Ctrl)
    if (-not $retry) { return (Wait-Until $expected) }

    # 起動直後は登録が間に合わないことがある. 窓が出たらキーを送り直さない.
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        if (Wait-Until { (& $expected) -or (Get-Wins).Count -gt 0 } 3500) {
            return (Wait-Until $expected)
        }
        if ($attempt -lt 3 -and (Get-Wins).Count -eq 0 -and -not $script:proc.HasExited) {
            [E2E]::Press($VK.F12, $VK.Ctrl)
        }
    }
    return $false
}

function Open-Selection {
    return (Open-FromHotkey { Test-Overlay -Foreground })
}

function Restart-App {
    if ($script:proc -and -not $script:proc.HasExited) {
        $script:proc | Stop-Process -Force
        if (-not $script:proc.WaitForExit(5000)) { throw "Wakudoriが終了しません" }
    }
    $showFrame = $env:WAKUDORI_E2E_SHOW_WATCH_FRAME
    try {
        $env:WAKUDORI_E2E_SHOW_WATCH_FRAME = "1"
        $script:proc = Start-Process -FilePath $Exe -PassThru
    }
    finally { $env:WAKUDORI_E2E_SHOW_WATCH_FRAME = $showFrame }
    if ($script:proc.HasExited) { throw "Wakudoriが起動しません" }
    $script:firstHotkeyAfterStart = $true
}

# 対象が前面に来るまで待ち, Escを送った窓が閉じたことを確かめる.
function Reset-Screens([string]$name) {
    for ($i = 0; $i -lt 3 -and -not $script:proc.HasExited; $i++) {
        # 見張りの枠は前面に来ないため, 残っていれば再起動する.
        if (Test-Watch) { break }
        $target = [ref]([IntPtr]::Zero)
        $ready = Wait-Until {
            if ((Get-Wins).Count -eq 0) { return $true }
            $target.Value = [E2E]::ForegroundWindow($script:proc.Id)
            return $target.Value -ne [IntPtr]::Zero
        }
        if (-not $ready -or $script:proc.HasExited) { break }
        if ((Get-Wins).Count -eq 0) { return }

        if ($target.Value -eq [IntPtr]::Zero -or $target.Value -ne [E2E]::ForegroundWindow($script:proc.Id)) {
            continue
        }
        [E2E]::Press($VK.Esc)
        if (-not (Wait-Until { -not [E2E]::IsWindowVisible($target.Value) })) { break }
        # 設定のお知らせが閉じると選択画面が開くので, 続けて出る窓も待つ.
        [void](Wait-Until { (Get-Wins).Count -gt 0 } 500)
    }
    if (-not $script:proc.HasExited -and (Get-Wins).Count -eq 0) { return }
    Check "$name ケース後にWakudoriの窓を閉じる" $false
    Restart-App
    Check "$name 再起動して窓が残っていない" ((Get-Wins).Count -eq 0) -Required
}

function Invoke-Case([string]$name, [scriptblock]$run, [ref]$watchKeySent) {
    $failedBefore = $script:failed
    try { & $run }
    catch { Check "$_" $false }
    finally {
        # Wのあとに失敗したら, 枠が見えなくても見張りが動いている可能性がある.
        if ($watchKeySent.Value -and $script:failed -gt $failedBefore) {
            Restart-App
            Check "$name 再起動して窓が残っていない" ((Get-Wins).Count -eq 0) -Required
        }
        else { Reset-Screens $name }
    }
}

function Check-InvalidCaptureKey([string]$number) {
    $n = Get-Shots
    $notice = Open-FromHotkey { Test-Notice -Foreground }
    Check "$number お知らせが出る" $notice
    if (-not $notice) { return }

    [E2E]::Press($VK.Enter)
    $selected = Wait-Until { Test-Overlay -Foreground }
    Check "$number お知らせを閉じると選択画面が開く" $selected
    if (-not $selected) { return }

    [E2E]::Press($VK.A)
    Check "$number Aで撮る" (Wait-Until { (Get-Shots) -eq $n + 1 })
}

function Test-RedRectangle([System.Drawing.Bitmap]$bitmap) {
    $centerX = [int][Math]::Floor($bitmap.Width / 2)
    $centerY = [int][Math]::Floor($bitmap.Height / 2)
    if ($centerX -lt 10 -or $centerX + 10 -ge $bitmap.Width) { return $false }

    $red = [System.Drawing.Color]::Red.ToArgb()
    foreach ($offset in -10, 0, 10) {
        if ($bitmap.GetPixel($centerX + $offset, $centerY).ToArgb() -ne $red) { return $false }
    }
    return $true
}

# 画面の1点の色
function Get-ScreenColor([int]$x, [int]$y) {
    $bmp = New-Object System.Drawing.Bitmap 1, 1
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size 1, 1))
        return $bmp.GetPixel(0, 0)
    } finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

# 点の周り(上下左右3px)に, 編集の窓の既定の色(クレイ D97757)に近い画素があるか. 縮めて表示した線は細く, 1点では外すため
function Test-ClayNear([int]$x, [int]$y) {
    $bmp = New-Object System.Drawing.Bitmap 7, 7
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.CopyFromScreen(($x - 3), ($y - 3), 0, 0, (New-Object System.Drawing.Size 7, 7))
        for ($i = 0; $i -lt 7; $i++) {
            for ($j = 0; $j -lt 7; $j++) {
                $c = $bmp.GetPixel($i, $j)
                if ([Math]::Abs($c.R - 217) -le 40 -and [Math]::Abs($c.G - 119) -le 40 -and [Math]::Abs($c.B - 87) -le 40) { return $true }
            }
        }
        return $false
    } finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

# 画面の四角の中で, 既定の色(クレイ)の画素がある行の数(文字の高さを見る)
function Get-ClayRows([int]$x, [int]$y, [int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size $w, $h))
        $rows = 0
        for ($j = 0; $j -lt $h; $j++) {
            for ($i = 0; $i -lt $w; $i++) {
                $c = $bmp.GetPixel($i, $j)
                if ([Math]::Abs($c.R - 217) -le 40 -and [Math]::Abs($c.G - 119) -le 40 -and [Math]::Abs($c.B - 87) -le 40) { $rows++; break }
            }
        }
        return $rows
    } finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

# 編集の窓の赤(D62F2F)に近いか
function Test-Red($c) { $c.R -ge 180 -and $c.G -le 90 -and $c.B -le 90 }

# 前のケースの撮影でアプリがregions.jsonを書き終えるのを待ち, そのパスを返す.
# 撮影はPNGの保存のあとでregions.json(前回の範囲)を書き, それから選択画面を閉じる.
# 閉じるのを待たずに書き換えると, アプリが古い内容で上書きすることがある.
function Wait-RegionsWritten {
    if (-not (Wait-Until { -not (Test-Overlay) })) { throw "前のケースの選択画面が閉じません" }
    # 選択画面は撮る前に隠れるので, 見えなくなっただけではregions.jsonを書き終えていない.
    # 最後に撮ったPNGより後にregions.jsonが書かれ, ほかから開かれていないのを待つ.
    $regionsPath = Join-Path $cfgDir "regions.json"
    $newestShot = Get-ChildItem $shots -Filter *.png -Recurse | Sort-Object LastWriteTimeUtc | Select-Object -Last 1
    $written = Wait-Until {
        if (-not (Test-Path -LiteralPath $regionsPath)) { return $false }
        if ($newestShot -and (Get-Item -LiteralPath $regionsPath).LastWriteTimeUtc -lt $newestShot.LastWriteTimeUtc) { return $false }
        try { [IO.File]::Open($regionsPath, 'Open', 'ReadWrite', 'None').Dispose(); return $true } catch { return $false }
    }
    if (-not $written) { throw "前のケースのregions.jsonの書き込みが終わりません" }
    return $regionsPath
}

function Show-TestBackground($form) {
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $form.FormBorderStyle = 'None'
    $form.StartPosition = 'Manual'
    $form.Bounds = $bounds
    $form.BackColor = [System.Drawing.Color]::White
    $form.Show()
    $form.Refresh()
    [System.Windows.Forms.Application]::DoEvents()
}

function Start-Watch([switch]$Named) {
    if (-not (Open-Selection)) { throw "見張りを始めるための選択画面が開きません" }
    if ($Named) { [E2E]::Press($VK.One) }
    [E2E]::Press($VK.W)
    if (-not (Wait-Until { (Test-Watch) -and -not (Test-Overlay) })) { throw "見張りが始まりません" }
}

try {
    Add-Type -AssemblyName System.Windows.Forms
    Get-Process Wakudori -ErrorAction SilentlyContinue | Stop-Process -Force
    Remove-Item (Join-Path $cfgDir "regions.json") -ErrorAction SilentlyContinue
    # 初期範囲が主モニターの中央に来るようにして, 見張りまで同じ範囲を使う.
    $primary = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    [System.Windows.Forms.Cursor]::Position = [System.Drawing.Point]::new(
        ($primary.X + [int]($primary.Width / 2)), ($primary.Y + [int]($primary.Height / 2)))
    Write-Settings $null
    Restart-App
    Check "起動してお知らせが出ない" (
        $script:proc.WaitForInputIdle(10000) -and -not $script:proc.HasExited -and (Get-Wins).Count -eq 0)

    # 1. captureKeyなし: Aで撮る
    $n = Get-Shots
    $selected = Open-Selection
    Check "1a 選択画面が開く" $selected
    if ($selected) {
        [E2E]::Press($VK.A)
        Check "1a Aで撮る" (Wait-Until { (Get-Shots) -eq $n + 1 })
        Check "1a 撮ったら閉じる" (Wait-Until { -not (Test-Overlay) })
    }
    Reset-Screens "1a"

    # 1. Enterもこれまでどおり撮る
    $n = Get-Shots
    $selected = Open-Selection
    Check "1b 選択画面が開く" $selected
    if ($selected) {
        [E2E]::Press($VK.Enter)
        Check "1b Enterで撮る" (Wait-Until { (Get-Shots) -eq $n + 1 })
    }
    Reset-Screens "1b"

    # 1c. 編集を開く, 変更を破棄せずに戻る, 保存して閉じる.
    Invoke-Case "1c" {
        $n = Get-Shots
        Check "1c 選択画面が開く" (Open-Selection) -Required
        Check "1c STAでクリップボードを確認できる" (
            [Threading.Thread]::CurrentThread.GetApartmentState() -eq [Threading.ApartmentState]::STA) -Required
        # 前の撮影でコピーした画像を拾わないようにする.
        [System.Windows.Forms.Clipboard]::Clear()
        [E2E]::Press($VK.E)
        Check "1c Eで編集の窓が前面に開く" (Wait-Until { Test-Edit -Foreground }) -Required
        Check "1c Eではファイルに保存しない" ((Get-Shots) -eq $n)
        Check "1c Eでクリップボードに画像をコピーする" (
            Wait-Until { [System.Windows.Forms.Clipboard]::ContainsImage() })
        Save-Screen "1c-open"

        # 窓の右下の角の少し内側から右へ120px, 下へ80px引くと, 窓の大きさが変わる.
        $before = [E2E]::WindowBounds([E2E]::ForegroundWindow($script:proc.Id))
        $cornerX = $before.Right - 3
        $cornerY = $before.Bottom - 3
        [E2E]::Drag($cornerX, $cornerY, ($cornerX + 120), ($cornerY + 80), 0)
        $after = [E2E]::WindowBounds([E2E]::ForegroundWindow($script:proc.Id))
        Check "1c 窓の右下の角を引くと大きさが変わる" (
            (($after.Right - $after.Left) - ($before.Right - $before.Left)) -ge 100 -and
            (($after.Bottom - $after.Top) - ($before.Bottom - $before.Top)) -ge 60)
        Save-Screen "1c-resized"

        [E2E]::Press($VK.A)
        Check "1c 撮影キーを押しても編集の窓に留まり保存しない" (-not (Wait-Until {
            -not (Test-Edit -Foreground) -or (Get-Shots) -ne $n
        } 500)) -Required
        [E2E]::Press($VK.Esc)
        Check "1c 書き込みがなければEscで確かめずに閉じる" (
            Wait-Until { -not (Test-Edit) -and -not (Test-Notice) }) -Required
        Check "1c 編集の窓を閉じてもファイルに保存しない" ((Get-Shots) -eq $n)

        Check "1c 選択画面を開き直す" (Open-Selection) -Required
        [E2E]::Press($VK.E)
        Check "1c Eで編集の窓を開き直す" (Wait-Until { Test-Edit -Foreground }) -Required
        # 窓の中央から左上40pxと右下40pxの位置を結ぶ.
        $bounds = [E2E]::WindowBounds([E2E]::ForegroundWindow($script:proc.Id))
        $x = [int](($bounds.Left + $bounds.Right) / 2)
        $y = [int](($bounds.Top + $bounds.Bottom) / 2)
        [E2E]::Drag(($x - 40), ($y - 40), ($x + 40), ($y + 40), $VK.Shift)
        Save-Screen "1c-drawn"

        # 文字の道具を選び, 台の真ん中で打つ. 打っている間の画面を残し, Enterで確定しても窓は開いたままにする.
        # 帯の左端から, 縁12 + 帯の左の余白6 + 8つ分(28+2. 選択, ペン, 消しゴム, 四角, 丸, 三角, 線, 矢印) + ボタンの半分14の位置が文字のボタンの中心. 拡大率は100%として扱う.
        # 窓が帯の基準の幅(650)より狭いと帯は縮むので, その分を掛ける(掛けないと帯の何もない所を押し, 2回で最大化してしまう).
        $barScale = [Math]::Min(1.0, ($bounds.Right - $bounds.Left - 24) / 650.0)
        $textButtonX = $bounds.Left + 12 + [int][Math]::Round((6 + 8 * 30 + 14) * $barScale)
        $textButtonY = $bounds.Top + 12 + 22
        [E2E]::Click($textButtonX, $textButtonY)
        # 文字の道具をもう一度押すとサイズの入力欄が出る(H32). 60を打ってEnterで決める.
        [E2E]::Click($textButtonX, $textButtonY)
        Start-Sleep -Milliseconds 300
        Save-Screen "1c-text-size"
        [E2E]::Press([byte]0x36)
        [E2E]::Press([byte]0x30)
        [E2E]::Press($VK.Enter)
        Start-Sleep -Milliseconds 200
        [E2E]::Click($x, $y)
        [E2E]::Press($VK.A)
        [E2E]::Press($VK.B)
        [E2E]::Press($VK.C)
        Start-Sleep -Milliseconds 300
        Save-Screen "1c-typing"
        [E2E]::Press($VK.Enter)
        Start-Sleep -Milliseconds 300
        # 24のままなら「abc」の高さは十数px, 60なら20px以上になる(表示は縮めている)
        $textHeight = Get-ClayRows ($x - 5) ($y - 5) 140 70
        Check "1c サイズの入力欄に打った60で, 文字が大きくなる(高さ$textHeight px)" ($textHeight -ge 20)
        Check "1c 文字を打ってEnterで確定しても編集の窓は開いたまま" (-not (Wait-Until {
            -not (Test-Edit -Foreground) -or (Test-Notice)
        } 500)) -Required

        [E2E]::Press($VK.Esc)
        Check "1c 最初のEscでは編集の窓に留まる" (-not (Wait-Until {
            (Test-Notice) -or -not (Test-Edit -Foreground)
        } 500)) -Required
        [E2E]::Press($VK.Esc)
        Check "1c 次のEscで閉じるか確かめるお知らせが出る" (Wait-Until { Test-Notice -Foreground }) -Required
        [E2E]::Press($VK.Esc)
        Check "1c お知らせをEscで取りやめると編集の窓に戻る" (
            Wait-Until { -not (Test-Notice) -and (Test-Edit -Foreground) }) -Required

        $beforeSave = @(Get-ChildItem $shots -Filter *.png -Name)
        [E2E]::Press($VK.S, $VK.Ctrl)
        Check "1c Ctrl+SでPNGが1つ増える" (
            Wait-Until { (Get-Shots) -eq $n + 1 -and (Test-Edit -Foreground) }) -Required
        $savedPng = Get-ChildItem $shots -Filter *.png | Where-Object { $_.Name -notin $beforeSave }
        $captureLog = Join-Path $cfgDir "captures.log"
        $savedRecord = "`t" + $savedPng.FullName
        [E2E]::Press($VK.S, $VK.Ctrl)
        # 同じパスに2回保存した記録があれば, 2回目のキーでも保存が行われたと分かる.
        Check "1c 2回目のCtrl+Sで同じPNGを上書きする" (Wait-Until {
            if ((Get-Shots) -ne $n + 1) { return $false }
            $records = @(Get-Content -LiteralPath $captureLog | Where-Object { $_.EndsWith($savedRecord) })
            $records.Count -eq 2 -and (Test-Edit -Foreground)
        }) -Required
        [E2E]::Press($VK.Esc)
        Check "1c 保存後に変更がなければEscで確かめずに閉じる" (
            Wait-Until { -not (Test-Edit) -and -not (Test-Notice) }) -Required
    } ([ref]$false)

    # 1d. Alt+S(H26): 選択画面では閉じて設定画面を開く. 編集の窓では窓を開いたまま設定画面を開く.
    # Alt+Mはマニュアルをブラウザーで開くので, ここでは確かめない(ブラウザーの初めての起動の窓が残るため).
    Invoke-Case "1d" {
    $selected = Open-Selection
    Check "1d 選択画面が開く" $selected
    if ($selected) {
        [E2E]::Press($VK.S, $VK.Alt)
        Check "1d 選択画面でAlt+Sを押すと, 選択画面を閉じて設定画面を開く" (Wait-Until {
            -not (Test-Overlay) -and (Test-Settings)
        })
        Save-Screen "1d-settings"
        [E2E]::Press($VK.Esc)
        Check "1d 設定画面はEscで閉じる" (Wait-Until { -not (Test-Settings) })
    }
    Reset-Screens "1d"
    $selected = Open-Selection
    if ($selected) {
        [E2E]::Press($VK.E)
        $opened = Wait-Until { Test-Edit -Foreground }
        Check "1d Eで編集の窓が開く" $opened
        if ($opened) {
            [E2E]::Press($VK.S, $VK.Alt)
            Check "1d 編集の窓でAlt+Sを押すと, 窓を開いたまま設定画面を開く" (Wait-Until {
                (Test-Settings) -and (Test-Edit)
            })
            [E2E]::Press($VK.Esc)
            Check "1d 設定画面を閉じても編集の窓は残る" (Wait-Until { -not (Test-Settings) -and (Test-Edit) })
        }
    }
    } ([ref]$false)

    # 1e. 編集の窓の最大化と元に戻す. ほかのソフトが前面のときのEscでは閉じない.
    Invoke-Case "1e" {
        Check "1e 選択画面が開く" (Open-Selection) -Required
        [E2E]::Press($VK.E)
        Check "1e Eで編集の窓が前面に開く" (Wait-Until { Test-Edit -Foreground }) -Required
        $window = [E2E]::ForegroundWindow($script:proc.Id)
        $normal = [E2E]::WindowBounds($window)

        # 帯の右端は 閉じる(幅28), 最大化(28), 最小化(28)が30ずつで並び, 右の余白は6. 拡大率は100%として扱う.
        # 閉じるのボタンの中心は窓の右から 縁12 + 余白6 + 14, 最大化はその30左.
        $workArea = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
        [E2E]::Click(($normal.Right - 12 - 6 - 14 - 30), ($normal.Top + 12 + 22))
        $maximized = Wait-Until {
            $b = [E2E]::WindowBounds($window)
            [Math]::Abs($b.Left - $workArea.Left) -le 2 -and [Math]::Abs($b.Top - $workArea.Top) -le 2 -and
            [Math]::Abs($b.Right - $workArea.Right) -le 2 -and [Math]::Abs($b.Bottom - $workArea.Bottom) -le 2
        }
        Check "1e 最大化のボタンで窓が作業領域いっぱいになる" $maximized
        Save-Screen "1e-maximized"

        # 最大化中は縁がなく, 帯が窓の上端から始まる. 同じ位置のボタンは「元に戻す」.
        $max = [E2E]::WindowBounds($window)
        [E2E]::Click(($max.Right - 6 - 14 - 30), ($max.Top + 22))
        $restored = Wait-Until {
            $b = [E2E]::WindowBounds($window)
            [Math]::Abs($b.Left - $normal.Left) -le 2 -and [Math]::Abs($b.Top - $normal.Top) -le 2 -and
            [Math]::Abs($b.Right - $normal.Right) -le 2 -and [Math]::Abs($b.Bottom - $normal.Bottom) -le 2
        }
        Check "1e 元に戻すのボタンで元の位置と大きさに戻る" $restored

        # 前面がほかのソフトのときは, Escを押しても編集の窓は閉じない.
        $background = New-Object System.Windows.Forms.Form
        try {
            Show-TestBackground $background
            $background.Activate()
            $inBackground = Wait-Until { [E2E]::ForegroundWindow($script:proc.Id) -eq [IntPtr]::Zero }
            Check "1e 前面の窓がWakudoriの窓でない" $inBackground -Required
            [E2E]::Press($VK.Esc)
            Start-Sleep -Seconds 1
            Check "1e ほかのソフトが前面のときのEscでは編集の窓は閉じない" (Test-Edit)
        }
        finally {
            $background.Close()
            $background.Dispose()
        }
    } ([ref]$false)

    # 1f. 開いたときはペンを選んでいる(H28): 修飾キーなしのドラッグで線が引け, 書き込みがあるのでEscで確かめが出る.
    Invoke-Case "1f" {
        $selected = Open-Selection
        Check "1f 選択画面が開く" $selected -Required
        [E2E]::Press($VK.E)
        Check "1f Eで編集の窓が前面に開く" (Wait-Until { Test-Edit -Foreground }) -Required
        $bounds = [E2E]::WindowBounds([E2E]::ForegroundWindow($script:proc.Id))
        $x = [int](($bounds.Left + $bounds.Right) / 2)
        $y = [int](($bounds.Top + $bounds.Bottom) / 2) + 20
        [E2E]::Drag(($x - 60), ($y - 20), ($x + 60), ($y + 20), 0)
        Save-Screen "1f-pen"
        [E2E]::Press($VK.Esc)
        Check "1f ペンで書いたあとのEscでは, 閉じる前に確かめる" (Wait-Until { Test-Notice -Foreground }) -Required
        [E2E]::Press($VK.Esc)
        Check "1f 確かめを取りやめると編集の窓に戻る" (Wait-Until { -not (Test-Notice) -and (Test-Edit -Foreground) }) -Required
        $n = Get-Shots
        [E2E]::Press($VK.S, $VK.Ctrl)
        Check "1f Ctrl+Sで保存する" (Wait-Until { (Get-Shots) -eq $n + 1 }) -Required
        [E2E]::Press($VK.Esc)
        Check "1f 保存の後のEscで確かめずに閉じる" (Wait-Until { -not (Test-Edit) -and -not (Test-Notice) }) -Required
    } ([ref]$false)

    # 1g. 道具の設定(H32): 四角を選んでもう一度押すと太さと塗りが出る. 塗りは次の図形1つだけ.
    # 赤の塗りを選んで四角を置き, もう1つ四角を置くと, 2つ目は塗られない. 置いた四角を選んで四角のボタンを押すと, その四角の塗りを変えられる.
    Invoke-Case "1g" {
        Check "1g 選択画面が開く" (Open-Selection) -Required
        [E2E]::Press($VK.E)
        Check "1g Eで編集の窓が前面に開く" (Wait-Until { Test-Edit -Foreground }) -Required
        $bounds = [E2E]::WindowBounds([E2E]::ForegroundWindow($script:proc.Id))
        # 帯の位置は拡大率100%として計算する. 窓が狭いと帯は縮む(EditForm.Toolbar.csのToolbarScale. 帯の幅の基準650).
        $barScale = [Math]::Min(1.0, ($bounds.Right - $bounds.Left - 24) / 650.0)
        $barLeft = $bounds.Left + 12
        $barTop = $bounds.Top + 12
        $rectButtonLeft = $barLeft + [int][Math]::Round((6 + 3 * 30) * $barScale)
        $rectButtonX = $rectButtonLeft + [int][Math]::Round(14 * $barScale)
        $buttonY = $barTop + 22
        $buttonHeight = [int][Math]::Round(28 * $barScale)
        # 設定はボタンの左下から出る: 余白6, 見出し36, 1行目は太さ(高さ28), 2行目は塗り(なし, クレイ, 赤, ... 26ずつ).
        $popTop = $barTop + [int][Math]::Floor((44 - $buttonHeight) / 2) + $buttonHeight
        $redX = $rectButtonLeft + 6 + 36 + 2 * 26 + 13
        $redY = $popTop + 6 + 28 + 14
        $x = [int](($bounds.Left + $bounds.Right) / 2)
        $y = [int](($bounds.Top + $bounds.Bottom) / 2) + 20
        $empty = @(($x + 160), ($y + 60))

        [E2E]::Click($rectButtonX, $buttonY)
        [E2E]::Click($rectButtonX, $buttonY)
        Start-Sleep -Milliseconds 300
        Save-Screen "1g-rect-options"
        [E2E]::Click($redX, $redY)
        [E2E]::Drag(($x - 130), ($y - 30), ($x - 40), ($y + 30), 0)
        [E2E]::Click($empty[0], $empty[1]) # 選択を外す(選んだままだと, 四角のボタンはその四角の設定を出す)
        [E2E]::Click($rectButtonX, $buttonY)
        [E2E]::Drag(($x + 40), ($y - 30), ($x + 130), ($y + 30), 0)
        [E2E]::Click($empty[0], $empty[1])
        Start-Sleep -Milliseconds 300
        Save-Screen "1g-two-rects"
        $first = Get-ScreenColor ($x - 85) $y
        $second = Get-ScreenColor ($x + 85) $y
        Check "1g 塗りを選んで置いた四角は赤で塗られる($first)" (Test-Red $first)
        Check "1g 2つ目の四角は塗られない($second)" (-not (Test-Red $second))

        # 2つ目の四角の左の辺をクリックして選び, 四角のボタンを押して赤の塗りを選ぶ.
        [E2E]::Click(($x + 40), $y)
        [E2E]::Click($rectButtonX, $buttonY)
        Start-Sleep -Milliseconds 300
        Save-Screen "1g-selected-options"
        [E2E]::Click($redX, $redY)
        [E2E]::Click($empty[0], $empty[1])
        Start-Sleep -Milliseconds 300
        $second = Get-ScreenColor ($x + 85) $y
        Check "1g 選んだ四角は, 四角のボタンの設定で塗りが変わる($second)" (Test-Red $second)

        $n = Get-Shots
        [E2E]::Press($VK.S, $VK.Ctrl)
        Check "1g Ctrl+Sで保存する" (Wait-Until { (Get-Shots) -eq $n + 1 }) -Required
        [E2E]::Press($VK.Esc)
        Check "1g 保存の後のEscで閉じる" (Wait-Until { -not (Test-Edit) -and -not (Test-Notice) }) -Required
    } ([ref]$false)

    # 1h. 消しゴム(H29): ペンの線はこすった所だけ消え, 図形は触れたら丸ごと消える. 元に戻すで戻る.
    Invoke-Case "1h" {
        Check "1h 選択画面が開く" (Open-Selection) -Required
        [E2E]::Press($VK.E)
        Check "1h Eで編集の窓が前面に開く" (Wait-Until { Test-Edit -Foreground }) -Required
        $bounds = [E2E]::WindowBounds([E2E]::ForegroundWindow($script:proc.Id))
        $barScale = [Math]::Min(1.0, ($bounds.Right - $bounds.Left - 24) / 650.0)
        $barLeft = $bounds.Left + 12
        $buttonY = $bounds.Top + 12 + 22
        $eraserX = $barLeft + [int][Math]::Round((6 + 2 * 30 + 14) * $barScale)
        $rectButtonX = $barLeft + [int][Math]::Round((6 + 3 * 30 + 14) * $barScale)
        $x = [int](($bounds.Left + $bounds.Right) / 2)
        $y = [int](($bounds.Top + $bounds.Bottom) / 2) - 10

        # 開いたときはペン. 横に1本引き, 四角を1つ置く.
        [E2E]::Drag(($x - 100), $y, ($x + 100), $y, 0)
        [E2E]::Click($rectButtonX, $buttonY)
        [E2E]::Drag(($x - 60), ($y + 40), ($x + 60), ($y + 90), 0)
        [E2E]::Click($eraserX, $buttonY)
        Start-Sleep -Milliseconds 300
        Save-Screen "1h-before"
        Check "1h ペンの線が引けている" ((Test-ClayNear $x $y) -and (Test-ClayNear ($x - 80) $y))
        Check "1h 四角が置けている" (Test-ClayNear ($x - 30) ($y + 40))

        # 線の真ん中を縦にこする. 四角の上の辺の真ん中をクリックする.
        [E2E]::Drag($x, ($y - 30), $x, ($y + 20), 0)
        [E2E]::Click($x, ($y + 40))
        Start-Sleep -Milliseconds 300
        Save-Screen "1h-erased"
        Check "1h こすった所のペンの線が消える" (-not (Test-ClayNear $x $y))
        Check "1h こすっていない所のペンの線は残る" ((Test-ClayNear ($x - 80) $y) -and (Test-ClayNear ($x + 80) $y))
        Check "1h 辺に触れた四角は丸ごと消える" (-not (Test-ClayNear ($x - 30) ($y + 40)))

        [E2E]::Press($VK.Z, $VK.Ctrl)
        Start-Sleep -Milliseconds 300
        Check "1h 元に戻すと四角が戻る" (Test-ClayNear ($x - 30) ($y + 40))
        [E2E]::Press($VK.Z, $VK.Ctrl)
        Start-Sleep -Milliseconds 300
        Save-Screen "1h-undone"
        Check "1h もう一度元に戻すとペンの線がつながる" (Test-ClayNear $x $y)

        # 選んでいる消しゴムをもう一度押すと大きさが出る(H31). 大(半径32)を選び, 線の別の所を縦にこする.
        # 選択肢は消しゴムのボタンの左下から横に並ぶ: 余白6, 小, 中, 大(34ずつ).
        [E2E]::Click($eraserX, $buttonY)
        Start-Sleep -Milliseconds 300
        Save-Screen "1h-sizes"
        $eraserLeft = $barLeft + [int][Math]::Round((6 + 2 * 30) * $barScale)
        $eraserBottom = $bounds.Top + 12 + 22 + [int][Math]::Round(14 * $barScale)
        [E2E]::Click(($eraserLeft + 6 + 2 * 34 + 17), ($eraserBottom + 6 + 17))
        [E2E]::Drag(($x + 40), ($y - 50), ($x + 40), ($y + 5), 0)
        Start-Sleep -Milliseconds 300
        Save-Screen "1h-large"
        Check "1h 大の消しゴムは広く消す(中心から20px)" (-not (Test-ClayNear ($x + 60) $y) -and -not (Test-ClayNear ($x + 20) $y))
        Check "1h 大の消しゴムでも届かない所は残る(中心から45px)" ((Test-ClayNear ($x + 85) $y) -and (Test-ClayNear ($x - 5) $y))

        $n = Get-Shots
        [E2E]::Press($VK.S, $VK.Ctrl)
        Check "1h Ctrl+Sで保存する" (Wait-Until { (Get-Shots) -eq $n + 1 }) -Required
        [E2E]::Press($VK.Esc)
        Check "1h 保存の後のEscで閉じる" (Wait-Until { -not (Test-Edit) -and -not (Test-Notice) }) -Required
    } ([ref]$false)

    # 2. captureKeyをqにすると, 開き直すだけでQで撮れる. Aでは撮らない
    Write-Settings "q"
    $n = Get-Shots
    $selected = Open-Selection
    Check "2 選択画面が開く" $selected
    if ($selected) {
        [E2E]::Press($VK.A)
        Start-Sleep -Seconds 2
        $selected = (Get-Shots) -eq $n -and (Test-Overlay -Foreground)
        Check "2 Aでは撮らない" $selected
        if ($selected) {
            [E2E]::Press($VK.Q)
            Check "2 Qで撮る" (Wait-Until { (Get-Shots) -eq $n + 1 })
        }
    }
    Reset-Screens "2"

    # 3. 使えないキー(E)なら, お知らせを出してAを使う
    Write-Settings "E"
    Check-InvalidCaptureKey "3"
    Reset-Screens "3"

    # 3b. 英字のほかのキー(F2)も撮影キーにできる(H20)
    Write-Settings "F2"
    $n = Get-Shots
    $selected = Open-Selection
    Check "3b 選択画面が開く" $selected
    if ($selected) {
        [E2E]::Press($VK.F2)
        Check "3b F2で撮る" (Wait-Until { (Get-Shots) -eq $n + 1 })
    }
    Reset-Screens "3b"

    # 3c. 数字は範囲の呼び出しに使うので, 撮影キーに設定するとお知らせが出る(H20)
    Write-Settings "1"
    Check-InvalidCaptureKey "3c"
    Reset-Screens "3c"

    # 4. 前回の範囲を見張り, 白・青・青地に赤の3枚を撮る. 小さな変化では撮らない.
    $watchKeySent = [ref]$false
    $watchBackground = [System.Windows.Forms.Form]::new()
    try {
        Invoke-Case "4" {
            Write-Settings $null
            $watchBackground.TopMost = $true
            Show-TestBackground $watchBackground
            $watchBackground.Activate()
            Write-Host ("  4 テスト用の窓にフォーカスがある: " +
                ([E2E]::ForegroundWindow($PID) -eq $watchBackground.Handle))
            Check "4 選択画面が開く" (Open-Selection) -Required
            $watchKeySent.Value = $true
            [E2E]::Press($VK.W)
            Check "4 選択画面が閉じて見張りの窓が出る" (Wait-Until { -not (Test-Overlay) -and (Test-Watch) }) -Required

            $watchFolder = [ref]''
            Check "4 001.pngができる" (Wait-Until {
                $folder = Get-ChildItem -LiteralPath $shots -Directory -Filter '見張り_*' | Select-Object -First 1
                if ($null -eq $folder -or -not (Test-Path -LiteralPath (Join-Path $folder.FullName '001.png') -PathType Leaf)) {
                    return $false
                }
                $watchFolder.Value = $folder.FullName
                return $true
            } 10000) -Required
            $second = Join-Path $watchFolder.Value '002.png'
            Check "4 色を変える前は002.pngがない" (-not (Test-Path -LiteralPath $second)) -Required
            $watchBackground.BackColor = [System.Drawing.Color]::Blue
            $watchBackground.Refresh()
            [System.Windows.Forms.Application]::DoEvents()
            Check "4 青に変えると002.pngができる" (Wait-Until { Test-Path -LiteralPath $second -PathType Leaf } 10000) -Required

            $third = Join-Path $watchFolder.Value '003.png'
            # ポインタくらいの小さな変化(800x600のうち24x24. 全体の0.2%に届かない)では撮らない.
            $pointer = [System.Windows.Forms.Panel]::new()
            $pointer.BackColor = [System.Drawing.Color]::Black
            $pointer.Size = [System.Drawing.Size]::new(24, 24)
            $pointer.Location = [System.Drawing.Point]::new(
                ([int]($watchBackground.ClientSize.Width / 2 - 300)),
                ([int]($watchBackground.ClientSize.Height / 2 - 200)))
            $watchBackground.Controls.Add($pointer)
            $watchBackground.Refresh()
            [System.Windows.Forms.Application]::DoEvents()
            Check "4 ポインタくらいの小さな変化では5秒待っても003.pngができない" (-not (Wait-Until { Test-Path -LiteralPath $third } 5000)) -Required
            $panel = [System.Windows.Forms.Panel]::new()
            $panel.BackColor = [System.Drawing.Color]::Red
            # 800x600のうち400x40は3.3%. 全体のしきい値0.2%を超えるので撮る.
            $panel.Size = [System.Drawing.Size]::new(400, 40)
            $panel.Location = [System.Drawing.Point]::new(
                ([int](($watchBackground.ClientSize.Width - $panel.Width) / 2)),
                ([int](($watchBackground.ClientSize.Height - $panel.Height) / 2)))
            $watchBackground.Controls.Add($panel)
            $watchBackground.Refresh()
            [System.Windows.Forms.Application]::DoEvents()
            Write-Host ("  4 赤い長方形を出した窓にフォーカスがある: " +
                ([E2E]::ForegroundWindow($PID) -eq $watchBackground.Handle))
            Check "4 赤い長方形を出すと003.pngができる" (Wait-Until { Test-Path -LiteralPath $third -PathType Leaf } 10000) -Required
            # 色判定で中断しても, 判定対象の画像を成果物に残す.
            New-Item -ItemType Directory -Force -Path $screens | Out-Null
            Copy-Item -LiteralPath $third -Destination (Join-Path $screens '4 撮影 003.png')
            $bitmap = [System.Drawing.Bitmap]::new($third)
            try { Check "4 003.pngの中央付近に赤い長方形が写る" (Test-RedRectangle $bitmap) -Required }
            finally { $bitmap.Dispose() }

            $fourth = Join-Path $watchFolder.Value '004.png'
            Check "4 5秒間変化がなければ004.pngはできない" (-not (Wait-Until { Test-Path -LiteralPath $fourth } 5000)) -Required
            Check "4 見張りが続いている" (Test-Watch) -Required
            # ほかの最前面の窓が前に出ても, 枠は2秒以内に上へ戻る.
            [E2E]::RaiseTopmost($watchBackground.Handle)
            Write-Host ("  4 テスト用の窓を前に出した直後に枠が上にある: " +
                [E2E]::IsAbove($script:proc.Id, 'Wakudori - 見張り中', $watchBackground.Handle))
            Check "4 ほかの最前面の窓が前に出ても枠が上に戻る" (Wait-Until {
                [E2E]::IsAbove($script:proc.Id, 'Wakudori - 見張り中', $watchBackground.Handle) } 3000)
            Save-Screen "4 見張り中"
            [E2E]::Press($VK.F12, $VK.Ctrl)
            Check "4 ホットキーで見張りが止まり終了の知らせが出る" (Wait-Until { -not (Test-Watch) -and (Test-WatchDone) }) -Required
            Save-Screen "4 止めた"

            $captureLog = Join-Path $cfgDir "captures.log"
            $folderRecord = "`tfolder`t3`t" + $watchFolder.Value
            $records = @(if (Test-Path -LiteralPath $captureLog -PathType Leaf) {
                Get-Content -LiteralPath $captureLog | Where-Object { $_.EndsWith($folderRecord) }
            })
            Check "4 captures.logに3枚と記録される" ($records.Count -eq 1)
            # 止めたあとも範囲を変えて, 撮影が再開しないことを確かめる.
            $panel.Hide()
            $watchBackground.Refresh()
            [System.Windows.Forms.Application]::DoEvents()
            Check "4 止めたあと5秒待っても画像は3枚のまま" (-not (Wait-Until {
                @(Get-ChildItem -LiteralPath $watchFolder.Value -File -Filter '*.png').Count -ne 3
            } 5000))
            # 枠と札が保存範囲に入っていないかを, 画面全体の画像と見比べられるようにする.
            foreach ($file in '001.png', '002.png') {
                Copy-Item -LiteralPath (Join-Path $watchFolder.Value $file) -Destination (Join-Path $screens "4 撮影 $file")
            }
        } $watchKeySent
    }
    finally { $watchBackground.Dispose() }

    # 5. Wは見張りのキーなので, 撮影キーに設定するとお知らせが出る.
    Write-Settings "w"
    Check-InvalidCaptureKey "5"
    # 6. 常駐しているWakudoriに頼んで撮る(H30): 頼んだ窓が範囲に重なっていれば, 撮る間だけ隠す.
    Invoke-Case "6" {
        $background = New-Object System.Windows.Forms.Form
        $cover = New-Object System.Windows.Forms.Form
        try {
            Show-TestBackground $background
            $b = $background.Bounds
            # 頼む側のアプリの窓の代わり. 赤い窓を範囲に重ねる
            $cover.FormBorderStyle = 'None'
            $cover.StartPosition = 'Manual'
            $cover.Bounds = [System.Drawing.Rectangle]::new(($b.X + 100), ($b.Y + 100), 400, 300)
            $cover.BackColor = [System.Drawing.Color]::Red
            $cover.TopMost = $true
            $cover.Show()
            $cover.Refresh()
            [System.Windows.Forms.Application]::DoEvents()

            $regionsPath = Wait-RegionsWritten
            $region = @{ name = "request-test"; x = ($b.X + 200); y = ($b.Y + 200); width = 100; height = 80 }
            @{ regions = @($region) } | ConvertTo-Json | Set-Content -Encoding utf8NoBOM $regionsPath

            # 撮った画像は保存先($shots)の外に置く. 後のケースは$shotsの最新のPNGでregions.jsonの書き込みを待つため
            $requestDir = Join-Path ([IO.Path]::GetTempPath()) "wakudori-request"
            New-Item -ItemType Directory -Force -Path $requestDir | Out-Null
            function Request-Center([string]$name, [string]$extra) {
                $png = Join-Path $requestDir "$name.png"
                $code = [E2E]::RequestCapture("capture=request-test`nout=$png$extra")
                if ($code -ne 0) { return @{ Code = $code } }
                $bmp = [System.Drawing.Bitmap]::new($png)
                try { return @{ Code = $code; Color = $bmp.GetPixel(50, 40); Size = $bmp.Size } } finally { $bmp.Dispose() }
            }

            $r = Request-Center "covered" ""
            Check "6 常駐に頼むと成功(0)が返る($($r.Code))" ($r.Code -eq 0) -Required
            Check "6 撮った画像は範囲の大きさ($($r.Size))" ($r.Size.Width -eq 100 -and $r.Size.Height -eq 80)
            Check "6 隠す窓を渡さなければ, 重なった窓ごと撮る($($r.Color))" (Test-Red $r.Color)

            $r = Request-Center "hidden" "`nhide=$($cover.Handle.ToInt64())"
            Check "6 頼んだ窓が範囲に重なっていれば, 隠して後ろを撮る($($r.Code), $($r.Color))" (
                $r.Code -eq 0 -and $r.Color.R -ge 240 -and $r.Color.G -ge 240 -and $r.Color.B -ge 240)
            Check "6 撮った後, 頼んだ窓は見えている" ([E2E]::IsWindowVisible($cover.Handle))
            # 頼んだ側は返事を待つ間は描き直さないので, 戻ったあとに描かせ, 画面に赤が出るのを待ってから確かめる
            $cover.Refresh()
            [System.Windows.Forms.Application]::DoEvents()
            Wait-Until { Test-Red (Get-ScreenColor ($region.x + 50) ($region.y + 40)) } 3000 | Out-Null
            $r = Request-Center "again" ""
            Check "6 隠した窓は元に戻っていて, また写る($($r.Color))" ($r.Code -eq 0 -and (Test-Red $r.Color))

            # マニュアルに載せている例のファイル(tools/request/)を, そのまま使って頼む
            Add-Type -Path (Join-Path $root "tools\request\WakudoriRequest.cs")
            $csPng = Join-Path $requestDir "sample-cs.png"
            $code = [WakudoriRequest]::Capture("request-test", $csPng, $false, [IntPtr]::Zero)
            Check "6 C#の例で頼むと撮れる($code)" ($code -eq 0 -and (Test-Path -LiteralPath $csPng))
            $pyPng = Join-Path $requestDir "sample-py.png"
            & python (Join-Path $root "tools\request\wakudori_request.py") "request-test" $pyPng
            $code = $LASTEXITCODE
            Check "6 Pythonの例で頼むと撮れる($code)" ($code -eq 0 -and (Test-Path -LiteralPath $pyPng))

            # --list --out: 範囲の一覧をファイルに書く(VBAなど向け)
            $listFile = Join-Path $requestDir "regions.txt"
            $p = Start-Process -FilePath $Exe -ArgumentList @("--list", "--out", "`"$listFile`"") -Wait -PassThru
            $listText = if (Test-Path -LiteralPath $listFile) { [IO.File]::ReadAllText($listFile, [Text.Encoding]::UTF8) } else { "" }
            Check "6 --list --outで範囲の一覧をファイルに書く($($p.ExitCode))" (
                $p.ExitCode -eq 0 -and $listText -eq "request-test`t$($region.x)`t$($region.y)`t100`t80`r`n")

            # PowerPointのアドインにホームタブのボタンを入れるスクリプト(tools/powerpoint/add_ribbon.ps1).
            # PowerPointはないので, ppamと同じ作りの最小のzipで, 2回入れても1つだけになることを見る
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $fake = Join-Path $requestDir "fake.ppam"
            $fakeDir = Join-Path $requestDir "fake"
            New-Item -ItemType Directory -Force -Path (Join-Path $fakeDir "_rels") | Out-Null
            Set-Content -LiteralPath (Join-Path $fakeDir "[Content_Types].xml") -Encoding utf8NoBOM -Value '<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"></Types>'
            Set-Content -LiteralPath (Join-Path $fakeDir "_rels/.rels") -Encoding utf8NoBOM -Value '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"></Relationships>'
            [IO.Compression.ZipFile]::CreateFromDirectory($fakeDir, $fake)
            $ribbon = Join-Path $root "tools\powerpoint\add_ribbon.ps1"
            & powershell -NoProfile -ExecutionPolicy Bypass -File $ribbon $fake | Out-Null
            & powershell -NoProfile -ExecutionPolicy Bypass -File $ribbon $fake | Out-Null
            $zip = [IO.Compression.ZipFile]::OpenRead($fake)
            try {
                $names = @($zip.Entries | ForEach-Object { $_.FullName })
                $relsReader = New-Object IO.StreamReader(($zip.Entries | Where-Object { $_.FullName -eq "_rels/.rels" }).Open())
                $rels = $relsReader.ReadToEnd(); $relsReader.Dispose()
                $typesReader = New-Object IO.StreamReader(($zip.Entries | Where-Object { $_.FullName -eq "[Content_Types].xml" }).Open())
                $types = $typesReader.ReadToEnd(); $typesReader.Dispose()
            } finally { $zip.Dispose() }
            Check "6 リボンのスクリプトでボタンの定義が1つだけ入る" (
                @($names | Where-Object { $_ -eq "customUI/customUI14.xml" }).Count -eq 1 -and
                ([regex]::Matches($rels, "rWakudoriUI")).Count -eq 1 -and $types -match 'Extension="xml"')

            Check "6 ない範囲の名前には2が返る" ([E2E]::RequestCapture("capture=no-such-region") -eq 2)
            Check "6 読めない頼みには1が返る" ([E2E]::RequestCapture("capture=request-test`nfoo=1") -eq 1)
            Save-Screen "6-request"
        }
        finally {
            $cover.Dispose()
            $background.Dispose()
            if ($requestDir) { Remove-Item $requestDir -Recurse -Force -ErrorAction SilentlyContinue }
        }
    } ([ref]$false)

    Reset-Screens "5"

    # T5の回帰確認. 見張りが安定して撮れるよう, 主モニターに白い窓を出す.
    $background = New-Object System.Windows.Forms.Form
    try {
        Show-TestBackground $background
        $bounds = $background.Bounds
        [System.Windows.Forms.Cursor]::Position = [System.Drawing.Point]::new(($bounds.X + 200), ($bounds.Y + 200))

        $regionsPath = Wait-RegionsWritten
        Write-Settings $null
        $region = @{ name = "watch-regression"; x = ($bounds.X + 200); y = ($bounds.Y + 200); width = 320; height = 240 }
        @{ regions = @($region) } | ConvertTo-Json | Set-Content -Encoding utf8NoBOM $regionsPath
        Start-Watch -Named
        $last = (Get-Content -Raw $regionsPath | ConvertFrom-Json).last
        Check "T5 R2 見張った範囲の座標だけを保存する" ($last.x -eq $region.x -and $last.y -eq $region.y -and
            $last.width -eq $region.width -and $last.height -eq $region.height -and $null -eq $last.name)
        $singleShotDir = Join-Path $shots "single"
        New-Item -ItemType Directory -Path $singleShotDir | Out-Null
        Write-Settings $null $singleShotDir
        [E2E]::Press($VK.F12, $VK.Ctrl)
        if (-not (Wait-Until { Test-WatchDone })) { throw "見張りの終了通知が出ません" }
        [E2E]::Press($VK.F12, $VK.Ctrl)
        if (-not (Wait-Until { Test-Overlay } 3000)) { throw "終了通知が出た後に選択画面が開きません" }
        Check "T5 R1 撮影を開くと終了通知がすぐ閉じる" (-not (Test-WatchDone))
        if (-not (Wait-Until { Test-Overlay -Foreground })) { throw "選択画面が前面に来ません" }
        [E2E]::Press($VK.Enter)
        if (-not (Wait-Until { @(Get-ChildItem $singleShotDir -Filter *.png).Count -eq 1 })) {
            throw "前回の範囲の画像が保存されません"
        }
        $newShot = @(Get-ChildItem $singleShotDir -Filter *.png -Name)
        Check "T5 R2 前回の範囲のファイル名は日時だけ" ($newShot.Count -eq 1 -and $newShot[0] -match '^\d{8}_\d{6}\.png$')

        # ファイルを保存先に指定して, 画像の保存を失敗させる.
        $blockedPath = Join-Path $shots "blocked"
        Set-Content -Path $blockedPath -Value "file"
        Write-Settings $null $blockedPath
        Start-Watch
        if (-not (Wait-Until { (Test-Notice) -and -not (Test-Watch) })) { throw "見張りの保存エラーが出ません" }
        [E2E]::Press($VK.F12, $VK.Ctrl)
        Start-Sleep -Milliseconds 500
        Check "T5 R4 保存エラーを表示中は選択画面を開かない" ((Test-Notice) -and -not (Test-Overlay))
        Reset-Screens "T5 R4"
        if (Test-Notice) { throw "見張りの保存エラーを閉じられません" }

        Write-Settings $null
        $olderFolders = @(Get-ChildItem $shots -Directory -Name)
        Start-Watch
        $savedFolder = [ref]''
        if (-not (Wait-Until {
            $folder = Get-ChildItem $shots -Directory | Where-Object {
                $_.Name -match '^見張り_\d{8}_\d{6}(_\d+)?$' -and
                    $_.Name -notin $olderFolders -and (Test-Path (Join-Path $_.FullName "001.png"))
            } | Select-Object -First 1
            if ($null -eq $folder) { return $false }
            $savedFolder.Value = $folder.FullName
            return $true
        })) { throw "終了前に見張りの画像が保存されません" }
        [E2E]::SendEndSession($script:proc.Id, $false)
        Check "T5 Restart Managerの終了要求が取り消されたら見張りを続ける" (Test-Watch)
        [E2E]::SendEndSession($script:proc.Id, $true)
        Check "T5 Restart Managerの終了要求でプロセスが正常に終了する" (
            (Wait-Until { $script:proc.HasExited }) -and $script:proc.ExitCode -eq 0)
        $folderRecord = "`tfolder`t1`t" + $savedFolder.Value
        $records = @(Get-Content (Join-Path $cfgDir "captures.log") | Where-Object { $_.EndsWith($folderRecord) })
        Check "T5 終了確定時は確定済みフォルダーを記録する" (
            $records.Count -eq 1 -and -not (Test-Watch) -and -not (Test-WatchDone) -and -not (Test-Notice))
    }
    finally {
        $background.Dispose()
    }
}
catch {
    Check "$_" $false
}
finally {
    if ($script:proc -and -not $script:proc.HasExited) { $script:proc | Stop-Process -Force }
    $log = Join-Path $cfgDir "error.log"
    if (Test-Path $log) { Write-Host "error.log:"; Get-Content $log }
    Remove-Item $shots -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ($(if ($script:failed -eq 0) { "ALL PASS" } else { "$($script:failed) FAILED" }))
exit $(if ($script:failed -eq 0) { 0 } else { 1 })
