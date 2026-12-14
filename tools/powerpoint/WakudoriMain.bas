Attribute VB_Name = "WakudoriMain"
' Wakudoriのアドイン(見本): Wakudoriに保存した範囲を撮り, 選んだ図形の場所に, その大きさに収まるように貼る.
' PowerPoint(64bit版)で動かす. 入れ方と使い方は同じフォルダーのREADME.md.
' 貼る場所の決め方(上から順に):
'   1. 図形を1つ選んでいれば, その図形の場所と大きさ. 図形は画像に置き換わる(Ctrl+Zで戻せる).
'      このアドインで貼った画像を選んでいれば, 貼ったときの枠(撮り直し).
'   2. 何も選んでいなければ, 今のスライドで, その範囲を前に貼った画像の枠.
'   3. それもなければ, その範囲を前に貼った場所(スライドの大きさに対する割合で覚えている).
'   4. それもなければ, スライドの真ん中に, スライドの8割に収まる大きさ.
' 画像は縦横の比を保ったまま, 枠に収まる最大の大きさにし, 真ん中にそろえる.
Option Explicit

Private Type RECT
    Left As Long
    Top As Long
    Right As Long
    Bottom As Long
End Type

Private Type COPYDATASTRUCT
    dwData As LongPtr
    cbData As Long
    lpData As LongPtr
End Type

Private Declare PtrSafe Function FindWindowExW Lib "user32" (ByVal hWndParent As LongPtr, ByVal hWndChildAfter As LongPtr, _
    ByVal lpszClass As LongPtr, ByVal lpszWindow As LongPtr) As LongPtr
Private Declare PtrSafe Function SendMessageTimeoutW Lib "user32" (ByVal hWnd As LongPtr, ByVal msg As Long, ByVal wParam As LongPtr, _
    ByRef lParam As COPYDATASTRUCT, ByVal flags As Long, ByVal timeout As Long, ByRef result As LongPtr) As LongPtr
Private Declare PtrSafe Function GetForegroundWindow Lib "user32" () As LongPtr
Private Declare PtrSafe Function GetAncestor Lib "user32" (ByVal hWnd As LongPtr, ByVal flags As Long) As LongPtr
Private Declare PtrSafe Function IsWindowVisible Lib "user32" (ByVal hWnd As LongPtr) As Long
Private Declare PtrSafe Function IsIconic Lib "user32" (ByVal hWnd As LongPtr) As Long
Private Declare PtrSafe Function GetWindowRect Lib "user32" (ByVal hWnd As LongPtr, ByRef r As RECT) As Long
Private Declare PtrSafe Function GetWindowThreadProcessId Lib "user32" (ByVal hWnd As LongPtr, ByRef pid As Long) As Long
Private Declare PtrSafe Function OpenProcess Lib "kernel32" (ByVal access As Long, ByVal inherit As Long, ByVal pid As Long) As LongPtr
Private Declare PtrSafe Function QueryFullProcessImageNameW Lib "kernel32" (ByVal hProcess As LongPtr, ByVal flags As Long, _
    ByVal buffer As LongPtr, ByRef size As Long) As Long
Private Declare PtrSafe Function CloseHandle Lib "kernel32" (ByVal h As LongPtr) As Long
Private Declare PtrSafe Function DwmSetWindowAttribute Lib "dwmapi" (ByVal hWnd As LongPtr, ByVal attr As Long, _
    ByRef value As Long, ByVal size As Long) As Long
Private Declare PtrSafe Function DwmGetWindowRect Lib "dwmapi" Alias "DwmGetWindowAttribute" (ByVal hWnd As LongPtr, _
    ByVal attr As Long, ByRef value As RECT, ByVal size As Long) As Long
Private Declare PtrSafe Function DwmFlush Lib "dwmapi" () As Long
#If Win64 Then
Private Declare PtrSafe Function GetWindowLongPtrW Lib "user32" (ByVal hWnd As LongPtr, ByVal index As Long) As LongPtr
Private Declare PtrSafe Function SetWindowLongPtrW Lib "user32" (ByVal hWnd As LongPtr, ByVal index As Long, ByVal value As LongPtr) As LongPtr
#Else
Private Declare PtrSafe Function GetWindowLongPtrW Lib "user32" Alias "GetWindowLongW" (ByVal hWnd As LongPtr, ByVal index As Long) As LongPtr
Private Declare PtrSafe Function SetWindowLongPtrW Lib "user32" Alias "SetWindowLongW" (ByVal hWnd As LongPtr, ByVal index As Long, ByVal value As LongPtr) As LongPtr
#End If
Private Declare PtrSafe Function SetWindowPos Lib "user32" (ByVal hWnd As LongPtr, ByVal hWndInsertAfter As LongPtr, _
    ByVal x As Long, ByVal y As Long, ByVal cx As Long, ByVal cy As Long, ByVal flags As Long) As Long
Private Declare PtrSafe Function ReleaseCapture Lib "user32" () As Long
Private Declare PtrSafe Function SendMessageW Lib "user32" (ByVal hWnd As LongPtr, ByVal msg As Long, ByVal wParam As LongPtr, ByVal lParam As LongPtr) As LongPtr

Public Const APP_NAME As String = "WakudoriMacro"        ' 設定(レジストリ)と%APPDATA%のフォルダーの名前
Public Const PANEL_TITLE As String = "Paste Wakudori Region" ' パネルの題. 注意書きの帯にも出す
Public Const MESSAGE_WINDOW As String = "Wakudori Message"    ' 注意書きの窓の名前(画面には出ない). パネルと分けて探すため
Private Const BOX_TAG As String = "WAKUDORI_BOX"         ' 貼った画像が覚える枠(左,上,幅,高さ). 画像そのものの大きさではない
Private Const REGION_TAG As String = "WAKUDORI_REGION"   ' 貼った画像が覚える範囲の名前
Private Const DWMWA_EXTENDED_FRAME_BOUNDS As Long = 9
Private Const DWMWA_CLOAK As Long = 13
Private Const GA_ROOTOWNER As Long = 3

Private panel As WakudoriPanel
Private appEvents As WakudoriEvents
Private panelWasShown As Boolean ' プレゼンテーションを閉じる前にパネルが出ていたか
Private regionRects As Object    ' 範囲の名前 -> 画面の画素で"左,上,幅,高さ"(--listで読んだもの)

' ---- パネルを出す ----

' アドインが読み込まれたときにPowerPointが呼ぶ. プレゼンテーションを開いたらパネルを出せるよう, イベントを受け始める
Public Sub Auto_Open()
    Set appEvents = New WakudoriEvents
    Set appEvents.App = Application
    ' アドインより先に開いていたプレゼンテーションには, 開いたときのイベントが来ない
    Dim pres As Presentation
    For Each pres In Application.Presentations
        If pres.Windows.Count > 0 Then
            ShowPanelFor pres
            Exit For
        End If
    Next
End Sub

' パネルを出す(マクロの一覧やクイックアクセスツールバーから使う)
Public Sub WakudoriPanelOpen()
    OpenPanel True
End Sub

' ホームタブの「Paste Region」(customUI14.xml)から呼ばれる
Public Sub WakudoriRibbonOpen(control As IRibbonControl)
    OpenPanel True
End Sub

' ask: Wakudori.exeが見つからないとき, 選んでもらうか
Private Sub OpenPanel(ByVal ask As Boolean)
    Dim existed As Boolean
    If panel Is Nothing Then
        Set panel = New WakudoriPanel
    Else
        existed = True
        If panel.Visible Then panel.SavePosition ' 出ているパネルは, 今の位置を覚えてから出し直す
    End If
    panel.LoadRegions ask
    panel.Show vbModeless
    ' 作ってあるパネルにShowを呼ぶと(×で閉じたものも, 出ているものも), VBAが覚えている最初の位置に戻るので, 覚えた位置へ動かす
    If existed Then panel.RestorePosition
End Sub

' プレゼンテーションを開いたとき(WakudoriEventsから). 設定がオンで, 窓のあるプレゼンテーションならパネルを出す
Public Sub ShowPanelFor(ByVal pres As Presentation)
    On Error GoTo Done
    If Not AutoShow() Then Exit Sub
    If pres.Windows.Count = 0 Then Exit Sub ' プログラムが窓なしで開いたもの
    If Not panel Is Nothing Then
        If panel.Visible Then Exit Sub
    End If
    OpenPanel False
    pres.Windows(1).Activate ' パネルではなく, 開いたスライドを操作できるようにする
Done:
End Sub

' プレゼンテーションを閉じる直前(WakudoriEventsから).
' パネルの窓は作ったときのPowerPointの窓に属し, その窓が閉じると一緒に消される. 消えたパネルを出そうとするとPowerPointが
' 止まるので, 閉じる前に片付け, 次に窓がアクティブになったら作り直す(ReshowPanel)
Public Sub ClosePanelFor(ByVal pres As Presentation)
    Dim activeName As String
    On Error Resume Next
    If pres.Windows.Count = 0 Then Exit Sub
    If panel Is Nothing Then Exit Sub
    activeName = ActiveWindow.Presentation.FullName
    panelWasShown = panel.Visible
    panel.SavePosition
    Unload panel
    Set panel = Nothing
    ' 閉じるのが前面の窓でなければ(プログラムから閉じたとき), 残った窓がアクティブになったときのイベントが来ないので,
    ' すぐ出し直す. 作り直したパネルは前面の窓に属するので, 閉じる窓と一緒には消されない
    If panelWasShown And activeName <> "" And activeName <> pres.FullName Then
        panelWasShown = False
        OpenPanel False
    End If
End Sub

' 窓がアクティブになったとき, 選んでいるものが変わったとき(WakudoriEventsから). 閉じる前に出ていたパネルを出し直す
Public Sub ReshowPanel(ByVal wnd As DocumentWindow)
    If Not panelWasShown Then Exit Sub
    panelWasShown = False
    On Error Resume Next
    OpenPanel False
    wnd.Activate
End Sub

' プレゼンテーションを開いたらパネルを出すか(初めはオン)
Public Function AutoShow() As Boolean
    AutoShow = GetSetting(APP_NAME, "Panel", "AutoShow", "1") = "1"
End Function

Public Sub SetAutoShow(ByVal value As Boolean)
    SaveSetting APP_NAME, "Panel", "AutoShow", IIf(value, "1", "0")
End Sub

' ---- 貼るボタンの一覧(%APPDATA%\WakudoriMacro\buttons.txt. 1行に1つの範囲の名前) ----

Public Function ButtonNames() As Collection
    Dim names As New Collection, seen As Object, row As Variant, s As String
    Set seen = CreateObject("Scripting.Dictionary")
    For Each row In Split(Replace(ReadUtf8(DataPath("buttons.txt")), vbCr, ""), vbLf)
        s = Trim$(row)
        If s <> "" Then
            If Not seen.Exists(s) Then
                seen(s) = True
                names.Add s
            End If
        End If
    Next
    Set ButtonNames = names
End Function

Private Sub SaveButtonNames(ByVal names As Collection)
    Dim s As String, i As Long
    For i = 1 To names.Count
        s = s & names(i) & vbCrLf
    Next
    WriteUtf8 DataPath("buttons.txt"), s
End Sub

Public Sub AddButton(ByVal regionName As String)
    Dim names As Collection
    Set names = ButtonNames()
    If IndexOf(names, regionName) > 0 Then Exit Sub ' 同じ名前は足さない
    names.Add regionName
    SaveButtonNames names
End Sub

Public Sub RemoveButton(ByVal regionName As String)
    Dim names As Collection, i As Long
    Set names = ButtonNames()
    i = IndexOf(names, regionName)
    If i = 0 Then Exit Sub
    names.Remove i
    SaveButtonNames names
    ForgetBox regionName
End Sub

' offset: -1で上へ, 1で下へ
Public Sub MoveButton(ByVal regionName As String, ByVal offset As Long)
    Dim names As Collection, i As Long, j As Long, moved As New Collection, k As Long
    Set names = ButtonNames()
    i = IndexOf(names, regionName)
    j = i + offset
    If i = 0 Or j < 1 Or j > names.Count Then Exit Sub
    For k = 1 To names.Count
        If k = i Then
            moved.Add names(j)
        ElseIf k = j Then
            moved.Add names(i)
        Else
            moved.Add names(k)
        End If
    Next
    SaveButtonNames moved
End Sub

Private Function IndexOf(ByVal names As Collection, ByVal regionName As String) As Long
    Dim i As Long
    For i = 1 To names.Count
        If names(i) = regionName Then
            IndexOf = i
            Exit Function
        End If
    Next
End Function

' ---- 前回の場所(%APPDATA%\WakudoriMacro\boxes.txt. 1行に「名前<Tab>左,上,幅,高さ」. 値はスライドの幅と高さに対する割合) ----
' 割合にしておくと, 大きさの違うスライドでも, はみ出さずに同じ位置に貼れる

Private Function LoadBoxes() As Object
    Dim boxes As Object, row As Variant, f() As String
    Set boxes = CreateObject("Scripting.Dictionary")
    For Each row In Split(Replace(ReadUtf8(DataPath("boxes.txt")), vbCr, ""), vbLf)
        f = Split(row, vbTab)
        If UBound(f) = 1 Then boxes(f(0)) = f(1)
    Next
    Set LoadBoxes = boxes
End Function

Private Sub SaveBoxes(ByVal boxes As Object)
    Dim s As String, k As Variant
    For Each k In boxes.Keys
        s = s & k & vbTab & boxes(k) & vbCrLf
    Next
    WriteUtf8 DataPath("boxes.txt"), s
End Sub

Private Function LastBox(ByVal regionName As String, ByRef l As Single, ByRef t As Single, ByRef w As Single, ByRef h As Single) As Boolean
    Dim boxes As Object, v() As String
    Set boxes = LoadBoxes()
    If Not boxes.Exists(regionName) Then Exit Function
    v = Split(boxes(regionName), ",")
    If UBound(v) <> 3 Then Exit Function
    With ActivePresentation.PageSetup
        l = Val(v(0)) * .SlideWidth
        t = Val(v(1)) * .SlideHeight
        w = Val(v(2)) * .SlideWidth
        h = Val(v(3)) * .SlideHeight
    End With
    LastBox = w > 0 And h > 0
End Function

Private Sub RememberBox(ByVal regionName As String, ByVal l As Single, ByVal t As Single, ByVal w As Single, ByVal h As Single)
    Dim boxes As Object, sw As Single, sh As Single
    Set boxes = LoadBoxes()
    sw = ActivePresentation.PageSetup.SlideWidth
    sh = ActivePresentation.PageSetup.SlideHeight
    boxes(regionName) = Num(l / sw) & "," & Num(t / sh) & "," & Num(w / sw) & "," & Num(h / sh)
    SaveBoxes boxes
End Sub

Public Sub ForgetBox(ByVal regionName As String)
    Dim boxes As Object
    Set boxes = LoadBoxes()
    If Not boxes.Exists(regionName) Then Exit Sub
    boxes.Remove regionName
    SaveBoxes boxes
End Sub

' 小数点をいつも「.」で書く(Str$は地域の設定によらない)
Private Function Num(ByVal x As Single) As String
    Num = Trim$(Str$(x))
End Function

' ---- Wakudoriに保存した範囲 ----

' Wakudori.exe --list で範囲の名前を読む. 範囲の場所(画面の画素)も覚える(撮るときにPowerPointの窓と重なるかを見るため)
Public Function RegionNames(ByVal ask As Boolean) As Collection
    Dim names As New Collection, exe As String, listPath As String, code As Long, row As Variant, f() As String
    Set RegionNames = names
    Set regionRects = CreateObject("Scripting.Dictionary")
    exe = ExePath(ask)
    If exe = "" Then Exit Function
    listPath = Environ$("TEMP") & "\wakudori-macro-list.txt"
    If FileExists(listPath) Then Kill listPath
    On Error Resume Next
    code = CreateObject("WScript.Shell").Run("""" & exe & """ --list --out """ & listPath & """", 0, True)
    If code <> 0 Or Not FileExists(listPath) Then
        ' v0.7.10より前のWakudoriには--outがない(引数の誤りになる). 標準出力をcmdでファイルに出す
        CreateObject("WScript.Shell").Run "cmd /s /c """"" & exe & """ --list > """ & listPath & """""", 0, True
    End If
    On Error GoTo 0
    If Not FileExists(listPath) Then Exit Function
    For Each row In Split(Replace(ReadUtf8(listPath), vbCr, ""), vbLf)
        f = Split(row, vbTab)
        If UBound(f) = 4 Then
            If Not regionRects.Exists(f(0)) Then names.Add f(0)
            regionRects(f(0)) = f(1) & "," & f(2) & "," & f(3) & "," & f(4)
        End If
    Next
End Function

' 一覧を読んだときの範囲の場所. 後でWakudoriで範囲を合わせ直すと古くなるが, そのときは重なりを見誤っても,
' 窓を消す(または消さない)だけで, 撮れる絵はWakudoriが決める
Private Function RegionRect(ByVal regionName As String, ByRef r As RECT) As Boolean
    Dim v() As String
    If regionRects Is Nothing Then Exit Function
    If Not regionRects.Exists(regionName) Then Exit Function
    v = Split(regionRects(regionName), ",")
    r.Left = CLng(v(0))
    r.Top = CLng(v(1))
    r.Right = r.Left + CLng(v(2))
    r.Bottom = r.Top + CLng(v(3))
    RegionRect = True
End Function

' ---- 撮って貼る ----

' パネルの範囲のボタンから呼ぶ
Public Sub PasteRegion(ByVal regionName As String)
    Dim sld As Slide, target As Shape, message As String
    Dim l As Single, t As Single, w As Single, h As Single
    On Error Resume Next
    Set sld = ActiveWindow.View.Slide
    On Error GoTo 0
    If sld Is Nothing Then
        Notify "Open a slide in Normal view first."
        Exit Sub
    End If

    Set target = PlaceShape(sld, regionName, message)
    If message <> "" Then
        Notify message
        Exit Sub
    End If
    If Not target Is Nothing Then
        BoxOf target, l, t, w, h
    ElseIf Not LastBox(regionName, l, t, w, h) Then
        With ActivePresentation.PageSetup
            w = .SlideWidth * 0.8
            h = .SlideHeight * 0.8
            l = (.SlideWidth - w) / 2
            t = (.SlideHeight - h) / 2
        End With
    End If

    Dim path As String, code As Long, pic As Shape, s As Single
    path = Environ$("TEMP") & "\wakudori-macro.png"
    On Error GoTo Failed
    code = Capture(regionName, path)
    If code <> 0 Then
        Notify ErrorText(code, regionName)
        Exit Sub
    End If

    Set pic = sld.Shapes.AddPicture(path, msoFalse, msoTrue, l, t)
    pic.LockAspectRatio = msoTrue
    s = w / pic.Width
    If pic.Height * s > h Then s = h / pic.Height
    pic.Width = pic.Width * s
    pic.Left = l + (w - pic.Width) / 2
    pic.Top = t + (h - pic.Height) / 2
    pic.Tags.Add BOX_TAG, Num(l) & "," & Num(t) & "," & Num(w) & "," & Num(h)
    pic.Tags.Add REGION_TAG, regionName
    If target Is Nothing Then
        pic.Name = "Wakudori " & regionName
    Else
        ' 置き換える図形と同じ重なり順にしてから消す
        Do While pic.ZOrderPosition > target.ZOrderPosition + 1
            pic.ZOrder msoSendBackward
        Loop
        pic.Name = target.Name
        target.Delete
    End If
    RememberBox regionName, l, t, w, h
    On Error Resume Next
    pic.Select ' 選んだまま同じボタンをもう一度押すと, 同じ枠で撮り直す
    Exit Sub
Failed:
    Notify "Could not paste: " & Err.Description
End Sub

' 置き換える図形. 選んでいる図形が1つならそれ. 何も選んでいなければ, 今のスライドでその範囲を前に貼った画像.
' 貼れない選び方なら, messageに理由を入れる
Private Function PlaceShape(ByVal sld As Slide, ByVal regionName As String, ByRef message As String) As Shape
    Dim sel As Selection, shp As Shape
    On Error Resume Next
    Set sel = ActiveWindow.Selection
    On Error GoTo 0
    If Not sel Is Nothing Then
        If sel.Type = ppSelectionShapes Or sel.Type = ppSelectionText Then
            If sel.HasChildShapeRange Then
                message = "Cannot paste into a shape inside a group. Select the whole group, or ungroup it first."
                Exit Function
            End If
            If sel.ShapeRange.Count > 1 Then
                message = "Select only one shape to paste into."
                Exit Function
            End If
            Set PlaceShape = sel.ShapeRange(1) ' 文字の編集中なら, その文字が入っている図形
            Exit Function
        End If
    End If
    For Each shp In sld.Shapes
        If shp.Tags(REGION_TAG) = regionName Then
            Set PlaceShape = shp
            Exit Function
        End If
    Next
End Function

' 図形の枠. このアドインで貼った画像なら, 貼ったときの枠
Private Sub BoxOf(ByVal shp As Shape, ByRef l As Single, ByRef t As Single, ByRef w As Single, ByRef h As Single)
    Dim v() As String
    v = Split(shp.Tags(BOX_TAG), ",")
    If UBound(v) = 3 Then
        l = Val(v(0))
        t = Val(v(1))
        w = Val(v(2))
        h = Val(v(3))
    Else
        l = shp.Left
        t = shp.Top
        w = shp.Width
        h = shp.Height
    End If
End Sub

' 範囲を撮ってpathに保存する. 終了コードを返す(Wakudori.exeを動かせなければ-1).
' 撮る間だけ, パネルと, 範囲に重なるPowerPointの窓をクロークで消す. クロークは動きがなく, 窓の状態も前面も変えないので,
' Wakudoriに窓を渡して隠してもらう(消えきるまで待つ)より速い. クロークできなかった窓だけWakudoriに渡す
Private Function Capture(ByVal regionName As String, ByVal path As String) As Long
    Dim pp As LongPtr, pn As LongPtr, hideWindow As LongPtr, ppCloaked As Boolean, pnCloaked As Boolean
    Dim e As Long, d As String, exe As String
    ' Wakudoriが動いていなければ, Wakudori.exeの場所を先に決める. 見つからないときに出す選ぶ画面は,
    ' PowerPointの窓を消した後に出すと画面に見えないため
    If RequestWindow() = 0 Then
        exe = ExePath(True)
        If exe = "" Then
            Capture = -1
            Exit Function
        End If
    End If
    If FileExists(path) Then Kill path
    pp = GetAncestor(GetForegroundWindow(), GA_ROOTOWNER) ' 押した直後はパネルが前面にあるので, 持ち主のPowerPointの窓までたどる
    pn = PanelWindow()
    On Error GoTo Failed
    If pn <> 0 And pn <> pp Then pnCloaked = SetCloak(pn, True)
    If pp <> 0 Then
        If CoversRegion(pp, regionName) Then
            ppCloaked = SetCloak(pp, True)
            If Not ppCloaked Then hideWindow = pp
        End If
    End If
    If pnCloaked Or ppCloaked Then
        DwmFlush ' 消したことが画面に出るまで待つ
        DwmFlush
    End If
    Capture = Request(regionName, path, hideWindow)
    If Capture < 0 Then
        If exe = "" Then exe = ExePath(False) ' 動いていたWakudoriが返事をしなかったとき. 窓を消しているので選ぶ画面は出さない
        Capture = Launch(exe, regionName, path)
    End If
    RestoreWindows pp, ppCloaked, pn, pnCloaked, hideWindow
    Exit Function
Failed:
    e = Err.Number
    d = Err.Description
    RestoreWindows pp, ppCloaked, pn, pnCloaked, hideWindow
    Err.Raise e, , d
End Function

Private Sub RestoreWindows(ByVal pp As LongPtr, ByVal ppCloaked As Boolean, ByVal pn As LongPtr, ByVal pnCloaked As Boolean, ByVal hideWindow As LongPtr)
    On Error Resume Next
    If ppCloaked Then SetCloak pp, False
    If pnCloaked Then SetCloak pn, False
    If hideWindow <> 0 Then ActiveWindow.Activate ' Wakudoriが隠して戻した窓は前面に来ない
End Sub

' 自分のプロセスの窓だけ消せる. 消せたらTrue
Private Function SetCloak(ByVal hWnd As LongPtr, ByVal cloak As Boolean) As Boolean
    Dim v As Long
    v = IIf(cloak, 1, 0)
    SetCloak = DwmSetWindowAttribute(hWnd, DWMWA_CLOAK, v, 4) = 0
End Function

Private Function PanelWindow() As LongPtr
    If panel Is Nothing Then Exit Function
    If Not panel.Visible Then Exit Function
    PanelWindow = FormWindow(PANEL_TITLE)
End Function

' 窓が範囲に重なるか. 範囲の場所が分からなければ, 重なるものとする. 見えている枠(周りの見えない縁を含めない)で比べる
Private Function CoversRegion(ByVal hWnd As LongPtr, ByVal regionName As String) As Boolean
    Dim region As RECT, frame As RECT
    If IsWindowVisible(hWnd) = 0 Or IsIconic(hWnd) <> 0 Then Exit Function
    If Not RegionRect(regionName, region) Then
        CoversRegion = True
        Exit Function
    End If
    If DwmGetWindowRect(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, frame, LenB(frame)) <> 0 Then GetWindowRect hWnd, frame
    CoversRegion = frame.Left < region.Right And region.Left < frame.Right And frame.Top < region.Bottom And region.Top < frame.Bottom
End Function

' トレイで動いているWakudoriに頼む(WM_COPYDATA). 終了コードを返す. Wakudoriが見つからないか返事がなければ-2
Private Function Request(ByVal regionName As String, ByVal path As String, ByVal hideWindow As LongPtr) As Long
    Dim target As LongPtr, text As String, data As COPYDATASTRUCT, result As LongPtr
    target = RequestWindow()
    If target = 0 Then
        Request = -2
        Exit Function
    End If
    text = "capture=" & regionName & vbLf & "out=" & path
    If hideWindow <> 0 Then text = text & vbLf & "hide=" & CStr(hideWindow)
    data.dwData = 1
    data.cbData = LenB(text)
    data.lpData = StrPtr(text)
    If SendMessageTimeoutW(target, &H4A, 0, data, 2, 10000, result) = 0 Then
        Request = -2
        Exit Function
    End If
    Request = CLng(result)
End Function

Private Function RequestWindow() As LongPtr
    Dim title As String
    title = "Wakudori Request"
    RequestWindow = FindWindowExW(-3, 0, 0, StrPtr(title)) ' -3: メッセージ専用の窓から探す
End Function

' Wakudoriが起動していないとき: Wakudori.exeを起動して撮る(撮るたびに起動するので遅い)
Private Function Launch(ByVal exe As String, ByVal regionName As String, ByVal path As String) As Long
    If exe = "" Then
        Launch = -1
        Exit Function
    End If
    On Error Resume Next
    Launch = CreateObject("WScript.Shell").Run("""" & exe & """ --capture """ & regionName & """ --out """ & path & """", 0, True)
    If Err.Number <> 0 Then Launch = -1
End Function

'' ---- パネルと注意書きの窓 ----

' 注意書きを, パネルと同じ見た目の小さな窓(WakudoriMessage)で出し, OKか×で閉じるまで待つ
Public Sub Notify(ByVal text As String)
    Dim m As WakudoriMessage
    Set m = New WakudoriMessage
    m.SetText text
    m.Show vbModal
    Unload m
End Sub

' フォームの窓を名前(Caption)で探す. なければ0
Public Function FormWindow(ByVal caption As String) As LongPtr
    Dim cls As String
    cls = "ThunderDFrame" ' VBAのフォームの窓の種類
    FormWindow = FindWindowExW(0, 0, StrPtr(cls), StrPtr(caption))
End Function

' 題の帯と縁をWindowsに描かせない. 帯はフォームの中に描く(Windowsの帯の×は, 乗せると必ず赤くなり, パネルの色と合わないため).
' 消せたらTrue. 消すと窓の大きさがそのまま中身の大きさになる
Public Function RemoveCaption(ByVal hWnd As LongPtr) As Boolean
    Const GWL_STYLE As Long = -16, GWL_EXSTYLE As Long = -20
    Const WS_CAPTION As Long = &HC00000, WS_THICKFRAME As Long = &H40000
    Const WS_EX_DLGMODALFRAME As Long = &H1, WS_EX_WINDOWEDGE As Long = &H100
    Const SWP_FLAGS As Long = &H37 ' SWP_NOSIZE, NOMOVE, NOZORDER, NOACTIVATE, FRAMECHANGED
    If hWnd = 0 Then Exit Function
    SetWindowLongPtrW hWnd, GWL_STYLE, GetWindowLongPtrW(hWnd, GWL_STYLE) And Not (WS_CAPTION Or WS_THICKFRAME)
    SetWindowLongPtrW hWnd, GWL_EXSTYLE, GetWindowLongPtrW(hWnd, GWL_EXSTYLE) And Not (WS_EX_DLGMODALFRAME Or WS_EX_WINDOWEDGE)
    SetWindowPos hWnd, 0, 0, 0, 0, 0, SWP_FLAGS
    RemoveCaption = True
End Function

' フォームの中に描いた帯を押したとき, 帯を押したのと同じように窓をドラッグで動かす
Public Sub DragWindow(ByVal hWnd As LongPtr)
    If hWnd = 0 Then Exit Sub
    ReleaseCapture
    SendMessageW hWnd, &HA1, 2, 0 ' WM_NCLBUTTONDOWN, HTCAPTION
End Sub

' ---- Wakudori.exeの場所 ----

' 動いているWakudori, 前に覚えた場所の順に探す. askがTrueで見つからなければ, 選んでもらう
Public Function ExePath(ByVal ask As Boolean) As String
    Dim p As String
    p = RunningExe()
    If p <> "" Then
        If GetSetting(APP_NAME, "Settings", "Exe", "") <> p Then SaveSetting APP_NAME, "Settings", "Exe", p
        ExePath = p
        Exit Function
    End If
    p = GetSetting(APP_NAME, "Settings", "Exe", "")
    If FileExists(p) Then
        ExePath = p
        Exit Function
    End If
    If Not ask Then Exit Function
    Notify "Wakudori.exe was not found. On the next screen, choose bin\Wakudori.exe in the folder where you extracted Wakudori."
    With Application.FileDialog(msoFileDialogFilePicker)
        .Title = "Choose Wakudori.exe"
        .AllowMultiSelect = False
        .Filters.Clear
        .Filters.Add "Programs", "*.exe"
        If .Show = -1 Then
            p = .SelectedItems(1)
            SaveSetting APP_NAME, "Settings", "Exe", p
            ExePath = p
        End If
    End With
End Function

' トレイで動いているWakudoriのexeの場所. 動いていなければ""
Private Function RunningExe() As String
    Dim w As LongPtr, pid As Long, h As LongPtr, buf As String, size As Long
    w = RequestWindow()
    If w = 0 Then Exit Function
    GetWindowThreadProcessId w, pid
    h = OpenProcess(&H1000, 0, pid) ' PROCESS_QUERY_LIMITED_INFORMATION
    If h = 0 Then Exit Function
    size = 1024
    buf = String$(size, vbNullChar)
    If QueryFullProcessImageNameW(h, 0, StrPtr(buf), size) <> 0 Then RunningExe = Left$(buf, size)
    CloseHandle h
End Function

Private Function ErrorText(ByVal code As Long, ByVal regionName As String) As String
    Select Case code
        Case -1: ErrorText = "Could not start Wakudori.exe. Start Wakudori and try again."
        Case 2: ErrorText = "Wakudori has no region named """ & regionName & """. Save a region with this name (Ctrl+S) in Wakudori's selection screen, or remove this button with ×."
        Case 3: ErrorText = "Region """ & regionName & """ is outside the current screen (the monitor layout may have changed). Adjust the region again in Wakudori's selection screen."
        Case Else: ErrorText = "Could not capture (Wakudori exit code " & code & ")."
    End Select
End Function

' ---- ファイル ----

Private Function DataPath(ByVal fileName As String) As String
    Dim folder As String
    folder = Environ$("APPDATA") & "\" & APP_NAME
    If Dir$(folder, vbDirectory) = "" Then MkDir folder
    DataPath = folder & "\" & fileName
End Function

Private Function FileExists(ByVal path As String) As Boolean
    If path = "" Then Exit Function
    On Error Resume Next
    FileExists = Len(Dir$(path)) > 0
End Function

Private Function ReadUtf8(ByVal path As String) As String
    If Not FileExists(path) Then Exit Function
    With CreateObject("ADODB.Stream")
        .Type = 2 ' adTypeText
        .Charset = "utf-8"
        .Open
        .LoadFromFile path
        ReadUtf8 = .ReadText
        .Close
    End With
End Function

' 空なら消す(空の文字列をADODB.Streamに書くとエラー3001になるため)
Private Sub WriteUtf8(ByVal path As String, ByVal text As String)
    If text = "" Then
        If FileExists(path) Then Kill path
        Exit Sub
    End If
    With CreateObject("ADODB.Stream")
        .Type = 2
        .Charset = "utf-8"
        .Open
        .WriteText text
        .SaveToFile path, 2 ' adSaveCreateOverWrite
        .Close
    End With
End Sub
