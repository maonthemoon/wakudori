# PowerPointのアドイン「Paste Region」を作り, PowerPointに登録する(READMEの「入れ方」の2〜10をまとめて行う).
# WakudoriMain.bas, WakudoriEvents.cls, WakudoriButton.cls, WakudoriPanel.txt, WakudoriMessage.txt, customUI14.xmlから, 次を作る.
#   - %APPDATA%\Microsoft\AddIns\WakudoriMacro.ppam: アドイン本体(ホームタブのボタン入り). PowerPointはここから読み込む.
#   - out\WakudoriMacro.pptm: コードを見たり直したりする用.
#   - out\WakudoriMacro.ppam, out\WakudoriMacro.ppam.bak: 上のアドインの元と, ボタンを入れる前のもの(読み込めないときの切り分け用).
#   PowerPointに保存させるのはoutまで. Microsoft Store版のOfficeは, PowerPointが%APPDATA%に保存したものを別の場所へ移し,
#   スクリプトから見えなくなるため. %APPDATA%\Microsoft\AddInsへはスクリプトが写す. outは消してもよい.
# 使い方: build.cmdをダブルクリックする(PowerPointは閉じておく).
# スクリプトからVBAのコードを入れるため, 「VBA プロジェクト オブジェクト モデルへのアクセスを信頼する」を
# 作業の間だけオンにし, 終わったら元に戻す.
$ErrorActionPreference = 'Stop'

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Join-Path $here 'out'
$pptm = Join-Path $outDir 'WakudoriMacro.pptm'
$ppam = Join-Path $outDir 'WakudoriMacro.ppam'
$addinsDir = Join-Path $env:APPDATA 'Microsoft\AddIns'
$installed = Join-Path $addinsDir 'WakudoriMacro.ppam'

$ppSaveAsOpenXMLPresentationMacroEnabled = 25
$ppSaveAsOpenXMLAddin = 30
$vbextCtMSForm = 3
$msoTrue = -1
$msoFalse = 0

if (Get-Process POWERPNT -ErrorAction SilentlyContinue) {
    Write-Host 'PowerPointを閉じてから, もう一度実行してください.'
    exit 1
}
New-Item -ItemType Directory -Force $outDir | Out-Null
New-Item -ItemType Directory -Force $addinsDir | Out-Null

# Officeの版(16.0など)をPowerPointに聞く. 設定のレジストリの場所が版で変わるため.
$probe = New-Object -ComObject PowerPoint.Application
$version = $probe.Version
$probe.Quit()
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($probe) | Out-Null
$probe = $null
[GC]::Collect()
# 閉じきる前に次を起動すると, 設定を変える前のPowerPointにつながるので, 閉じきるまで待つ.
# 30秒待っても残っていたら, 自分で起動したものなので止める(始めにPowerPointが動いていないことは確かめてある).
for ($i = 0; $i -lt 150 -and (Get-Process POWERPNT -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 200 }
Get-Process POWERPNT -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1
Write-Host "Officeの版: $version"
$secKey = "HKCU:\Software\Microsoft\Office\$version\PowerPoint\Security"

# VBAのプロジェクトをスクリプトから触れるようにする(終わったら元に戻す).
# 設定を一度も変えていないと途中のキーもないので, まとめて作る(-Force). 既にあるキーには使わない(中身が消えるため).
if (-not (Test-Path $secKey)) { New-Item -Path $secKey -Force | Out-Null }
$oldAccess = (Get-ItemProperty -Path $secKey -Name AccessVBOM -ErrorAction SilentlyContinue).AccessVBOM
Set-ItemProperty -Path $secKey -Name AccessVBOM -Value 1 -Type DWord

$app = $null
try {
    $app = New-Object -ComObject PowerPoint.Application
    $app.DisplayAlerts = 1  # ppAlertsNone: 確認や警告の画面を出さない(出ると, 隠れたまま待ち続けるため)

    # 前に作ったアドインを読み込んでいると上書きできないので, 外しておく.
    # 別の場所に置いた同じ名前のアドイン(手で入れた前の版)は, パネルとボタンが2つずつにならないよう, 登録から外す.
    $existing = $null
    $old = @()
    foreach ($a in $app.AddIns) {
        if ($a.FullName -ieq $installed) {
            $existing = $a
            $a.Loaded = $msoFalse
        } elseif ($a.Name -ieq 'WakudoriMacro') {
            $a.Loaded = $msoFalse
            $old += $a.Name
            Write-Host "前の版のアドインを登録から外しました: $($a.FullName)"
        }
    }
    foreach ($name in $old) { $app.AddIns.Remove($name) }

    # Microsoft Store版のOfficeは, PowerPointが前に%APPDATA%\Microsoft\AddInsへ保存したもの(手で入れた前の版)を
    # 別の場所に置き, 本物の%APPDATA%のものより先に読む. 残っていると, 写した新しいものの代わりに読み込まれるので消す.
    $shadow = Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.Office.Desktop_*\LocalCache\Roaming\Microsoft\AddIns\WakudoriMacro.ppam'
    foreach ($f in @(Get-ChildItem $shadow -ErrorAction SilentlyContinue)) {
        Remove-Item -LiteralPath $f.FullName
        Write-Host "Store版のOfficeに残っていた前の版のアドインを消しました: $($f.FullName)"
    }

    $pres = $app.Presentations.Add($msoFalse)
    # Microsoft Store版のOfficeは, 外から書き換えたレジストリを見ないので, 上の設定が効かない.
    # その場合は, PowerPointの画面から設定をオンにしてもらう.
    $proj = $null
    $reason = ''
    try { $proj = $pres.VBProject } catch { $reason = $_.Exception.Message }
    if ($null -eq $proj) {
        throw ("VBAのプロジェクトに触れませんでした($reason).`n" +
            'PowerPointの ファイル > オプション > トラスト センター > トラスト センターの設定 > マクロの設定 で, ' +
            '「VBA プロジェクト オブジェクト モデルへのアクセスを信頼する」にチェックを入れ, PowerPointを閉じてから, もう一度実行してください.')
    }

    foreach ($name in 'WakudoriPanel', 'WakudoriMessage') {
        $form = $proj.VBComponents.Add($vbextCtMSForm)
        $form.Name = $name
        $code = $form.CodeModule
        if ($code.CountOfLines -gt 0) { $code.DeleteLines(1, $code.CountOfLines) }
        $code.AddFromString((Get-Content -Raw -Encoding UTF8 (Join-Path $here "$name.txt")))
    }
    foreach ($f in 'WakudoriMain.bas', 'WakudoriEvents.cls', 'WakudoriButton.cls') {
        $proj.VBComponents.Import((Join-Path $here $f)) | Out-Null
    }

    if (Test-Path $pptm) { Remove-Item $pptm }
    if (Test-Path $ppam) { Remove-Item $ppam }
    $pres.SaveAs($pptm, $ppSaveAsOpenXMLPresentationMacroEnabled)
    $pres.SaveAs($ppam, $ppSaveAsOpenXMLAddin)
    $pres.Close()
    if (-not (Test-Path $ppam)) { throw "保存したはずのアドインが見つかりません: $ppam" }

    # ホームタブのボタンを入れる(ボタンを入れる前のものは WakudoriMacro.ppam.bak に残る)
    & (Join-Path $here 'add_ribbon.ps1') $ppam
    # アドインのフォルダーへ写す(前のものは上で読み込みを外してあるので, 上書きできる)
    Copy-Item -LiteralPath $ppam -Destination $installed -Force

    $addin = $existing
    if (-not $addin) { $addin = $app.AddIns.Add($installed) }
    try { $addin.Loaded = $msoTrue } catch {}
    # AutoLoadをオンにしないと, PowerPointを開き直したときに登録が消えている.
    try { $addin.AutoLoad = $msoTrue } catch {}
    if ($addin.Loaded -ne $msoTrue) {
        throw ("PowerPointがアドインを読み込めませんでした: $installed`n" +
            "切り分けのため, ボタンを入れる前の $ppam.bak を別の名前(.ppam)に写し, PowerPointの「開発」>「PowerPoint アドイン」>「新規追加」で読み込めるか試してください.")
    }
    $app.Quit()
    Write-Host "できました."
    Write-Host "  アドイン: $installed"
    Write-Host "  コードを直す用: $pptm"
    Write-Host 'PowerPointを開くと, ホームタブの右端に「Paste Region」が出ます. マクロを有効にするか聞かれたら, 有効にしてください.'
} catch {
    Write-Host "失敗しました: $_"
    Write-Host "場所: build.ps1の$($_.InvocationInfo.ScriptLineNumber)行目: $($_.InvocationInfo.Line.Trim())"
    if ($app) { try { $app.Quit() } catch {} }
    exit 1
} finally {
    if ($null -eq $oldAccess) {
        Remove-ItemProperty -Path $secKey -Name AccessVBOM -ErrorAction SilentlyContinue
    } else {
        Set-ItemProperty -Path $secKey -Name AccessVBOM -Value $oldAccess -Type DWord
    }
}
