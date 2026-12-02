using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Wakudori
{
    // 撮影キー(H11)を登録する画面(H20). 起動キーの登録(HotkeyForm)と同じ形で, 使うキーを押してもらい, Enterか「登録」で決める.
    // 使えないキーを押したら, 何に使っているかを書き, 使えないキーの一覧の中でそのキーを赤くする.
    internal sealed class CaptureKeyForm : ThemedForm
    {
        private const string DefaultMessage = "例: Q, Z, 無変換, F2. Enterとは別に, もう1つ撮るキーを決めます.";

        private readonly string launchHotkey;
        private readonly KeycapView keys;
        private readonly Label messageLabel;
        private readonly ReservedKeysView reserved;
        private readonly ThemedButton okButton;
        private int candidate;

        // current: 今の撮影キー. launchHotkey: 起動キー(修飾キーなしなら, それも使えないキーにする)
        public CaptureKeyForm(int current, string launchHotkey)
        {
            this.launchHotkey = launchHotkey;
            Text = "Wakudori - 撮影キーの登録";
            KeyPreview = true;

            float scale = UiScale;
            int pad = S(32);
            int width = S(480);
            int inner = width - pad * 2;

            Label app = AddText("Wakudori", Theme.Body(S(14)), Theme.TextTertiary, pad, pad - S(4), inner);
            ThemedButton close = new ThemedButton("×", ButtonKind.Ghost, Theme.Body(S(18)), scale);
            close.AccessibleName = "閉じる";
            close.Size = new Size(S(36), S(36));
            close.Location = new Point(width - S(16) - close.Width, S(16));
            close.Click += delegate { Cancel(); };
            Controls.Add(close);

            int y = app.Bottom + S(8);
            Label h = AddText("撮影キーを変える", Theme.Heading(S(24)), Theme.Text, pad - S(2), y, inner);
            y = h.Bottom + S(12);
            Label body = AddText("選択画面で撮るのに使うキーを押してください. 書き込みの画面では, 同じキーで完了します.",
                Theme.Body(S(15)), Theme.TextSecondary, pad, y, inner);
            y = body.Bottom + S(24);

            keys = new KeycapView(scale);
            keys.Bounds = new Rectangle(pad, y, inner, S(112));
            Controls.Add(keys);
            EnableDrag(keys);
            y = keys.Bottom + S(12);

            messageLabel = AddText(DefaultMessage, Theme.Body(S(14)), Theme.TextTertiary, pad, y, inner);
            messageLabel.AutoSize = false;
            messageLabel.Size = new Size(inner, S(44)); // 2行まで. 文の長さで画面の高さが変わらないようにする
            y = messageLabel.Bottom + S(4);

            List<string> names = new List<string>(HotkeyText.ReservedCaptureKeys);
            HotkeySpec launch;
            if (launchHotkey != null && HotkeyText.TryParse(launchHotkey, out launch) && launch.Modifiers == HotkeyModifiers.None)
                names.Add(HotkeyText.Format(launch) + "(起動キー)");
            reserved = new ReservedKeysView(scale, names.ToArray());
            reserved.Location = new Point(pad, y);
            reserved.Width = inner;
            reserved.Height = reserved.HeightFor(inner);
            Controls.Add(reserved);
            EnableDrag(reserved);
            y = reserved.Bottom + S(20);

            okButton = new ThemedButton("登録", ButtonKind.Accent, Theme.BodyStrong(S(15)), scale);
            okButton.Location = new Point(width - pad - okButton.Width, y);
            okButton.Enabled = false;
            okButton.Click += delegate { Confirm(); };
            Controls.Add(okButton);

            ThemedButton cancel = new ThemedButton("やめる", ButtonKind.Secondary, Theme.BodyStrong(S(15)), scale);
            cancel.Location = new Point(okButton.Left - S(8) - cancel.Width, y);
            cancel.Click += delegate { Cancel(); };
            Controls.Add(cancel);

            Label cur = AddText("今のキー: " + KeyLabel(current), Theme.Body(S(14)), Theme.TextTertiary, pad, y, cancel.Left - pad - S(8));
            cur.Top = y + (okButton.Height - cur.Height) / 2;

            ClientSize = new Size(width, okButton.Bottom + pad);
        }

        // 登録した撮影キー(仮想キーコード). OKで閉じたときだけ意味がある
        public int Result { get { return candidate; } }

        // 画面に出すキーの名前. 記号のキーは, 今のキーボードの配列での文字にする(Oem1ではなく「:」など)
        public static string KeyLabel(int vk)
        {
            if (vk == 0x1C) return "変換";
            if (vk == 0x1D) return "無変換";
            string name = HotkeyText.KeyName(vk) ?? "?";
            if (name.StartsWith("Oem", StringComparison.Ordinal))
            {
                uint ch = NativeMethods.MapVirtualKey((uint)vk, NativeMethods.MAPVK_VK_TO_CHAR) & 0x7FFFFFFF;
                if (ch > 0x20) return ((char)ch).ToString();
            }
            return name;
        }

        // キーはここですべて受け取る(Tab, 矢印キーなども).
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (msg.Msg == NativeMethods.WM_KEYDOWN || msg.Msg == NativeMethods.WM_SYSKEYDOWN)
            {
                OnKeyPressed(keyData & Keys.KeyCode, keyData & Keys.Modifiers);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // PrintScreenはKeyDownが来ないので, KeyUpで受ける(使えないキーだと知らせるため).
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.PrintScreen)
            {
                OnKeyPressed(Keys.PrintScreen, e.Modifiers);
                e.Handled = true;
                return;
            }
            base.OnKeyUp(e);
        }

        // Altを離したときなどにウィンドウのメニューへ移らないようにする.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0112 && (m.WParam.ToInt64() & 0xFFF0) == 0xF100) return; // WM_SYSCOMMAND, SC_KEYMENU
            base.WndProc(ref m);
        }

        private void OnKeyPressed(Keys key, Keys modifierKeys)
        {
            int vk = (int)key;
            if (HotkeyText.IsModifierKey(vk)) return; // 修飾キーだけでは決めない

            bool mods = modifierKeys != Keys.None || NativeMethods.GetKeyState(NativeMethods.VK_LWIN) < 0 || NativeMethods.GetKeyState(NativeMethods.VK_RWIN) < 0;
            if (!mods && key == Keys.Escape)
            {
                Cancel();
                return;
            }
            if (!mods && key == Keys.Enter)
            {
                Confirm();
                return;
            }

            string label = KeyLabel(vk);
            string reason;
            if (mods)
            {
                List<string> parts = new List<string>();
                if ((modifierKeys & Keys.Control) != 0) parts.Add("Ctrl");
                if ((modifierKeys & Keys.Alt) != 0) parts.Add("Alt");
                if ((modifierKeys & Keys.Shift) != 0) parts.Add("Shift");
                if (parts.Count == 0) parts.Add("Win");
                parts.Add(label);
                keys.SetKeys(parts.ToArray(), false);
                reason = "撮影キーには, Shift, Ctrl, Altを付けずにキーを1つだけ押してください.";
                reserved.Highlight(null);
            }
            else
            {
                keys.SetKeys(new[] { label }, false);
                reason = HotkeyText.CaptureKeyProblem(vk, launchHotkey);
                string group = HotkeyText.ReservedCaptureGroup(vk);
                if (group == null && reason != null && reason.EndsWith("は起動キーに使っています.", StringComparison.Ordinal))
                    group = reserved.Names[reserved.Names.Length - 1];
                reserved.Highlight(group);
            }

            if (reason != null)
            {
                candidate = 0;
                okButton.Enabled = false;
                ShowMessage(reason + " ほかのキーを押してください.", true);
                return;
            }
            candidate = vk;
            keys.SetKeys(new[] { label }, true);
            okButton.Enabled = true;
            ShowMessage("Enterか「登録」で登録します.", false);
        }

        private void Confirm()
        {
            if (candidate == 0)
            {
                ShowMessage("先に, 使うキーを押してください.", true);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Cancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void ShowMessage(string text, bool error)
        {
            messageLabel.Text = text;
            messageLabel.ForeColor = error ? Theme.Danger : Theme.TextTertiary;
        }
    }

    // 撮影キーに使えないキーの一覧. 「使えないキー:」に続けて小さな札を並べ, 押したキーの札を赤くする.
    internal sealed class ReservedKeysView : Control
    {
        private const string Lead = "使えないキー:";
        private readonly float scale;
        private readonly Font font;
        private readonly string[] names;
        private string hit;

        public ReservedKeysView(float scale, string[] names)
        {
            this.scale = scale;
            this.names = names;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            font = Theme.Body(S(12));
            AccessibleName = Lead + " " + string.Join(", ", names);
        }

        public string[] Names { get { return names; } }

        public void Highlight(string name)
        {
            if (hit == name) return;
            hit = name;
            Invalidate();
        }

        private int S(float v)
        {
            return (int)Math.Round(v * scale);
        }

        // 幅widthに並べたときの高さ
        public int HeightFor(int width)
        {
            return Arrange(width, null);
        }

        // 札を並べる. gがnullなら位置だけ数える. 戻り値は全体の高さ
        private int Arrange(int width, Graphics g)
        {
            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int chipH = S(20), gapX = S(6), gapY = S(4), padX = S(7);
            Size lead = TextRenderer.MeasureText(Lead, font, Size.Empty, flags);
            if (g != null)
                TextRenderer.DrawText(g, Lead, font, new Rectangle(0, 0, lead.Width + S(2), chipH), Theme.TextTertiary, Parent != null ? Parent.BackColor : Theme.Bg,
                    flags | TextFormatFlags.VerticalCenter);
            int x = lead.Width + gapX, y = 0;
            foreach (string name in names)
            {
                int w = TextRenderer.MeasureText(name, font, Size.Empty, flags).Width + padX * 2;
                if (x + w > width && x > lead.Width + gapX)
                {
                    x = lead.Width + gapX;
                    y += chipH + gapY;
                }
                if (g != null)
                {
                    bool on = name == hit;
                    Color fill = on ? Theme.Danger : Theme.BgSubtle;
                    RectangleF rc = new RectangleF(x + 0.5f, y + 0.5f, w - 1, chipH - 1);
                    using (GraphicsPath path = Theme.RoundedRect(rc, 4 * scale))
                    using (SolidBrush b = new SolidBrush(fill))
                    using (Pen p = new Pen(on ? Theme.Danger : Theme.Border))
                    {
                        g.FillPath(b, path);
                        g.DrawPath(p, path);
                    }
                    TextRenderer.DrawText(g, name, font, new Rectangle(x, y, w, chipH), on ? Color.White : Theme.TextSecondary, fill,
                        flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                x += w + gapX;
            }
            return y + chipH + 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Arrange(Width, e.Graphics);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) font.Dispose();
            base.Dispose(disposing);
        }
    }
}
