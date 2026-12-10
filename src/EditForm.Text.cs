using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace Wakudori
{
    internal sealed partial class EditForm : IMessageFilter
    {
        private TextEntry textEditor;
        private EditPart editingText;
        private PointF textOrigin;
        private float textFontSize;
        private Color textColor;
        private Timer caretTimer;
        private bool caretOn;

        [DllImport("imm32.dll")]
        private static extern IntPtr ImmGetContext(IntPtr window);
        [DllImport("imm32.dll")]
        private static extern bool ImmNotifyIME(IntPtr context, uint action, uint index, uint value);
        [DllImport("imm32.dll")]
        private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);
        [DllImport("imm32.dll")]
        private static extern int ImmGetCompositionStringW(IntPtr context, uint index, byte[] buffer, int length);
        [DllImport("imm32.dll")]
        private static extern bool ImmSetCandidateWindow(IntPtr context, ref CandidateForm form);
        [DllImport("imm32.dll")]
        private static extern bool ImmSetCompositionWindow(IntPtr context, ref CompositionForm form);

        [StructLayout(LayoutKind.Sequential)]
        private struct ImePoint { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct ImeRect { public int Left; public int Top; public int Right; public int Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct CandidateForm
        {
            public uint Index;
            public uint Style;
            public ImePoint CurrentPos;
            public ImeRect Area;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CompositionForm
        {
            public uint Style;
            public ImePoint CurrentPos;
            public ImeRect Area;
        }

        private const uint GcsCursorPos = 0x0080;
        private const uint GcsCompStr = 0x0008;

        private void BeginTextEdit(PointF origin, EditPart part)
        {
            Capture = false;
            doc.Select(part);
            editingText = part;
            textOrigin = origin;
            Color color = part == null ? doc.Defaults.Color : part.Color;
            float size = part == null ? doc.Defaults.FontSize : part.FontSize;
            textFontSize = size;
            textColor = color;
            textEditor = new TextEntry(Theme.BodyBold(size * view.Scale), FinishTextEdit)
            {
                AccessibleName = "文字を入力",
                ForeColor = color,
                BackColor = Theme.Surface,
                Text = part == null ? string.Empty : part.Text
            };
            // 台からはみ出さないよう, 入力の位置を台の中に寄せる.
            Size min = TextEntryMinSize(textEditor);
            Point anchor = Point.Round(view.ToScreen(textOrigin));
            int x = Math.Max(stage.Left, Math.Min(anchor.X, stage.Right - min.Width));
            int y = Math.Max(stage.Top, Math.Min(anchor.Y, stage.Bottom - min.Height));
            textOrigin = view.ToImage(new Point(x, y));
            PlaceTextEditor();
            textEditor.TextChanged += delegate
            {
                PlaceTextEditor();
                TextEntryChanged();
            };
            textEditor.ImeChanged += TextEntryChanged;
            Controls.Add(textEditor);
            textEditor.Focus();
            textEditor.SelectionStart = textEditor.TextLength;

            caretTimer = new Timer { Interval = SystemInformation.CaretBlinkTime > 0 ? SystemInformation.CaretBlinkTime : 530 };
            caretTimer.Tick += delegate
            {
                caretOn = !caretOn;
                InvalidateTextEntry();
            };
            ResetCaret();
            Application.AddMessageFilter(this);
            Redraw();
        }

        private Size TextEntryMinSize(TextEntry box)
        {
            return new Size(Math.Min(stage.Width, S(120)), Math.Min(stage.Height, box.Font.Height * 2 + S(4)));
        }

        // 入力欄は文字の入力と編集だけに使い, 画面には見せない(窓の外に置く). 描くのはDrawTextEntry.
        private void PlaceTextEditor()
        {
            TextEntry box = textEditor;
            Size text = TextRenderer.MeasureText(box.Text, box.Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            Size min = TextEntryMinSize(box);
            box.SetBounds(-10000, -10000, Math.Max(min.Width, text.Width + S(12)),
                Math.Max(min.Height, text.Height + box.Font.Height + S(4)));
        }

        private void ResetCaret()
        {
            caretOn = true;
            if (caretTimer == null) return;
            caretTimer.Stop();
            caretTimer.Start();
        }

        // 文字, 変換中の文字, カーソルのどれかが変わったとき. カーソルを点いた状態に戻して描き直す.
        private void TextEntryChanged()
        {
            if (textEditor == null) return;
            ResetCaret();
            if (textEditor.Composing) PlaceImeWindows();
            Invalidate(stage);
        }

        private void InvalidateTextEntry()
        {
            if (textEditor == null) return;
            Rectangle frame = Rectangle.Ceiling(TextFrame(null));
            Invalidate(Rectangle.Inflate(frame, S(4), S(4)));
        }

        // 描く文字(カーソルの位置に変換中の文字を差し込んだもの)と, 変換中の範囲, カーソルの位置を返す.
        private string TextEntryString(out int compStart, out int compLength, out int caret)
        {
            TextEntry box = textEditor;
            string comp = box.CompositionText;
            string text = box.Text;
            int start = Math.Max(0, Math.Min(box.SelectionStart, text.Length));
            compStart = start;
            compLength = comp.Length;
            if (comp.Length == 0)
            {
                caret = start;
                return text;
            }
            int end = Math.Min(text.Length, start + box.SelectionLength);
            caret = start + Math.Max(0, Math.Min(box.CompositionCursor, comp.Length));
            return text.Substring(0, start) + comp + text.Substring(end);
        }

        // 行の頭からcount文字までの右端(画像のピクセル). 0文字のときは描き始めの位置(左の余白)を返す.
        private static float LineX(Graphics g, Font font, StringFormat format, string line, int count)
        {
            string probe = line.Length == 0 ? "A" : line;
            int n = count <= 0 ? 1 : Math.Min(count, probe.Length);
            format.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, n) });
            Region[] regions = g.MeasureCharacterRanges(probe, font, new RectangleF(0, 0, 100000, 100000), format);
            try
            {
                RectangleF bounds = regions[0].GetBounds(g);
                return count <= 0 || line.Length == 0 ? bounds.Left : bounds.Right;
            }
            finally { foreach (Region region in regions) region.Dispose(); }
        }

        // 画面の座標で, 入力中の文字を囲む点線の枠(余白込み). gがnullなら一時のGraphicsを使う.
        private RectangleF TextFrame(Graphics g)
        {
            Graphics own = g == null ? CreateGraphics() : null;
            try
            {
                Graphics use = g ?? own;
                int compStart, compLength, caret;
                string full = TextEntryString(out compStart, out compLength, out caret);
                using (Font font = Theme.BodyBold(textFontSize))
                using (StringFormat format = EditRender.TextFormat())
                {
                    GraphicsUnit unit = use.PageUnit;
                    use.PageUnit = GraphicsUnit.Pixel;
                    use.TextRenderingHint = TextRenderingHint.AntiAlias;
                    float lineHeight = font.GetHeight(use);
                    float width = textFontSize * 1.2f;
                    int lines = 1;
                    if (full.Length > 0)
                    {
                        width = Math.Max(width, use.MeasureString(full, font, PointF.Empty, format).Width);
                        foreach (char c in full) if (c == '\n') lines++;
                    }
                    use.PageUnit = unit;
                    PointF topLeft = view.ToScreen(textOrigin);
                    float padX = 4 * UiScale, padY = 2 * UiScale;
                    return new RectangleF(topLeft.X - padX, topLeft.Y - padY,
                        width * view.Scale + padX * 2, lineHeight * lines * view.Scale + padY * 2);
                }
            }
            finally { if (own != null) own.Dispose(); }
        }

        // カーソルの行の四角(窓のクライアント座標, 幅0). 描くのと同じFontとStringFormatで測る.
        private RectangleF CaretRect(Graphics g)
        {
            int compStart, compLength, caret;
            string full = TextEntryString(out compStart, out compLength, out caret);
            int lineStart = 0, lineIndex = 0;
            for (int i = 0; i < caret && i < full.Length; i++)
                if (full[i] == '\n') { lineIndex++; lineStart = i + 1; }
            int lineEnd = lineStart;
            while (lineEnd < full.Length && full[lineEnd] != '\r' && full[lineEnd] != '\n') lineEnd++;
            string line = full.Substring(lineStart, lineEnd - lineStart);
            using (Font font = Theme.BodyBold(textFontSize))
            using (StringFormat format = EditRender.TextFormat())
            {
                GraphicsUnit unit = g.PageUnit;
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                float lineHeight = font.GetHeight(g);
                float x = LineX(g, font, format, line, Math.Min(caret - lineStart, line.Length));
                g.PageUnit = unit;
                PointF p = view.ToScreen(new PointF(textOrigin.X + x, textOrigin.Y + lineIndex * lineHeight));
                return new RectangleF(p.X, p.Y, 0, lineHeight * view.Scale);
            }
        }

        // 変換候補の窓と変換中の文字の位置を, 描いている文字のカーソルに合わせる.
        private void PlaceImeWindows()
        {
            TextEntry box = textEditor;
            if (box == null || !box.IsHandleCreated) return;
            RectangleF caret;
            using (Graphics g = CreateGraphics()) caret = CaretRect(g);
            // IMEの文脈を持つのはTextEntryなので, その窓のクライアント座標に直す(画面の外を指してよい).
            int x = (int)Math.Round(caret.X) - box.Left;
            int top = (int)Math.Round(caret.Y) - box.Top;
            int bottom = (int)Math.Round(caret.Bottom) - box.Top;
            IntPtr context = ImmGetContext(box.Handle);
            if (context == IntPtr.Zero) return;
            try
            {
                ImeRect area = new ImeRect { Left = x, Top = top, Right = x + 1, Bottom = bottom };
                CandidateForm candidate = new CandidateForm
                {
                    Index = 0,
                    Style = 0x0080, // CFS_EXCLUDE
                    CurrentPos = new ImePoint { X = x, Y = bottom },
                    Area = area
                };
                ImmSetCandidateWindow(context, ref candidate);
                CompositionForm composition = new CompositionForm
                {
                    Style = 0x0002, // CFS_POINT
                    CurrentPos = new ImePoint { X = x, Y = bottom },
                    Area = area
                };
                ImmSetCompositionWindow(context, ref composition);
            }
            finally { ImmReleaseContext(box.Handle, context); }
        }

        // 入力中の文字を, 確定した後と同じ書体, 大きさ, 色で台の上に描く. 枠, 変換中の下線, カーソルも描く.
        private void DrawTextEntry(Graphics g)
        {
            if (textEditor == null) return;
            int compStart, compLength, caret;
            string full = TextEntryString(out compStart, out compLength, out caret);
            RectangleF frame = TextFrame(g);
            using (Pen outline = new Pen(Theme.TextTertiary, UiScale) { DashPattern = new[] { 4f, 3f } })
                g.DrawRectangle(outline, frame.X, frame.Y, frame.Width, frame.Height);

            // 文字は画像の座標で, 確定後(EditRender.DrawPart)と同じ描き方をする.
            GraphicsState state = g.Save();
            g.SetClip(view.ImageRect, CombineMode.Intersect);
            g.TranslateTransform(view.ImageRect.Left, view.ImageRect.Top);
            g.ScaleTransform(view.Scale, view.Scale);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (Font font = Theme.BodyBold(textFontSize))
            using (SolidBrush ink = new SolidBrush(textColor))
            using (StringFormat format = EditRender.TextFormat())
                g.DrawString(full, font, ink, textOrigin, format);
            g.Restore(state);

            if (compLength > 0) DrawCompositionUnderline(g, full, compStart, compLength);

            if (caretOn)
            {
                RectangleF c = CaretRect(g);
                float w = 2 * UiScale;
                using (SolidBrush ink = new SolidBrush(textColor))
                    g.FillRectangle(ink, c.X - w / 2, c.Y, w, c.Height);
            }
        }

        // 変換中の文字の下に, 行ごとに点線の下線を引く.
        private void DrawCompositionUnderline(Graphics g, string full, int compStart, int compLength)
        {
            using (Font font = Theme.BodyBold(textFontSize))
            using (StringFormat format = EditRender.TextFormat())
            using (Pen underline = new Pen(textColor, Math.Max(1f, UiScale)) { DashStyle = DashStyle.Dot })
            {
                GraphicsUnit unit = g.PageUnit;
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                float lineHeight = font.GetHeight(g);
                int lineStart = 0, lineIndex = 0;
                while (lineStart <= full.Length)
                {
                    int next = full.IndexOf('\n', lineStart);
                    int lineEnd = next < 0 ? full.Length : next;
                    if (lineEnd > lineStart && full[lineEnd - 1] == '\r') lineEnd--;
                    int from = Math.Max(compStart, lineStart), to = Math.Min(compStart + compLength, lineEnd);
                    if (from < to)
                    {
                        string line = full.Substring(lineStart, lineEnd - lineStart);
                        float x0 = LineX(g, font, format, line, from - lineStart);
                        float x1 = LineX(g, font, format, line, to - lineStart);
                        float imageY = textOrigin.Y + (lineIndex + 1) * lineHeight;
                        PointF a = view.ToScreen(new PointF(textOrigin.X + x0, imageY));
                        PointF b = view.ToScreen(new PointF(textOrigin.X + x1, imageY));
                        g.DrawLine(underline, a.X, a.Y - underline.Width, b.X, b.Y - underline.Width);
                    }
                    if (next < 0) break;
                    lineStart = next + 1;
                    lineIndex++;
                }
                g.PageUnit = unit;
            }
        }

        private void FinishTextEdit(bool apply)
        {
            if (textEditor == null) return;
            string text = textEditor.Text;
            EditPart part = editingText;
            RemoveTextEditor();

            if (apply)
            {
                if (text.Length == 0)
                {
                    if (part != null) doc.DeleteSelected();
                }
                else if (part == null)
                {
                    part = EditPart.CreateText(textOrigin, text, doc.Defaults);
                    part.SetTextSize(MeasureText(text, part.FontSize));
                    doc.Add(part);
                }
                else if (text != part.Text)
                {
                    SizeF size = MeasureText(text, part.FontSize);
                    doc.SetText(text);
                    part.SetTextSize(size);
                }
                tool = null;
            }
            Redraw();
        }

        private SizeF MeasureText(string text, float size)
        {
            using (Graphics g = CreateGraphics())
            {
                g.PageUnit = GraphicsUnit.Pixel;
                return EditRender.MeasureText(g, text, size);
            }
        }

        private void RemoveTextEditor()
        {
            TextEntry box = textEditor;
            if (box == null) return;
            textEditor = null;
            editingText = null;
            if (caretTimer != null)
            {
                caretTimer.Dispose();
                caretTimer = null;
            }
            Application.RemoveMessageFilter(this);
            box.Dispose();
        }

        bool IMessageFilter.PreFilterMessage(ref Message m)
        {
            if (textEditor == null) return false;
            switch (m.Msg)
            {
                case 0x0201: // WM_LBUTTONDOWN
                case 0x0203: // WM_LBUTTONDBLCLK
                case 0x0204: // WM_RBUTTONDOWN
                case 0x0207: // WM_MBUTTONDOWN
                case 0x00A1: // WM_NCLBUTTONDOWN
                case 0x00A4: // WM_NCRBUTTONDOWN
                case 0x00A7: // WM_NCMBUTTONDOWN
                    break;
                default:
                    return false;
            }

            Control target = Control.FromChildHandle(m.HWnd);
            if (target == null || target == textEditor) return false;
            TextEntry box = textEditor;
            CompleteIme(box);
            BeginInvoke((MethodInvoker)delegate
            {
                if (textEditor == box) FinishTextEdit(true);
            });
            // 台のクリックは文字の確定に使い, 今置いた部品の選択を保つ.
            return target == this && stage.Contains(PointToClient(Cursor.Position));
        }

        private static void CompleteIme(TextEntry box)
        {
            if (box == null) return;
            IntPtr context = ImmGetContext(box.Handle);
            if (context == IntPtr.Zero) return;
            try { ImmNotifyIME(context, 0x0015, 0x0001, 0); } // NI_COMPOSITIONSTR / CPS_COMPLETE
            finally { ImmReleaseContext(box.Handle, context); }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            TextEntry box = textEditor;
            if (box != null)
                BeginInvoke((MethodInvoker)delegate
                {
                    if (textEditor == box && !ContainsFocus) FinishTextEdit(true);
                });
        }

        private sealed class TextEntry : TextBox
        {
            private readonly Font entryFont;
            private readonly Action<bool> finish;

            public bool Composing { get; private set; }
            // 日本語入力の変換中の文字(まだ確定していない文字)とその中のカーソルの位置. 描くのはEditFormの役目.
            public string CompositionText { get; private set; }
            public int CompositionCursor { get; private set; }
            public event Action ImeChanged;

            public TextEntry(Font font, Action<bool> finish)
            {
                entryFont = font;
                this.finish = finish;
                Font = font;
                BorderStyle = BorderStyle.None;
                Multiline = true;
                AcceptsReturn = true;
                WordWrap = false;
                ImeMode = ImeMode.On;
                CompositionText = string.Empty;
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (!Composing && (keyData == Keys.Enter || keyData == Keys.Escape))
                {
                    finish(keyData == Keys.Enter);
                    return true;
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }

            protected override bool IsInputKey(Keys keyData)
            {
                if (keyData == (Keys.Shift | Keys.Enter) ||
                    (Composing && (keyData == Keys.Enter || keyData == Keys.Escape))) return true;
                return base.IsInputKey(keyData);
            }

            protected override void WndProc(ref Message m)
            {
                switch (m.Msg)
                {
                    case 0x0281: // WM_IME_SETCONTEXT: IMEの変換中の文字の窓(白地の小窓)を出さない
                        // ISC_SHOWUICOMPOSITIONWINDOW(0x80000000)を外す. 候補の窓は出す.
                        m.LParam = new IntPtr(unchecked((int)m.LParam.ToInt64()) & 0x7FFFFFFF);
                        base.WndProc(ref m);
                        return;
                    case 0x010D: // WM_IME_STARTCOMPOSITION
                        Composing = true;
                        base.WndProc(ref m);
                        RaiseImeChanged();
                        return;
                    case 0x010F: // WM_IME_COMPOSITION
                        base.WndProc(ref m); // 確定した文字(GCS_RESULTSTR)はTextBoxに入る
                        ReadComposition(unchecked((uint)m.LParam.ToInt64()));
                        RaiseImeChanged();
                        return;
                    case 0x010E: // WM_IME_ENDCOMPOSITION
                        Composing = false;
                        CompositionText = string.Empty;
                        CompositionCursor = 0;
                        base.WndProc(ref m);
                        RaiseImeChanged();
                        return;
                    case 0x0100: // WM_KEYDOWN
                    case 0x0101: // WM_KEYUP
                    case 0x0102: // WM_CHAR
                        base.WndProc(ref m);
                        RaiseImeChanged(); // カーソルの移動を描き直す
                        return;
                }
                base.WndProc(ref m);
            }

            private void ReadComposition(uint flags)
            {
                string text = string.Empty;
                int cursor = 0;
                if ((flags & GcsCompStr) != 0)
                {
                    IntPtr context = ImmGetContext(Handle);
                    if (context != IntPtr.Zero)
                    {
                        try
                        {
                            int bytes = ImmGetCompositionStringW(context, GcsCompStr, null, 0);
                            if (bytes > 0)
                            {
                                byte[] buffer = new byte[bytes];
                                ImmGetCompositionStringW(context, GcsCompStr, buffer, bytes);
                                text = Encoding.Unicode.GetString(buffer, 0, bytes);
                            }
                            int pos = ImmGetCompositionStringW(context, GcsCursorPos, null, 0);
                            cursor = pos >= 0 && pos <= text.Length ? pos : text.Length;
                        }
                        finally { ImmReleaseContext(Handle, context); }
                    }
                }
                CompositionText = text;
                CompositionCursor = cursor;
            }

            private void RaiseImeChanged()
            {
                if (ImeChanged != null) ImeChanged();
            }

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (disposing) entryFont.Dispose();
            }
        }
    }
}
