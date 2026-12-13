using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Wakudori
{
    internal sealed partial class EditForm
    {
        private ToolStripDropDown optionsPopup;

        // 道具の設定(H32): 選んでいる道具か, 選んでいる部品の種類の道具のボタンをもう一度押すと出る.
        // 部品を選んでいればその部品に当て, なければその道具で次に置く部品に当てる.
        private void ShowToolOptions(EditPartKind kind, BarButton anchor)
        {
            EditPart target = OptionsTargetsSelection(kind) ? doc.Selected : null;
            List<OptionRow> rows = new List<OptionRow>();
            ToolStripDropDown[] popupRef = new ToolStripDropDown[1];
            if (kind == EditPartKind.Text) rows.Add(new OptionRow("サイズ", SizeChoices(target, popupRef)));
            else
            {
                rows.Add(new OptionRow("太さ", WidthChoices(kind, target)));
                if (IsShapeTool(kind)) rows.Add(new OptionRow("塗り", FillChoices(target)));
            }
            popupRef[0] = ShowOptionRows(anchor, rows);
            // 文字のサイズの入力欄は, 開いたらすぐ打てるようにする
            foreach (ToolStripItem item in popupRef[0].Items)
            {
                ToolStripControlHost host = item as ToolStripControlHost;
                if (host == null) continue;
                host.Control.Focus();
                ((NumericUpDown)host.Control).Select(0, host.Control.Text.Length);
            }
        }

        // 太さは今の色の, その太さの短い横線で見せる(H32. モックのB)
        private List<ToolStripItem> WidthChoices(EditPartKind kind, EditPart target)
        {
            float current = target != null ? target.StrokeWidth : doc.Defaults.StrokeWidthOf(kind);
            Color color = target != null ? (target.Color.IsEmpty ? Theme.Text : target.Color) : doc.Defaults.Color;
            List<ToolStripItem> choices = new List<ToolStripItem>();
            foreach (int option in doc.Defaults.StrokeWidths)
            {
                int width = option;
                choices.Add(new OptionButton(new Size(S(32), S(28)), "太さ " + width, width == current,
                    delegate(Graphics g, Rectangle r)
                    {
                        float y = r.Height / 2f, left = S(6), right = r.Width - S(6);
                        // 白は地に溶けるので, 灰色の縁を付ける
                        if (color.ToArgb() == Color.White.ToArgb())
                            using (Pen edge = new Pen(Theme.Border, width + 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                g.DrawLine(edge, left, y, right, y);
                        using (Pen pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawLine(pen, left, y, right, y);
                    }, delegate { doc.SetStrokeWidth(kind, width); Redraw(); }));
            }
            return choices;
        }

        // 消しゴムの大きさ(H31). 選択肢はカーソルと同じ輪で見せる(輪の大きさで違いが分かる)
        private void ShowEraserSizes()
        {
            string[] names = { "小", "中", "大" };
            List<OptionButton> choices = new List<OptionButton>();
            for (int i = 0; i < EraserRadii96.Length; i++)
            {
                int index = i;
                choices.Add(new OptionButton(new Size(S(34), S(34)), "消しゴム " + names[i], i == eraserSize,
                    delegate(Graphics g, Rectangle r) { DrawEraserChoice(g, r, index); },
                    delegate { eraserSize = index; Redraw(); }));
            }
            ShowOptions(eraserButton, choices, false);
        }

        private void DrawEraserChoice(Graphics g, Rectangle r, int index)
        {
            float d = new[] { 8f, 16f, 28f }[index] * UiScale; // 大は選択肢の枠に収まるよう縮める
            RectangleF circle = new RectangleF((r.Width - d) / 2f, (r.Height - d) / 2f, d, d);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(26, Theme.Text)))
            using (Pen ink = new Pen(Theme.Text, 1.2f * UiScale))
            {
                g.FillEllipse(veil, circle);
                g.DrawEllipse(ink, circle);
            }
        }

        private List<ToolStripItem> FillChoices(EditPart target)
        {
            Color current = target != null ? target.FillColor : doc.Defaults.FillColor;
            List<ToolStripItem> choices = new List<ToolStripItem>();
            choices.Add(FillOption("なし", Color.Empty, current));
            for (int i = 0; i < EditDefaults.Colors.Count; i++)
                choices.Add(FillOption(ColorNames[i], EditDefaults.Colors[i], current));
            return choices;
        }

        private OptionButton FillOption(string label, Color color, Color current)
        {
            return new OptionButton(new Size(S(26), S(28)), "塗り " + label, color.ToArgb() == current.ToArgb(),
                delegate(Graphics g, Rectangle r)
                {
                    int d = S(18);
                    RectangleF circle = new RectangleF((r.Width - d) / 2f, (r.Height - d) / 2f, d, d);
                    using (SolidBrush brush = new SolidBrush(color.IsEmpty ? Theme.Surface : color))
                        g.FillEllipse(brush, circle);
                    using (Pen border = new Pen(Theme.Border)) g.DrawEllipse(border, circle);
                    if (color.IsEmpty)
                        using (Pen slash = new Pen(Theme.Danger, S(2)))
                            g.DrawLine(slash, circle.Left + S(3), circle.Bottom - S(3),
                                circle.Right - S(3), circle.Top + S(3));
                }, delegate { doc.SetFillColor(color); Redraw(); });
        }

        // 文字のサイズは数字の入力欄と, 2ずつ上げ下げする▲▼(H32. モックのC). ▲▼はすぐ当て, 打った数字はEnterで当てる
        private List<ToolStripItem> SizeChoices(EditPart target, ToolStripDropDown[] popupRef)
        {
            float current = target != null ? target.FontSize : doc.Defaults.FontSize;
            FontSizeBox box = new FontSizeBox(Theme.Body(S(12)))
            {
                Width = S(72),
                Value = Math.Max(EditDefaults.MinFontSize, Math.Min(EditDefaults.MaxFontSize, (decimal)Math.Round(current)))
            };
            box.ValueChanged += delegate { SetTextSize((float)box.Value); };
            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Escape) return;
                e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.Enter)
                {
                    decimal confirm = box.Value; // 打った数字を確かめさせる(範囲の外なら元の数に戻る)
                }
                if (popupRef[0] != null) popupRef[0].Close();
            };
            ToolStripControlHost host = new ToolStripControlHost(box)
            {
                AutoSize = false,
                Margin = new Padding(0, S(2), 0, S(2)),
                Size = new Size(box.Width, Math.Max(box.Height, S(28)))
            };
            return new List<ToolStripItem> { host };
        }

        // 範囲の外や数字でない入力は, 決めずに元の数に戻す(NumericUpDownは範囲の外を端に寄せるため)
        private sealed class FontSizeBox : NumericUpDown
        {
            private readonly Font font;

            public FontSizeBox(Font font)
            {
                this.font = font;
                Font = font;
                Minimum = EditDefaults.MinFontSize;
                Maximum = EditDefaults.MaxFontSize;
                Increment = 2;
                DecimalPlaces = 0;
                BorderStyle = BorderStyle.FixedSingle;
            }

            protected override void ValidateEditText()
            {
                float size;
                if (EditDefaults.TryParseFontSize(Text, out size)) base.ValidateEditText();
                else UpdateEditText();
            }

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (disposing) font.Dispose();
            }
        }

        // 選んだ文字があればその大きさを変え(囲む四角も測り直す), なければ次に置く文字の大きさを変える
        private void SetTextSize(float size)
        {
            EditPart part = doc.Selected;
            if (part != null && part.Kind == EditPartKind.Text && part.FontSize != size)
            {
                SizeF bounds = MeasureText(part.Text, size);
                doc.SetFontSize(size);
                part.SetTextSize(bounds);
            }
            else doc.SetFontSize(size);
            Redraw();
        }

        private sealed class OptionRow
        {
            public readonly string Label;
            public readonly List<ToolStripItem> Items;

            public OptionRow(string label, List<ToolStripItem> items)
            {
                Label = label;
                Items = items;
            }
        }

        // 行ごとに見出しと選択肢を並べる(太さと塗りなど)
        private ToolStripDropDown ShowOptionRows(BarButton anchor, List<OptionRow> rows)
        {
            if (optionsPopup != null) optionsPopup.Dispose();
            int padding = S(6), labelWidth = S(36), width = 0, height = 0;
            List<int> rowHeights = new List<int>();
            foreach (OptionRow row in rows)
            {
                int w = 0, h = 0;
                foreach (ToolStripItem item in row.Items)
                {
                    w += item.Width;
                    h = Math.Max(h, item.Height);
                }
                width = Math.Max(width, w);
                height += h;
                rowHeights.Add(h);
            }
            Size size = new Size(labelWidth + width + 2 * padding + 1, height + 2 * padding + 1);
            optionsPopup = new ToolStripDropDown
            {
                AutoSize = false,
                Padding = new Padding(padding),
                Size = size,
                LayoutStyle = ToolStripLayoutStyle.Flow,
                Renderer = new OptionsRenderer(S(8))
            };
            FlowLayoutSettings layout = (FlowLayoutSettings)optionsPopup.LayoutSettings;
            layout.FlowDirection = FlowDirection.LeftToRight;
            layout.WrapContents = true;
            ToolStripDropDown popup = optionsPopup;
            for (int i = 0; i < rows.Count; i++)
            {
                popup.Items.Add(new OptionLabel(rows[i].Label, new Size(labelWidth, rowHeights[i]), S(11)));
                ToolStripItem last = null;
                foreach (ToolStripItem choice in rows[i].Items)
                {
                    if (choice is OptionButton) choice.Click += delegate { popup.Close(ToolStripDropDownCloseReason.ItemClicked); };
                    popup.Items.Add(choice);
                    last = choice;
                }
                if (last != null) layout.SetFlowBreak(last, true);
            }
            using (GraphicsPath path = Theme.RoundedRect(new Rectangle(Point.Empty, size), S(8)))
                popup.Region = new Region(path);
            popup.Show(anchor, new Point(0, anchor.Height), ToolStripDropDownDirection.BelowRight);
            return popup;
        }

        // 行の見出し(押せない)
        private sealed class OptionLabel : ToolStripItem
        {
            private readonly float fontSize;

            public OptionLabel(string text, Size size, float fontSize)
                : base(text, null, null)
            {
                this.fontSize = fontSize;
                AutoSize = false;
                Margin = Padding.Empty;
                Size = size;
                Enabled = false;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                using (Font font = Theme.Body(fontSize))
                    TextRenderer.DrawText(e.Graphics, Text, font, new Rectangle(Point.Empty, Size), Theme.TextTertiary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private void ShowOptions(BarButton anchor, List<OptionButton> choices, bool vertical)
        {
            if (optionsPopup != null) optionsPopup.Dispose();
            Size item = choices[0].Size;
            int padding = S(6);
            Size size = new Size((vertical ? item.Width : item.Width * choices.Count) + 2 * padding + 1,
                (vertical ? item.Height * choices.Count : item.Height) + 2 * padding + 1);
            optionsPopup = new ToolStripDropDown
            {
                AutoSize = false,
                Padding = new Padding(padding),
                Size = size,
                LayoutStyle = ToolStripLayoutStyle.Flow,
                Renderer = new OptionsRenderer(S(8))
            };
            FlowLayoutSettings layout = (FlowLayoutSettings)optionsPopup.LayoutSettings;
            layout.FlowDirection = vertical ? FlowDirection.TopDown : FlowDirection.LeftToRight;
            layout.WrapContents = false;
            ToolStripDropDown popup = optionsPopup;
            foreach (OptionButton choice in choices)
            {
                choice.Click += delegate { popup.Close(ToolStripDropDownCloseReason.ItemClicked); };
                popup.Items.Add(choice);
            }
            using (GraphicsPath path = Theme.RoundedRect(new Rectangle(Point.Empty, size), S(8)))
                popup.Region = new Region(path);
            popup.Show(anchor, new Point(0, anchor.Height), ToolStripDropDownDirection.BelowRight);
        }

        private sealed class OptionButton : ToolStripButton
        {
            private readonly Action<Graphics, Rectangle> draw;
            private readonly bool current;

            public OptionButton(Size size, string label, bool current, Action<Graphics, Rectangle> draw, Action choose)
                : base(label)
            {
                this.draw = draw;
                this.current = current;
                AutoSize = false;
                Margin = Padding.Empty;
                Size = size;
                Click += delegate { choose(); };
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Rectangle r = new Rectangle(Point.Empty, Size);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (Selected || current)
                    using (SolidBrush bg = new SolidBrush(Theme.BgMuted)) e.Graphics.FillRectangle(bg, r);
                draw(e.Graphics, r);
            }
        }

        private sealed class OptionsRenderer : ToolStripRenderer
        {
            private readonly int radius;

            public OptionsRenderer(int radius)
            {
                this.radius = radius;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (SolidBrush bg = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(bg, e.ToolStrip.ClientRectangle);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                Rectangle r = e.ToolStrip.ClientRectangle;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, r.Width - 1, r.Height - 1), radius))
                using (Pen border = new Pen(Theme.Border))
                    e.Graphics.DrawPath(border, path);
            }
        }
    }
}
