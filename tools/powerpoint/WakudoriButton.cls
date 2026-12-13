VERSION 1.0 CLASS
BEGIN
  MultiUse = -1  'True
END
Attribute VB_Name = "WakudoriButton"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = False
Attribute VB_Exposed = False
' パネルに並べる平らなボタン1つ. 地のLabel(不透明)と文字のLabel(透明, 真ん中ぞろえ)を重ねて作る.
' 標準のCommandButtonは立体の縁を消せず, Labelは文字を上下の真ん中に置けないため.
Option Explicit

Private WithEvents body As MSForms.Label
Private WithEvents face As MSForms.Label
Private owner As Object
Private foreNormal As Long, foreHover As Long, backNormal As Long, backHover As Long, backPress As Long
Private isEnabled As Boolean

Public Key As String ' パネルに知らせる名前("add", "p3"など)

Public Sub Create(ByVal ownerForm As Object, ByVal keyName As String, ByVal fontSize As Single, ByVal bold As Boolean, _
    ByVal fNormal As Long, ByVal fHover As Long, ByVal bNormal As Long, ByVal bHover As Long, ByVal bPress As Long, ByVal borderColor As Long)
    Set owner = ownerForm
    Key = keyName
    foreNormal = fNormal
    foreHover = fHover
    backNormal = bNormal
    backHover = bHover
    backPress = bPress
    Set body = ownerForm.Controls.Add("Forms.Label.1", "Body_" & keyName)
    body.BackStyle = fmBackStyleOpaque
    body.SpecialEffect = fmSpecialEffectFlat
    If borderColor >= 0 Then
        body.BorderStyle = fmBorderStyleSingle
        body.BorderColor = borderColor
    Else
        body.BorderStyle = fmBorderStyleNone
    End If
    Set face = ownerForm.Controls.Add("Forms.Label.1", "Face_" & keyName)
    face.BackStyle = fmBackStyleTransparent
    face.TextAlign = fmTextAlignCenter
    face.WordWrap = False
    face.Font.Name = "Yu Gothic UI"
    face.Font.Size = fontSize
    face.Font.Bold = bold
    isEnabled = True
    Normal
End Sub

Public Sub Place(ByVal x As Single, ByVal y As Single, ByVal w As Single, ByVal h As Single)
    Dim textHeight As Single, saved As String
    body.Move x, y, w, h
    ' 1行の高さを測って, 上下の真ん中に置く
    saved = face.Caption
    face.Caption = "Ag枠"
    face.AutoSize = True
    textHeight = face.Height
    face.AutoSize = False
    face.Caption = saved
    face.Move x + 2, y + (h - textHeight) / 2, w - 4, textHeight
    body.Visible = True
    face.Visible = True
End Sub

Public Sub Hide()
    body.Visible = False
    face.Visible = False
End Sub

Public Property Let Caption(ByVal text As String)
    face.Caption = text
End Property

Public Property Let Tip(ByVal text As String)
    face.ControlTipText = text
    body.ControlTipText = text
End Property

Public Property Let Enabled(ByVal value As Boolean)
    isEnabled = value
    Normal
End Property

' 普段の色に戻す(パネルが, カーソルが離れたときに呼ぶ)
Public Sub Normal()
    body.BackColor = backNormal
    face.ForeColor = IIf(isEnabled, foreNormal, RGB(209, 207, 197))
End Sub

Private Sub Hover()
    If Not isEnabled Then Exit Sub
    If body.BackColor <> backPress Then body.BackColor = backHover
    face.ForeColor = foreHover
    owner.HoverButton Me
End Sub

Private Sub Press()
    If isEnabled Then body.BackColor = backPress
End Sub

Private Sub Release()
    If isEnabled Then body.BackColor = backHover
End Sub

Private Sub Clicked()
    If isEnabled Then owner.ButtonClicked Key
End Sub

Private Sub body_MouseMove(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    Hover
End Sub

Private Sub face_MouseMove(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    Hover
End Sub

Private Sub body_MouseDown(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    If Button = 1 Then Press
End Sub

Private Sub face_MouseDown(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    If Button = 1 Then Press
End Sub

Private Sub body_MouseUp(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    Release
End Sub

Private Sub face_MouseUp(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    Release
End Sub

Private Sub body_Click()
    Clicked
End Sub

Private Sub face_Click()
    Clicked
End Sub
