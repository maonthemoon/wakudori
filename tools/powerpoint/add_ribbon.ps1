# ppam(またはpptm)に, ホームタブの「Paste Region」ボタン(customUI14.xml)を入れる.
# 使い方: powershell -ExecutionPolicy Bypass -File add_ribbon.ps1 <ppamかpptmのファイル>
# PowerPointで開いている(アドインとして読み込んでいる)ファイルは書き換えられないので, 先にPowerPointを閉じる.
# 元のファイルは<名前>.bakとして残す. 何度実行しても, ボタンは1つだけ入る. Windowsに最初から入っているPowerShell 5.1で動く.
param([Parameter(Mandatory = $true)][string]$Path)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$uiPart = "customUI/customUI14.xml"
$uiType = "http://schemas.microsoft.com/office/2007/relationships/ui/extensibility"
$relId = "rWakudoriUI"
$target = (Resolve-Path -LiteralPath $Path).Path
$ui = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot "customUI14.xml"))
$backup = "$target.bak"
Copy-Item -LiteralPath $target -Destination $backup -Force

$utf8 = New-Object System.Text.UTF8Encoding($false)
function Read-Entry($entry) {
    $reader = New-Object IO.StreamReader($entry.Open(), $utf8)
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}
function Write-Entry($zip, [string]$name, [byte[]]$bytes) {
    $entry = $zip.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
    $stream = $entry.Open()
    try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
}

$tmp = "$target.tmp"
if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
$src = [IO.Compression.ZipFile]::OpenRead($backup)
$dst = [IO.Compression.ZipFile]::Open($tmp, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($entry in $src.Entries) {
        if ($entry.FullName -eq $uiPart) { continue }
        if ($entry.FullName -eq "_rels/.rels") {
            $rels = Read-Entry $entry
            if ($rels -notmatch [regex]::Escape($uiPart)) {
                $rels = $rels.Replace("</Relationships>", "<Relationship Id=""$relId"" Type=""$uiType"" Target=""$uiPart""/></Relationships>")
            }
            Write-Entry $dst $entry.FullName $utf8.GetBytes($rels)
        }
        elseif ($entry.FullName -eq "[Content_Types].xml") {
            # customUI14.xmlは拡張子xmlの既定の種類で読まれる. 既定がなければ足す
            $types = Read-Entry $entry
            if ($types -notmatch '<Default\s[^>]*Extension="xml"') {
                $types = [regex]::Replace($types, '(<Types[^>]*>)', '$1<Default Extension="xml" ContentType="application/xml"/>', 1)
            }
            Write-Entry $dst $entry.FullName $utf8.GetBytes($types)
        }
        else {
            $ms = New-Object IO.MemoryStream
            $s = $entry.Open()
            try { $s.CopyTo($ms) } finally { $s.Dispose() }
            Write-Entry $dst $entry.FullName $ms.ToArray()
        }
    }
    Write-Entry $dst $uiPart $ui
}
finally {
    $src.Dispose()
    $dst.Dispose()
}
Move-Item -LiteralPath $tmp -Destination $target -Force
Write-Host "$target にボタンを入れました(元のファイルは $backup)."
