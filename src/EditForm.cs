using System;
using System.Drawing;
using System.Windows.Forms;

namespace Wakudori
{
    // 撮った画像と書き込みを持つ窓. 画像はこの窓を閉じたときに破棄する.
    internal sealed partial class EditForm : ThemedForm
    {
        private const int WM_NCHITTEST = 0x0084;
        private const int HTCLIENT = 1;
        private const int HTCAPTION = 2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;
        private const int ResizeEdge96 = 6;    // 縁のうち外側の, 大きさを変えられる幅
        private const int ResizeCorner96 = 16; // 角から, 斜めに変えられる範囲
        private const int MinStageHeight96 = 160;
        private const int HandleSize96 = 12; // つまみをつかめる広さ(描く丸は直径10〜12. H24)

        private enum DragKind { None, Pan, Move, Resize, Pen, Shape, Hide, Erase }

        private readonly Bitmap original;
        private readonly EditDoc doc;
        private readonly EditView view;
        private Rectangle toolbar;
        private Rectangle stage;
        private bool layoutReady; // コンストラクターが終わるまでは大きさが変わっても置き直さない

        // 編集した画像を保存するときに使う, 撮影時点の情報.
        private readonly DateTime capturedAt;
        private readonly string regionName;
        private readonly string saveDir;

        private EditPartKind? tool; // nullは選択の道具(消しゴムのときもnull)
        private bool eraser; // 消しゴムの道具(H29). 選ぶとtoolはnull
        // 消しゴムが届く広さ(画面のピクセル. 拡大率100%での半径). 小, 中, 大(H31). 開いたときは小
        private static readonly float[] EraserRadii96 = { 8, 16, 32 };
        private int eraserSize;
        private Point? eraserRingAt; // 届く広さの輪を描く位置(画面). 消しゴムのカーソルを出している間だけ
        private DragKind drag;
        private MouseButtons dragButton;
        private Point dragScreenStart;
        private Point dragScreenLast;
        private PointF dragImageStart;
        private EditHandle dragHandle;
        private PointF dragHandleOrigin;
        private EditPart dragOriginal;
        private EditPart preview;
        private int wheelDelta;
        private bool confirmingClose;

        public EditForm(Bitmap image, DateTime capturedAt, string regionName, string saveDir, Rectangle monitor)
            : base(Program.GetMonitorDpi(monitor) / 96f, false)
        {
            this.capturedAt = capturedAt;
            this.regionName = regionName;
            this.saveDir = saveDir;

            StartPosition = FormStartPosition.Manual;
            TopMost = false;
            MaximizeBox = true;
            MinimizeBox = true;
            Text = "Wakudori - 編集";
            BackColor = Theme.BgSubtle;
            ImeMode = ImeMode.Disable;
            SetStyle(ControlStyles.StandardDoubleClick, true);

            int openWindows = 0;
            foreach (Form form in Application.OpenForms)
                if (form is EditForm) openWindows++;

            Bounds = EditLayout.PlaceWindow(Screen.FromRectangle(monitor).WorkingArea, openWindows, UiScale);
            int border = S(12);
            toolbar = new Rectangle(border, border, ClientSize.Width - border * 2, S(44));
            stage = Rectangle.FromLTRB(toolbar.Left, toolbar.Bottom, toolbar.Right, ClientSize.Height - border);
            doc = new EditDoc(image.Size, UiScale);
            view = new EditView(stage, image.Size);
            tool = EditPartKind.Pen; // 開いたらすぐドラッグで書けるよう, ペンから始める(H28)
            BuildToolbar();
            MinimumSize = new Size(Math.Min(Width, S(ToolbarWidth96) + border * 2),
                Math.Min(Height, border * 2 + S(44) + S(MinStageHeight96)));
            layoutReady = true;
            outputFlash.Tick += delegate
            {
                outputFlash.Stop();
                BackColor = Theme.BgSubtle;
            };
            original = image;
        }

        public bool HasUnsavedChanges { get { return doc.Dirty; } }

        protected override void OnShown(EventArgs e)
        {
            BringToFront();
            base.OnShown(e); // ThemedFormがActivateする
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_DPICHANGED)
            {
                m.Result = IntPtr.Zero; // 開いたときの物理ピクセルで位置と大きさを扱う
                return;
            }

            base.WndProc(ref m);
            if (m.Msg == NativeMethods.WM_GETMINMAXINFO)
            {
                FitMaximizedToWorkArea(m.LParam);
                return;
            }
            if (m.Msg != WM_NCHITTEST || m.Result != new IntPtr(HTCLIENT)) return;

            long pos = m.LParam.ToInt64();
            Point p = PointToClient(new Point(unchecked((short)pos), unchecked((short)(pos >> 16))));
            int resize = ResizeHit(p);
            if (resize != 0)
            {
                m.Result = new IntPtr(resize);
                return;
            }
            if (!stage.Contains(p) && GetChildAtPoint(p) == null)
                m.Result = new IntPtr(HTCAPTION);
        }

        // 枠のない窓は最大化するとタスクバーまで覆うので, 窓があるモニターの作業領域に合わせる.
        // ptMinTrackSizeなどはbase.WndProcが入れた(MinimumSizeの)ままにし, 最大化の位置と大きさだけ書き換える.
        private void FitMaximizedToWorkArea(IntPtr lParam)
        {
            IntPtr monitor = NativeMethods.MonitorFromWindow(Handle, NativeMethods.MONITOR_DEFAULTTONEAREST);
            NativeMethods.MONITORINFO info = new NativeMethods.MONITORINFO();
            info.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
            if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info)) return;

            NativeMethods.MINMAXINFO mmi = (NativeMethods.MINMAXINFO)System.Runtime.InteropServices.Marshal.PtrToStructure(
                lParam, typeof(NativeMethods.MINMAXINFO));
            mmi.ptMaxPosition = new NativeMethods.POINT(
                info.rcWork.Left - info.rcMonitor.Left, info.rcWork.Top - info.rcMonitor.Top);
            mmi.ptMaxSize = new NativeMethods.POINT(
                info.rcWork.Right - info.rcWork.Left, info.rcWork.Bottom - info.rcWork.Top);
            System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, false);
        }

        // 最大化している間は縁をなくして, 帯と台を作業領域いっぱいに広げる.
        private int BorderWidth()
        {
            return WindowState == FormWindowState.Maximized ? 0 : S(12);
        }

        // 外周の縁の外側が大きさを変える所. 内側は窓を動かす所のまま. 当たらなければ0.
        private int ResizeHit(Point p)
        {
            if (WindowState != FormWindowState.Normal) return 0; // 最大化中は大きさを変えられない
            int edge = S(ResizeEdge96), corner = S(ResizeCorner96);
            bool left = p.X < edge, right = p.X >= ClientSize.Width - edge;
            bool top = p.Y < edge, bottom = p.Y >= ClientSize.Height - edge;
            if (!left && !right && !top && !bottom) return 0;

            bool nearLeft = p.X < corner, nearRight = p.X >= ClientSize.Width - corner;
            bool nearTop = p.Y < corner, nearBottom = p.Y >= ClientSize.Height - corner;
            if ((left || top) && nearLeft && nearTop) return HTTOPLEFT;
            if ((right || top) && nearRight && nearTop) return HTTOPRIGHT;
            if ((left || bottom) && nearLeft && nearBottom) return HTBOTTOMLEFT;
            if ((right || bottom) && nearRight && nearBottom) return HTBOTTOMRIGHT;
            if (left) return HTLEFT;
            if (right) return HTRIGHT;
            if (top) return HTTOP;
            return HTBOTTOM;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (!layoutReady || WindowState == FormWindowState.Minimized) return;

            int border = BorderWidth();
            toolbar = new Rectangle(border, border, ClientSize.Width - border * 2, S(44));
            stage = Rectangle.FromLTRB(toolbar.Left, toolbar.Bottom, toolbar.Right, ClientSize.Height - border);
            UpdateMaximizeButton();
            if (stage.Width <= 0 || stage.Height <= 0) return;

            if (optionsPopup != null) optionsPopup.Close();
            view.SetStage(stage);
            LayoutToolbar();
            if (textEditor != null) PlaceTextEditor();
            Invalidate();
        }

        private void SelectTool(EditPartKind? kind)
        {
            tool = kind;
            eraser = false;
            if (kind.HasValue) doc.Select(null);
            Redraw();
        }

        // 道具のボタン(H32): 選んでいる道具か, 選んでいる部品の種類の道具をもう一度押すと, その設定を出す
        private void OnToolButton(EditPartKind? kind)
        {
            if (kind.HasValue && !eraser && (tool == kind || OptionsTargetsSelection(kind.Value)))
            {
                ShowToolOptions(kind.Value, ToolButtonOf(kind.Value));
                return;
            }
            SelectTool(kind);
        }

        // 選択の道具で, kindの部品を選んでいるか(そのときの設定は選んだ部品に当たる)
        private bool OptionsTargetsSelection(EditPartKind kind)
        {
            return !tool.HasValue && !eraser && doc.Selected != null && doc.Selected.Kind == kind;
        }

        private static bool IsShapeTool(EditPartKind kind)
        {
            return kind == EditPartKind.Rect || kind == EditPartKind.Ellipse || kind == EditPartKind.Triangle;
        }

        private BarButton ToolButtonOf(EditPartKind kind)
        {
            foreach (BarButton button in toolButtons)
                if ((EditPartKind?)button.Tag == kind) return button;
            return null;
        }

        private void SelectEraser()
        {
            if (eraser)
            {
                ShowEraserSizes(); // 選んでいる消しゴムをもう一度押すと, 大きさを選ぶ(H31)
                return;
            }
            tool = null;
            eraser = true;
            doc.Select(null);
            Redraw();
        }

        private void SelectColor(int index)
        {
            doc.SetColor(EditDefaults.Colors[index]);
            Redraw();
            UpdateCursor(PointToClient(Control.MousePosition)); // ペンのカーソルの先の色を変える
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (drag != DragKind.None || !stage.Contains(e.Location)) return;

            PointF p = view.ToImage(e.Location);
            if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && SpaceDown))
            {
                drag = DragKind.Pan;
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (!tool.HasValue && !eraser && e.Clicks == 2 && !ShiftDown)
                {
                    EditPart part = PartAt(p);
                    if (part != null && part.Kind == EditPartKind.Text)
                    {
                        BeginTextEdit(part.Start, part);
                        return;
                    }
                }

                dragHandle = tool.HasValue || eraser ? EditHandle.None : HandleAt(p);
                if (dragHandle != EditHandle.None)
                {
                    foreach (EditHandlePoint handle in doc.HandlesOf())
                        if (handle.Handle == dragHandle) dragHandleOrigin = handle.Position;
                    drag = DragKind.Resize;
                }
                else if (ShiftDown)
                {
                    drag = DragKind.Hide;
                }
                else if (eraser)
                {
                    drag = DragKind.Erase;
                }
                else if (!tool.HasValue)
                {
                    doc.Select(PartAt(p));
                    Redraw();
                    if (doc.Selected != null) drag = DragKind.Move;
                }
                else if (tool == EditPartKind.Pen)
                {
                    drag = DragKind.Pen;
                    preview = EditPart.CreatePen(p, doc.Defaults);
                }
                else if (tool == EditPartKind.Text)
                {
                    if (view.ImageRect.Contains(e.Location)) BeginTextEdit(p, null);
                }
                else
                {
                    drag = DragKind.Shape;
                }
            }

            if (drag == DragKind.None) return;
            if (drag == DragKind.Move || drag == DragKind.Resize)
            {
                dragOriginal = doc.Selected.Clone();
                doc.BeginChange();
            }
            if (drag == DragKind.Erase)
            {
                doc.BeginChange(); // 1回のドラッグで消したものを, 元に戻す1回で戻す
                doc.EraseAt(p, EraserRadius()); // クリックだけでも消す
                Redraw(); // 押している間は届く広さの丸を出す
            }
            dragButton = e.Button;
            dragScreenStart = dragScreenLast = e.Location;
            dragImageStart = p;
            Capture = true;
            UpdateCursor(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag != DragKind.None) UpdateDrag(e.Location);
            UpdateCursor(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag == DragKind.None || e.Button != dragButton) return;

            if (e.Location != dragScreenStart || e.Location != dragScreenLast) UpdateDrag(e.Location);
            if (preview != null)
            {
                doc.Add(preview);
                if (drag != DragKind.Pen) tool = null;
            }
            EndDrag();
            UpdateCursor(e.Location);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && drag != DragKind.None) EndDrag();
        }

        private void UpdateDrag(Point location)
        {
            PointF p = view.ToImage(location);
            switch (drag)
            {
                case DragKind.Pan:
                    view.Pan(location.X - dragScreenLast.X, location.Y - dragScreenLast.Y);
                    break;
                case DragKind.Move:
                    doc.MoveSelected(dragOriginal, p.X - dragImageStart.X, p.Y - dragImageStart.Y);
                    break;
                case DragKind.Resize:
                    if (location == dragScreenStart && location == dragScreenLast) return;
                    // つまみの端を押しても, つまみの中心がカーソル位置に飛ばないようにする.
                    PointF target = new PointF(dragHandleOrigin.X + p.X - dragImageStart.X,
                        dragHandleOrigin.Y + p.Y - dragImageStart.Y);
                    doc.ResizeSelected(dragOriginal, dragHandle, target, ShiftDown);
                    break;
                case DragKind.Pen:
                    preview.AddPoint(p);
                    break;
                case DragKind.Shape:
                    preview = EditPart.FromDrag(tool.Value, ClampToImage(dragImageStart),
                        ClampToImage(p), doc.Defaults, ShiftDown);
                    break;
                case DragKind.Hide:
                    preview = EditPart.FromDrag(EditPartKind.Rect, ClampToImage(dragImageStart),
                        ClampToImage(p), doc.Defaults, true, true);
                    break;
                case DragKind.Erase:
                    EraseAlong(view.ToImage(dragScreenLast), p);
                    break;
            }
            dragScreenLast = location;
            Invalidate(stage);
        }

        // 前の位置から今の位置までを, 届く広さの半分ずつの点でこする(速く動かしても間を飛ばさないため).
        private void EraseAlong(PointF from, PointF to)
        {
            float radius = EraserRadius();
            double length = Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));
            int n = Math.Max(1, (int)Math.Ceiling(length / Math.Max(0.5, radius / 2)));
            for (int i = 1; i <= n; i++)
                doc.EraseAt(new PointF(from.X + (to.X - from.X) * i / n, from.Y + (to.Y - from.Y) * i / n), radius);
        }

        // 画面で同じ広さになるよう, 画像のピクセルに直す.
        private float EraserRadius()
        {
            return EraserRadii96[eraserSize] * UiScale / view.Scale;
        }

        private void EndDrag()
        {
            drag = DragKind.None;
            dragOriginal = null;
            preview = null;
            doc.EndChange();
            if (Capture) Capture = false;
            Redraw();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (textEditor != null || drag != DragKind.None || !stage.Contains(e.Location)) return;
            wheelDelta += e.Delta;
            int step = SystemInformation.MouseWheelScrollDelta;
            int steps = wheelDelta / step;
            wheelDelta %= step;
            view.Zoom(e.Location, steps);
            Invalidate(stage);
            UpdateCursor(e.Location);
        }

        private PointF ClampToImage(PointF p)
        {
            return new PointF(Math.Max(0, Math.Min(doc.ImageSize.Width, p.X)),
                Math.Max(0, Math.Min(doc.ImageSize.Height, p.Y)));
        }

        private EditHandle HandleAt(PointF p)
        {
            return doc.HandleAt(p, HandleSize96 * UiScale / (2 * view.Scale));
        }

        private EditPart PartAt(PointF p)
        {
            if (p.X < 0 || p.Y < 0 || p.X > doc.ImageSize.Width || p.Y > doc.ImageSize.Height) return null;
            return doc.HitTest(p, 4 * UiScale / view.Scale);
        }

        private static bool ShiftDown { get { return (ModifierKeys & Keys.Shift) != 0; } }
        private static bool SpaceDown { get { return NativeMethods.GetKeyState((int)Keys.Space) < 0; } }

        private void UpdateCursor(Point location)
        {
            Cursor cursor = Cursors.Default;
            bool ring = false; // 消しゴムの届く広さの輪を出すか
            if (drag == DragKind.Pan || drag == DragKind.Move)
                cursor = Cursors.SizeAll;
            else if (drag == DragKind.Resize)
                cursor = ResizeCursor(dragHandle);
            else if (drag == DragKind.Pen)
                cursor = PenCursor();
            else if (drag == DragKind.Erase)
            {
                cursor = EraserCursor();
                ring = true;
            }
            else if (drag != DragKind.None)
                cursor = Cursors.Cross;
            else if (stage.Contains(location))
            {
                PointF p = view.ToImage(location);
                EditHandle handle = tool.HasValue || eraser ? EditHandle.None : HandleAt(p);
                if (SpaceDown) cursor = Cursors.SizeAll;
                else if (handle != EditHandle.None) cursor = ResizeCursor(handle);
                else if (tool == EditPartKind.Pen && !ShiftDown) cursor = PenCursor();
                else if (eraser && !ShiftDown)
                {
                    cursor = EraserCursor();
                    ring = true;
                }
                else if (tool.HasValue || ShiftDown) cursor = Cursors.Cross;
                else if (PartAt(p) != null) cursor = Cursors.SizeAll;
            }
            Cursor = cursor;
            SetEraserRing(ring ? location : (Point?)null);
        }

        private void SetEraserRing(Point? at)
        {
            if (eraserRingAt == at) return;
            eraserRingAt = at;
            Invalidate(stage);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (drag == DragKind.None) SetEraserRing(null);
        }

        private Cursor ResizeCursor(EditHandle handle)
        {
            switch (handle)
            {
                case EditHandle.TopLeft:
                case EditHandle.BottomRight: return Cursors.SizeNWSE;
                case EditHandle.TopRight:
                case EditHandle.BottomLeft: return Cursors.SizeNESW;
                case EditHandle.Left:
                case EditHandle.Right: return Cursors.SizeWE;
                case EditHandle.Top:
                case EditHandle.Bottom: return Cursors.SizeNS;
                default:
                    EditPart part = doc.Selected;
                    float dx = part.End.X - part.Start.X, dy = part.End.Y - part.Start.Y;
                    const float tan22 = 0.414214f;
                    if (Math.Abs(dy) <= Math.Abs(dx) * tan22) return Cursors.SizeWE;
                    if (Math.Abs(dx) <= Math.Abs(dy) * tan22) return Cursors.SizeNS;
                    return (dx > 0) == (dy > 0) ? Cursors.SizeNWSE : Cursors.SizeNESW;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Alt+Sで設定画面, Alt+Mでマニュアル(H26). 編集の窓は開いたままにする. 変換中は日本語入力に任せる.
            if ((keyData == (Keys.Alt | Keys.S) || keyData == (Keys.Alt | Keys.M)) && (textEditor == null || !textEditor.Composing))
            {
                if ((keyData & Keys.KeyCode) == Keys.S) AppCommands.Settings();
                else AppCommands.Manual();
                return true;
            }

            if (textEditor != null)
            {
                if (keyData == (Keys.Control | Keys.S) && !textEditor.Composing) SaveEditedImage();
                else return base.ProcessCmdKey(ref msg, keyData);
                return true;
            }

            if (keyData == Keys.Escape)
            {
                if (drag != DragKind.None) EndDrag();
                if (doc.Selected == null) Close();
                else
                {
                    doc.Select(null);
                    Redraw();
                }
                return true;
            }

            int index = -1;
            if (keyData >= Keys.D1 && keyData <= Keys.D7) index = keyData - Keys.D1;
            else if (keyData >= Keys.NumPad1 && keyData <= Keys.NumPad7) index = keyData - Keys.NumPad1;
            if (index >= 0)
            {
                if (drag == DragKind.None) SelectColor(index);
                return true;
            }

            switch (keyData)
            {
                case Keys.Control | Keys.C:
                    CopyEditedImage();
                    return true;
                case Keys.Control | Keys.S:
                    SaveEditedImage();
                    return true;
                case Keys.Control | Keys.Z:
                    if (drag == DragKind.None && doc.Undo()) Redraw();
                    return true;
                case Keys.Control | Keys.Y:
                    if (drag == DragKind.None && doc.Redo()) Redraw();
                    return true;
                case Keys.Control | Keys.Shift | Keys.Z:
                    if (drag == DragKind.None && doc.Redo()) Redraw();
                    return true;
                case Keys.Delete:
                    if (drag == DragKind.None && doc.DeleteSelected()) Redraw();
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && e.CloseReason == CloseReason.UserClosing) FinishTextEdit(true);
            if (e.Cancel || e.CloseReason != CloseReason.UserClosing || !HasUnsavedChanges) return;

            if (confirmingClose)
            {
                e.Cancel = true;
                return;
            }

            confirmingClose = true;
            try
            {
                e.Cancel = !Notice.Confirm(this, "書き込みを保存していません",
                    "保存かコピーの後に変えた書き込みがあります. 閉じると消えます.", "閉じる");
            }
            finally
            {
                confirmingClose = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                RemoveTextEditor();
                DisposePenCursor();
                DisposeEraserCursor();
                if (optionsPopup != null) optionsPopup.Dispose();
                outputFlash.Dispose();
                toolbarTips.Dispose();
                if (original != null) original.Dispose();
                if (stageLayer != null) stageLayer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
