Attribute VB_Name = "CaptureBench"
' 撮った画像をパワポにまとめる流れの速さを, Wakudoriを使う場合と使わない場合で比べる(H21).
' PowerPointのVBAで動かす(64bit版のOffice). 使い方:
'   1. Wakudoriの選択画面で, 撮りたい場所に範囲を合わせ, 「bench」という名前で保存する(Ctrl+S).
'   2. 下のWAKUDORIをWakudori.exeの場所に直す.
'   3. 新しいプレゼンテーションでこのモジュールを読み込み, RunBenchを実行する.
' 方法は3つ. 結果はイミディエイトウィンドウ(Ctrl+G)とメッセージに出る. スライドは方法ごとにN枚ずつ増える.
'   B 枠取りなし: PrintScreenのキーを送り, クリップボードの画面全体をスライドに貼る(切り抜きはしない)
'   C Wakudori: --capture bench --out <一時ファイル> で撮り, AddPictureで貼る
'   D Wakudori: --capture bench --clipboard で撮り, スライドに貼る
Option Explicit

Private Declare PtrSafe Function QueryPerformanceCounter Lib "kernel32" (ByRef c As Currency) As Long
Private Declare PtrSafe Function QueryPerformanceFrequency Lib "kernel32" (ByRef f As Currency) As Long
Private Declare PtrSafe Function GetClipboardSequenceNumber Lib "user32" () As Long
Private Declare PtrSafe Sub keybd_event Lib "user32" (ByVal bVk As Byte, ByVal bScan As Byte, ByVal dwFlags As Long, ByVal dwExtraInfo As LongPtr)
Private Declare PtrSafe Sub Sleep Lib "kernel32" (ByVal ms As Long)

Private Const WAKUDORI As String = "C:\Tools\Wakudori\bin\Wakudori.exe"
Private Const REGION As String = "bench"
Private Const N As Long = 10

Private Function Now_() As Double
    Dim c As Currency, f As Currency
    QueryPerformanceCounter c
    QueryPerformanceFrequency f
    Now_ = c / f
End Function

' 終わるまで待ってコマンドを動かす. 終了コードを返す
Private Function RunWait(ByVal args As String) As Long
    RunWait = CreateObject("WScript.Shell").Run("""" & WAKUDORI & """ " & args, 0, True)
End Function

Private Function WaitClipboard(ByVal seq As Long) As Boolean
    Dim t As Double: t = Now_()
    Do While Now_() - t < 3
        If GetClipboardSequenceNumber() <> seq Then WaitClipboard = True: Exit Function
        Sleep 5
    Loop
End Function

Private Function NewSlide() As Slide
    With ActivePresentation.Slides
        Set NewSlide = .Add(.Count + 1, ppLayoutBlank)
    End With
End Function

Private Function BenchPrintScreen() As String
    Dim i As Long, t As Double, total As Double, seq As Long
    For i = 1 To N
        t = Now_()
        seq = GetClipboardSequenceNumber()
        keybd_event &H2C, 0, 0, 0
        keybd_event &H2C, 0, 2, 0
        If Not WaitClipboard(seq) Then BenchPrintScreen = "B: PrintScreenでクリップボードが変わりません(Snipping Toolが開く設定かもしれません)": Exit Function
        NewSlide.Shapes.Paste
        total = total + (Now_() - t)
    Next
    BenchPrintScreen = "B 枠取りなし(PrintScreen→貼る): 1枚 " & Format(total / N * 1000, "0") & " ms, 合計 " & Format(total, "0.00") & " s"
End Function

Private Function BenchWakudoriOut() As String
    Dim i As Long, t As Double, total As Double, path As String, code As Long
    path = Environ$("TEMP") & "\wakudori-bench.png"
    For i = 1 To N
        t = Now_()
        code = RunWait("--capture " & REGION & " --out """ & path & """")
        If code <> 0 Then BenchWakudoriOut = "C: Wakudoriの終了コード " & code: Exit Function
        NewSlide.Shapes.AddPicture path, msoFalse, msoTrue, 20, 20
        total = total + (Now_() - t)
    Next
    BenchWakudoriOut = "C Wakudori --out→AddPicture: 1枚 " & Format(total / N * 1000, "0") & " ms, 合計 " & Format(total, "0.00") & " s"
End Function

Private Function BenchWakudoriClipboard() As String
    Dim i As Long, t As Double, total As Double, code As Long
    For i = 1 To N
        t = Now_()
        code = RunWait("--capture " & REGION & " --clipboard")
        If code <> 0 Then BenchWakudoriClipboard = "D: Wakudoriの終了コード " & code: Exit Function
        NewSlide.Shapes.Paste
        total = total + (Now_() - t)
    Next
    BenchWakudoriClipboard = "D Wakudori --clipboard→貼る: 1枚 " & Format(total / N * 1000, "0") & " ms, 合計 " & Format(total, "0.00") & " s"
End Function

Public Sub RunBench()
    Dim r As String
    r = BenchPrintScreen() & vbCrLf & BenchWakudoriOut() & vbCrLf & BenchWakudoriClipboard()
    Debug.Print r
    MsgBox r, vbInformation, "Wakudoriの速さ(" & N & "枚ずつ)"
End Sub
