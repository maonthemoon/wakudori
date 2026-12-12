Attribute VB_Name = "WakudoriPaste"
' Wakudoriで保存した範囲を撮り, 今のスライドの決まった場所に, その大きさに収まるように貼る(見本).
' PowerPointのVBAで動かす(64bit版のOffice). 使い方はWakudoriのマニュアルの「PowerPointの決まった場所に貼る」.
'   1. Wakudoriの選択画面で, 撮りたい所に範囲を合わせ, 名前を付けて保存する(Ctrl+S). 下のREGIONをその名前にする.
'   2. 下のWAKUDORIをWakudori.exeの場所に直す.
'   3. PowerPointの上部のボタン(クイックアクセスツールバー)にPasteCaptureを置く.
' 貼る場所の決め方(上から順に):
'   - 図形を1つ選んでいれば, その図形の場所と大きさ. 選んだ図形は画像に置き換わる.
'   - 今のスライドに「貼る場所」という名前の図形か, 中に「貼る場所」と書いた図形があれば, その場所と大きさ. その図形は画像に置き換わる.
'   - どちらもなければ, スライドの真ん中に, スライドの8割に収まる大きさで.
' 画像は縦横の比を保ったまま, 場所に収まる最大の大きさにし, 真ん中にそろえる.
' 貼った画像は元の場所と大きさを覚えていて, 名前も引き継ぐ. もう一度実行すると, 同じ場所で撮り直せる.
' 置き換えた図形はCtrl+Zで戻せる.
Option Explicit

Private Declare PtrSafe Sub Sleep Lib "kernel32" (ByVal ms As Long)

Private Const WAKUDORI As String = "C:\Tools\Wakudori\bin\Wakudori.exe"
Private Const REGION As String = "画面A"            ' 撮る範囲の名前(Wakudoriで保存した名前)
Private Const PLACE As String = "貼る場所"           ' 貼る場所にする図形の名前
Private Const HIDE_POWERPOINT As Boolean = True     ' 撮る間PowerPointを最小化する. 撮る範囲が別のモニターにあるならFalseでよい
Private Const BOX_TAG As String = "WAKUDORI_BOX"   ' 貼った画像が覚えておく, 元の場所と大きさ
Private Const TITLE As String = "Wakudoriで撮って貼る"

' REGIONの範囲を撮って貼る. ボタンに置くのはこれ
Public Sub PasteCapture()
    PasteRegion REGION
End Sub

' 範囲の名前を聞いてから撮って貼る(範囲を使い分けるとき)
Public Sub PasteCaptureAsk()
    Dim regionName As String
    regionName = InputBox("撮る範囲の名前(Wakudoriで保存した名前)", TITLE, REGION)
    If regionName <> "" Then PasteRegion regionName
End Sub

Private Sub PasteRegion(ByVal regionName As String)
    Dim sld As Slide
    On Error Resume Next
    Set sld = ActiveWindow.View.Slide
    On Error GoTo 0
    If sld Is Nothing Then
        MsgBox "スライドを開いてから(標準の表示で)実行してください.", vbExclamation, TITLE
        Exit Sub
    End If

    ' 貼る場所(左, 上, 幅, 高さ)
    Dim target As Shape, l As Single, t As Single, w As Single, h As Single
    Set target = PlaceShape(sld)
    If target Is Nothing Then
        With ActivePresentation.PageSetup
            w = .SlideWidth * 0.8
            h = .SlideHeight * 0.8
            l = (.SlideWidth - w) / 2
            t = (.SlideHeight - h) / 2
        End With
    Else
        BoxOf target, l, t, w, h
    End If

    Dim path As String, code As Long
    path = Environ$("TEMP") & "\wakudori-paste.png"
    code = Capture(regionName, path)
    If code <> 0 Then
        MsgBox ErrorText(code, regionName), vbExclamation, TITLE
        Exit Sub
    End If

    ' 縦横の比を保って場所に収め, 真ん中にそろえる
    Dim pic As Shape, s As Single
    Set pic = sld.Shapes.AddPicture(path, msoFalse, msoTrue, l, t)
    pic.LockAspectRatio = msoTrue
    s = w / pic.Width
    If pic.Height * s > h Then s = h / pic.Height
    pic.Width = pic.Width * s
    pic.Left = l + (w - pic.Width) / 2
    pic.Top = t + (h - pic.Height) / 2
    pic.Tags.Add BOX_TAG, Trim$(Str$(l)) & "," & Trim$(Str$(t)) & "," & Trim$(Str$(w)) & "," & Trim$(Str$(h))

    If target Is Nothing Then
        pic.Name = PLACE
    Else
        ' 置き換える図形と同じ重なり順にしてから消す
        Do While pic.ZOrderPosition > target.ZOrderPosition + 1
            pic.ZOrder msoSendBackward
        Loop
        pic.Name = target.Name
        target.Delete
    End If
    On Error Resume Next
    pic.Select
End Sub

 選んでいる図形が1つならそれ, なければ「貼る場所」という名前か文字の図形. どれもなければNothing
Private Function PlaceShape(ByVal sld As Slide) As Shape
    On Error Resume Next
    If ActiveWindow.Selection.Type = ppSelectionShapes Then
        If ActiveWindow.Selection.ShapeRange.Count = 1 Then
            Set PlaceShape = ActiveWindow.Selection.ShapeRange(1)
            Exit Function
        End If
    End If
    Set PlaceShape = sld.Shapes(PLACE)
    If Not PlaceShape Is Nothing Then Exit Function
    ' 名前を付けなくても, 図形の中に「貼る場所」と書けば使えるようにする
    Dim shp As Shape
    For Each shp In sld.Shapes
        If shp.HasTextFrame Then
            If Trim$(shp.TextFrame.TextRange.Text) = PLACE Then
                Set PlaceShape = shp
                Exit Function
            End If
        End If
    Next
End Function

' 図形の場所と大きさ. 前に貼った画像なら, 覚えている元の場所と大きさ
Private Sub BoxOf(ByVal shp As Shape, ByRef l As Single, ByRef t As Single, ByRef w As Single, ByRef h As Single)
    Dim v() As String
    v = Split(shp.Tags(BOX_TAG), ",")
    If UBound(v) = 3 Then
        l = Val(v(0)): t = Val(v(1)): w = Val(v(2)): h = Val(v(3))
    Else
        l = shp.Left: t = shp.Top: w = shp.Width: h = shp.Height
    End If
End Sub

' Wakudoriで撮ってpathに保存する. 終了コードを返す(Wakudori.exeを動かせなければ-1)
Private Function Capture(ByVal regionName As String, ByVal path As String) As Long
    Dim state As Long
    If HIDE_POWERPOINT Then
        state = Application.WindowState
        Application.WindowState = ppWindowMinimized
        Sleep 400 ' 最小化の動きが終わり, 下の画面が見えるまで待つ
    End If
    If Dir$(path) <> "" Then Kill path
    On Error Resume Next
    Capture = CreateObject("WScript.Shell").Run("""" & WAKUDORI & """ --capture """ & regionName & """ --out """ & path & """", 0, True)
    If Err.Number <> 0 Then Capture = -1
    On Error GoTo 0
    If HIDE_POWERPOINT Then Application.WindowState = state
End Function

Private Function ErrorText(ByVal code As Long, ByVal regionName As String) As String
    Select Case code
        Case -1: ErrorText = "Wakudori.exeを動かせません. マクロの先頭のWAKUDORIを, Wakudori.exeの場所に直してください." & vbCrLf & WAKUDORI
        Case 2: ErrorText = "「" & regionName & "」という名前の範囲がありません. Wakudoriの選択画面で範囲に名前を付けて保存するか, マクロの先頭のREGIONを保存した名前に直してください."
        Case 3: ErrorText = "範囲「" & regionName & "」は今の画面の外にあります(モニターの構成が変わったなど). Wakudoriの選択画面で範囲を合わせ直してください."
        Case Else: ErrorText = "撮れませんでした(Wakudoriの終了コード " & code & ")."
    End Select
End Function
