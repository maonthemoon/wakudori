VERSION 1.0 CLASS
BEGIN
  MultiUse = -1  'True
END
Attribute VB_Name = "WakudoriEvents"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = False
Attribute VB_Exposed = False
' PowerPointのイベントを受けて, WakudoriMainへ渡す(Auto_Openで作る)
Option Explicit

Public WithEvents App As PowerPoint.Application

Private Sub App_AfterPresentationOpen(ByVal Pres As Presentation)
    ShowPanelFor Pres
End Sub

Private Sub App_AfterNewPresentation(ByVal Pres As Presentation)
    ShowPanelFor Pres
End Sub

Private Sub App_PresentationClose(ByVal Pres As Presentation)
    ClosePanelFor Pres
End Sub

Private Sub App_WindowActivate(ByVal Pres As Presentation, ByVal Wn As DocumentWindow)
    ReshowPanel Wn
End Sub

' 閉じた後に窓がアクティブになったことが伝わらない場合があるので, 選んでいるものが変わったときも出し直す
Private Sub App_WindowSelectionChange(ByVal Sel As Selection)
    On Error Resume Next
    ReshowPanel ActiveWindow
End Sub
