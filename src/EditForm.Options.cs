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

        private void ShowWidthOptions()
        {
            float current = doc.Selected == null ? doc.Defaults.StrokeWidth : doc.Selected.StrokeWidth;
            List<OptionButton> choices = new List<OptionButton>();
            foreach (int option in doc.Defaults.StrokeWidths)
            {
                int width = option;
                choices.Add(new OptionButton(new Size(S(32), S(24)), width.ToString(), width == current,
                    delegate(Graphics g, Rectangle r)
                    {
                        using (Pen pen = new Pen(Theme.Text, width))
                            g.DrawLine(pen, S(6), r.Height / 2f, r.Right - S(6), r.Height / 2f);
                    }, delegate { doc.SetStrokeWidth(width); Redraw(); }));
            }
            ShowOptions(widthButton, choices, false);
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

        private void ShowFillOptions()
        {
            Color current = doc.Selected == null ? doc.Defaults.FillColor : doc.Selected.FillColor;
            List<OptionButton> choices = new List<OptionButton>();
            choices.Add(FillOption("なし", Color.Empty, current));
            for (int i = 0; i < EditDefaults.Colors.Count; i++)
                choices.Add(FillOption(ColorNames[i], EditDefaults.Colors[i], current));
            ShowOptions(fillButton, choices, false);
        }

        private OptionButton FillOption(string label, Color color, Color current)
        {
            return new OptionButton(new Size(S(26), S(26)), label, color.ToArgb() == current.ToArgb(),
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

        private void ShowSizeOptions()
        {
            float current = doc.Selected == null ? doc.Defaults.FontSize : doc.Selected.FontSize;
            List<OptionButton> choices = new List<OptionButton>();
            foreach (int option in doc.Defaults.FontSizes)
            {
                int size = option;
                string label = size.ToString();
                choices.Add(new OptionButton(new Size(S(46), S(24)), label, size == current,
                    delegate(Graphics g, Rectangle r)
                    {
                        using (Font font = Theme.Body(S(12)))
                            TextRenderer.DrawText(g, label, font, r, Theme.Text,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }, delegate
                    {
                        EditPart part = doc.Selected;
                        if (part != null && part.FontSize != size)
                        {
                            SizeF bounds = MeasureText(part.Text, size);
                            doc.SetFontSize(size);
                            part.SetTextSize(bounds);
                        }
                        else doc.SetFontSize(size);
                        Redraw();
                    }));
            }
            ShowOptions(sizeButton, choices, true);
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
