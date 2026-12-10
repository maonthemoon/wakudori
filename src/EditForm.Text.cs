using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace Wakudori
{
    internal sealed partial class EditForm : IMessageFilter
    {
        private TextEntry textEditor;
        private EditPart editingText;
        private PointF textOrigin;

        [DllImport("imm32.dll")]
        private static extern IntPtr ImmGetContext(IntPtr window);
        [DllImport("imm32.dll")]
        private static extern bool ImmNotifyIME(IntPtr context, uint action, uint index, uint value);
        [DllImport("imm32.dll")]
        private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);

        private void BeginTextEdit(PointF origin, EditPart part)
        {
            Capture = false;
            doc.Select(part);
            editingText = part;
            textOrigin = origin;
            Color color = part == null ? doc.Defaults.Color : part.Color;
            float size = part == null ? doc.Defaults.FontSize : part.FontSize;
            textEditor = new TextEntry(Theme.BodyBold(size * view.Scale), FinishTextEdit)
            {
                AccessibleName = "文字を入力",
                ForeColor = color,
                BackColor = color.ToArgb() == Theme.Surface.ToArgb() ? Theme.Text : Theme.Surface,
                Text = part == null ? string.Empty : part.Text
            };
            PlaceTextEditor();
            textOrigin = view.ToImage(new Point(textEditor.Left, textEditor.Top));
            textEditor.TextChanged += delegate { PlaceTextEditor(); };
            Controls.Add(textEditor);
            textEditor.BringToFront();
            textEditor.Focus();
            textEditor.SelectionStart = textEditor.TextLength;
            Application.AddMessageFilter(this);
            Redraw();
        }

        private void PlaceTextEditor()
        {
            TextEntry box = textEditor;
            Size text = TextRenderer.MeasureText(box.Text, box.Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int minWidth = Math.Min(stage.Width, S(120));
            int minHeight = Math.Min(stage.Height, box.Font.Height * 2 + S(4));
            Point anchor = Point.Round(view.ToScreen(textOrigin));
            int x = Math.Max(stage.Left, Math.Min(anchor.X, stage.Right - minWidth));
            int y = Math.Max(stage.Top, Math.Min(anchor.Y, stage.Bottom - minHeight));
            box.SetBounds(x, y, Math.Min(stage.Right - x, Math.Max(minWidth, text.Width + S(12))),
                Math.Min(stage.Bottom - y, Math.Max(minHeight, text.Height + box.Font.Height + S(4))));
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
                if (m.Msg == 0x010D) Composing = true; // WM_IME_STARTCOMPOSITION
                if (m.Msg == 0x010E) Composing = false; // WM_IME_ENDCOMPOSITION
                base.WndProc(ref m);
            }

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (disposing) entryFont.Dispose();
            }
        }
    }
}
