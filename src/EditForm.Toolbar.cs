using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Wakudori
{
    internal sealed partial class EditForm
    {
        private const int ToolbarWidth96 = 719; // 右端の区切り(11)と最小化・最大化(30×2), 消しゴム(30)の分を含む

        private enum BarIcon { Select, Pen, Eraser, Rect, Ellipse, Triangle, Line, Arrow, Text, Width, Fill, Size, Copy, Save, Minimize, Maximize, Restore, Close, Swatch }

        private static readonly string[] ColorNames = { "クレイ", "赤", "黄", "緑", "青", "黒", "白" };
        private readonly ToolTip toolbarTips = new ToolTip();
        private readonly List<BarButton> toolButtons = new List<BarButton>();
        private readonly List<BarButton> swatches = new List<BarButton>();
        private readonly List<Rectangle> separators = new List<Rectangle>();
        private readonly List<int> separatorXs = new List<int>();
        private BarButton widthButton;
        private BarButton fillButton;
        private BarButton eraserButton;
        private BarButton sizeButton;
        private BarButton maximizeButton;
        private float toolbarScale;

        private void BuildToolbar()
        {
            // 狭い作業領域でも右端の操作と色が重ならないように, 必要なときだけ帯を詰める.
            toolbarScale = ToolbarScale();
            int x = 6;
            AddToolButton(ref x, BarIcon.Select, "選択", null);
            AddToolButton(ref x, BarIcon.Pen, "ペン", EditPartKind.Pen);
            // 消しゴム(H29)はペンの右. 部品の種類ではないので, 道具のボタンの一覧(toolButtons)には入れない.
            eraserButton = AddBarButton(BarIcon.Eraser, "消しゴム(選んでいるときにもう一度押すと大きさ)", x, 28, 28, SelectEraser);
            eraserButton.ShowsMenuMark = true;
            x += 30;
            AddToolButton(ref x, BarIcon.Rect, "四角", EditPartKind.Rect);
            AddToolButton(ref x, BarIcon.Ellipse, "丸", EditPartKind.Ellipse);
            AddToolButton(ref x, BarIcon.Triangle, "三角", EditPartKind.Triangle);
            AddToolButton(ref x, BarIcon.Line, "線", EditPartKind.Line);
            AddToolButton(ref x, BarIcon.Arrow, "矢印", EditPartKind.Arrow);
            AddToolButton(ref x, BarIcon.Text, "文字", EditPartKind.Text);
            AddSeparator(ref x);

            for (int i = 0; i < EditDefaults.Colors.Count; i++)
            {
                int index = i;
                BarButton button = AddBarButton(BarIcon.Swatch, ColorNames[index], x, 28, 28,
                    delegate { SelectColor(index); });
                button.Swatch = EditDefaults.Colors[index];
                swatches.Add(button);
                x += 28;
            }

            AddSeparator(ref x);
            widthButton = AddBarButton(BarIcon.Width, "太さ", x, 28, 28, ShowWidthOptions);
            fillButton = AddBarButton(BarIcon.Fill, "塗り", x + 30, 28, 28, ShowFillOptions);
            sizeButton = AddBarButton(BarIcon.Size, "文字のサイズ", x, 44, 24, ShowSizeOptions);
            // 右端は左から コピー, 保存, 区切り, 最小化, 最大化(元に戻す), 閉じる(右の余白6, 30ずつ).
            AddBarButton(BarIcon.Copy, "コピー(Ctrl+C)", -164, 28, 28, CopyEditedImage);
            AddBarButton(BarIcon.Save, "保存(Ctrl+S)", -134, 28, 28, SaveEditedImage);
            int rightX = -105;
            AddSeparator(ref rightX);
            AddBarButton(BarIcon.Minimize, "最小化", -94, 28, 28, delegate { WindowState = FormWindowState.Minimized; });
            maximizeButton = AddBarButton(BarIcon.Maximize, "最大化", -64, 28, 28, ToggleMaximize);
            AddBarButton(BarIcon.Close, "閉じる", -34, 28, 28, Close);
            UpdateToolbar();
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        // Win+↑やタイトルのダブルクリックでの切り替えにも付いていくよう, 窓の状態から絵と説明を決める.
        private void UpdateMaximizeButton()
        {
            if (maximizeButton == null) return;
            bool maximized = WindowState == FormWindowState.Maximized;
            string title = maximized ? "元に戻す" : "最大化";
            maximizeButton.Icon = maximized ? BarIcon.Restore : BarIcon.Maximize;
            maximizeButton.AccessibleName = title;
            toolbarTips.SetToolTip(maximizeButton, title);
        }

        private float ToolbarScale()
        {
            return Math.Min(UiScale, toolbar.Width / (float)ToolbarWidth96);
        }

        // 窓の大きさが変わったとき. ボタンは作り直さず, 位置と大きさだけ計算し直す(右端の3つは右端に付いていく).
        private void LayoutToolbar()
        {
            toolbarScale = ToolbarScale();
            foreach (Control control in Controls)
            {
                BarButton button = control as BarButton;
                if (button == null) continue;
                button.Bounds = BarBounds(button.BarX, button.BarWidth, button.BarHeight);
                button.SetScale(toolbarScale);
            }
            separators.Clear();
            foreach (int x in separatorXs) separators.Add(BarBounds(x + 4, 1, 22));
        }

        private Rectangle BarBounds(int x, int width, int height)
        {
            int anchor = x < 0 ? toolbar.Right : toolbar.Left;
            int left = anchor + (int)Math.Round(x * toolbarScale);
            int right = anchor + (int)Math.Round((x + width) * toolbarScale);
            int h = Math.Max(1, (int)Math.Round(height * toolbarScale));
            return new Rectangle(left, toolbar.Top + (toolbar.Height - h) / 2, Math.Max(1, right - left), h);
        }

        private void AddSeparator(ref int x)
        {
            separatorXs.Add(x);
            separators.Add(BarBounds(x + 4, 1, 22));
            x += 11;
        }

        private void AddToolButton(ref int x, BarIcon icon, string title, EditPartKind? kind)
        {
            BarButton button = AddBarButton(icon, title, x, 28, 28, delegate { SelectTool(kind); });
            button.Tag = kind;
            toolButtons.Add(button);
            x += 30;
        }

        private BarButton AddBarButton(BarIcon icon, string title, int x, int width, int height, Action action)
        {
            BarButton button = new BarButton(icon, toolbarScale)
            {
                Bounds = BarBounds(x, width, height),
                AccessibleName = title,
                BarX = x,
                BarWidth = width,
                BarHeight = height
            };
            if (action != null)
                button.MouseClick += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) action();
                };
            Controls.Add(button);
            toolbarTips.SetToolTip(button, title);
            return button;
        }

        private void UpdateToolbar()
        {
            foreach (BarButton button in toolButtons)
                button.Active = !eraser && (EditPartKind?)button.Tag == tool;
            eraserButton.Active = eraser;

            EditPart selected = doc.Selected;
            bool textMode = tool == EditPartKind.Text || (selected != null && selected.Kind == EditPartKind.Text);
            widthButton.Visible = fillButton.Visible = !textMode;
            sizeButton.Visible = textMode;
            if (textMode)
            {
                sizeButton.Text = (selected == null ? doc.Defaults.FontSize : selected.FontSize).ToString();
                sizeButton.AccessibleName = "文字のサイズ " + sizeButton.Text;
            }

            Color color = selected == null ? doc.Defaults.Color :
                selected.Color.IsEmpty ? selected.FillColor : selected.Color;
            foreach (BarButton button in swatches)
                button.Active = button.Swatch == color ||
                    (button.Swatch == EditDefaults.Colors[5] && color.ToArgb() == Color.Black.ToArgb());
        }

        private void DrawToolbar(Graphics g)
        {
            using (SolidBrush bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, toolbar);
            using (SolidBrush line = new SolidBrush(Theme.Border))
                foreach (Rectangle separator in separators) g.FillRectangle(line, separator);
        }

        private sealed class BarButton : Control
        {
            private BarIcon icon;
            private float scale;
            private Font sizeFont;
            private bool active;
            private bool hot;

            public Color Swatch { get; set; }
            // 選んでいる間, 右下に小さな三角を出す(もう一度押すと選択肢が出る印. 消しゴムの大きさ. H31)
            public bool ShowsMenuMark { get; set; }

            public BarIcon Icon
            {
                get { return icon; }
                set
                {
                    if (icon == value) return;
                    icon = value;
                    Invalidate();
                }
            }

            // 96 DPIで帯の左端(負なら右端)から数えた位置と大きさ. 帯の大きさが変わったときの置き直しに使う.
            public int BarX { get; set; }
            public int BarWidth { get; set; }
            public int BarHeight { get; set; }

            public void SetScale(float value)
            {
                if (scale == value) return;
                scale = value;
                if (sizeFont != null)
                {
                    sizeFont.Dispose();
                    sizeFont = Theme.Body(12 * scale);
                }
                Invalidate();
            }

            public bool Active
            {
                get { return active; }
                set
                {
                    if (active == value) return;
                    active = value;
                    Invalidate();
                }
            }

            public BarButton(BarIcon icon, float scale)
            {
                this.icon = icon;
                this.scale = scale;
                if (icon == BarIcon.Size) sizeFont = Theme.Body(12 * scale);
                BackColor = Theme.Bg;
                Cursor = Cursors.Default;
                TabStop = false;
                SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false);
                SetStyle(ControlStyles.StandardClick, true);
                DoubleBuffered = true;
                AccessibleRole = AccessibleRole.PushButton;
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                hot = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                hot = false;
                Invalidate();
            }

            protected override void OnTextChanged(EventArgs e)
            {
                base.OnTextChanged(e);
                Invalidate();
            }

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (disposing && sizeFont != null) sizeFont.Dispose();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (icon == BarIcon.Swatch)
                {
                    DrawSwatch(g);
                    return;
                }
                if (icon == BarIcon.Size)
                {
                    DrawSize(g);
                    return;
                }

                // 右上のコピー, 保存, 最小化, 最大化, 閉じるだけ, カーソルが乗っている間に地を描く.
                bool close = icon == BarIcon.Close;
                if (hot && (icon == BarIcon.Copy || icon == BarIcon.Save || icon == BarIcon.Minimize ||
                    icon == BarIcon.Maximize || icon == BarIcon.Restore || close))
                    using (GraphicsPath bg = Theme.RoundedRect(ClientRectangle, 6 * scale))
                    using (SolidBrush hotBrush = new SolidBrush(close ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Theme.BgMuted))
                        g.FillPath(hotBrush, bg);

                if (Active)
                    using (GraphicsPath bg = Theme.RoundedRect(ClientRectangle, 6 * scale))
                    using (SolidBrush muted = new SolidBrush(Theme.BgMuted))
                    using (SolidBrush accent = new SolidBrush(Theme.Accent))
                    {
                        g.FillPath(muted, bg);
                        GraphicsState clip = g.Save();
                        g.SetClip(bg, CombineMode.Intersect);
                        g.FillRectangle(accent, 0, Height - 2 * scale, Width, 2 * scale);
                        g.Restore(clip);
                    }

                GraphicsState state = g.Save();
                g.TranslateTransform((Width - 16 * scale) / 2, (Height - 16 * scale) / 2);
                g.ScaleTransform(scale, scale);
                DrawIcon(g, icon, hot && close ? Color.White : Theme.Text);
                g.Restore(state);

                if (Active && ShowsMenuMark)
                    using (SolidBrush mark = new SolidBrush(Theme.TextTertiary))
                    {
                        float r = Width - 2 * scale, b = Height - 4 * scale;
                        g.FillPolygon(mark, new[] { new PointF(r - 6 * scale, b - 3 * scale), new PointF(r, b - 3 * scale), new PointF(r - 3 * scale, b) });
                    }
            }

            private void DrawSize(Graphics g)
            {
                using (GraphicsPath path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 5 * scale))
                using (SolidBrush surface = new SolidBrush(Theme.Surface))
                using (Pen border = new Pen(Theme.Border))
                {
                    g.FillPath(surface, path);
                    g.DrawPath(border, path);
                }
                int padding = (int)Math.Round(5 * scale);
                Rectangle label = Rectangle.Inflate(ClientRectangle, -padding, 0);
                TextRenderer.DrawText(g, Text, sizeFont, label, Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, "▾", sizeFont, label, Theme.Text,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            private void DrawSwatch(Graphics g)
            {
                float d = 18 * scale;
                RectangleF circle = new RectangleF((Width - d) / 2, (Height - d) / 2, d, d);
                GraphicsState state = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (SolidBrush color = new SolidBrush(Swatch)) g.FillEllipse(color, circle);
                // 灰色の輪は白の丸だけに付ける.
                if (Swatch.ToArgb() == Color.White.ToArgb())
                    using (Pen border = new Pen(Theme.Border, scale))
                        g.DrawEllipse(border, RectangleF.Inflate(circle, -scale / 2, -scale / 2));

                // 選んでいる色は, 丸から4px離した直径26の1pxの輪で示す.
                if (Active)
                    using (Pen ring = new Pen(Theme.Text, scale))
                        g.DrawEllipse(ring, RectangleF.Inflate(circle, 4 * scale, 4 * scale));
                g.Restore(state);
            }
        }

        // モックの16×16のSVGと同じ座標でアイコンを描く.
        private static void DrawIcon(Graphics g, BarIcon icon, Color color)
        {
            using (GraphicsPath path = new GraphicsPath())
            using (SolidBrush ink = new SolidBrush(color))
            using (Pen pen = new Pen(color, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (icon)
                {
                    case BarIcon.Select:
                        path.AddPolygon(new[]
                        {
                            new PointF(4, 2), new PointF(4, 13), new PointF(7, 10), new PointF(9.5f, 14.5f),
                            new PointF(11, 13.8f), new PointF(8.6f, 9.4f), new PointF(12.5f, 9.4f)
                        });
                        g.FillPath(ink, path);
                        return;
                    case BarIcon.Pen:
                        path.AddPolygon(new[] { new Point(3, 13), new Point(4, 10), new Point(11, 3), new Point(13, 5), new Point(6, 12) });
                        break;
                    case BarIcon.Eraser:
                        // 斜めに置いた消しゴムと, その下の線. ゴムの側は区切りの線で分ける.
                        path.AddPolygon(new[] { new PointF(6.2f, 13.5f), new PointF(2.4f, 9.7f), new PointF(8.9f, 3.2f), new PointF(12.7f, 7f) });
                        path.StartFigure();
                        path.AddLine(5.3f, 6.8f, 9.1f, 10.6f);
                        path.StartFigure();
                        path.AddLine(6.2f, 13.5f, 13.5f, 13.5f);
                        break;
                    case BarIcon.Rect:
                        path.AddRectangle(new RectangleF(2.5f, 3.5f, 11, 9));
                        break;
                    case BarIcon.Ellipse:
                        path.AddEllipse(2.5f, 3.5f, 11, 9);
                        break;
                    case BarIcon.Triangle:
                        path.AddPolygon(new[] { new PointF(8, 3), new PointF(13.5f, 13), new PointF(2.5f, 13) });
                        break;
                    case BarIcon.Line:
                        path.AddLine(3, 13, 13, 3);
                        break;
                    case BarIcon.Arrow:
                        path.AddLine(3, 13, 13, 3);
                        path.StartFigure();
                        path.AddLines(new[] { new Point(7, 3), new Point(13, 3), new Point(13, 9) });
                        break;
                    case BarIcon.Text:
                        path.AddPolygon(new[]
                        {
                            new PointF(3.5f, 13), new PointF(6.8f, 4), new PointF(9.2f, 4), new PointF(12.5f, 13),
                            new PointF(10.4f, 13), new PointF(9.7f, 11), new PointF(6.3f, 11), new PointF(5.6f, 13)
                        });
                        path.AddPolygon(new[] { new PointF(8, 6), new PointF(9.1f, 9.3f), new PointF(6.9f, 9.3f) });
                        g.FillPath(ink, path);
                        return;
                    case BarIcon.Width:
                        float[] heights = { 4, 8, 12.5f };
                        for (int i = 0; i < heights.Length; i++)
                        {
                            path.Reset();
                            path.AddLine(2, heights[i], 14, heights[i]);
                            pen.Width = i + 1;
                            g.DrawPath(pen, path);
                        }
                        return;
                    case BarIcon.Fill:
                        using (GraphicsPath rect = Theme.RoundedRect(new RectangleF(3, 3, 10, 10), 1.5f))
                        using (SolidBrush fill = new SolidBrush(Color.FromArgb(89, Theme.Text)))
                        {
                            g.FillPath(fill, rect);
                            g.DrawPath(pen, rect);
                        }
                        return;
                    case BarIcon.Copy:
                        using (GraphicsPath rect = Theme.RoundedRect(new RectangleF(5.5f, 5.5f, 8, 8.5f), 1))
                            g.DrawPath(pen, rect);
                        path.AddLine(3, 10.5f, 3, 3);
                        path.AddArc(3, 2, 2, 2, 180, 90);
                        path.AddLine(4, 2, 10.5f, 2);
                        break;
                    case BarIcon.Save:
                        path.AddLine(8, 2, 8, 10);
                        path.StartFigure();
                        path.AddLines(new[] { new PointF(4.5f, 6.5f), new PointF(8, 10), new PointF(11.5f, 6.5f) });
                        path.StartFigure();
                        path.AddLine(3, 13.5f, 13, 13.5f);
                        break;
                    case BarIcon.Minimize:
                        path.AddLine(3.5f, 8.5f, 12.5f, 8.5f);
                        break;
                    case BarIcon.Maximize:
                        using (GraphicsPath rect = Theme.RoundedRect(new RectangleF(3.5f, 3.5f, 9, 9), 1))
                            g.DrawPath(pen, rect);
                        return;
                    case BarIcon.Restore:
                        using (GraphicsPath rect = Theme.RoundedRect(new RectangleF(3.5f, 5.5f, 7, 7), 1))
                            g.DrawPath(pen, rect);
                        // 後ろの窓: 前の窓の右上にのぞく鉤形(丸み1).
                        path.AddLine(5.5f, 5.5f, 5.5f, 4.5f);
                        path.AddArc(5.5f, 3.5f, 2, 2, 180, 90);
                        path.AddLine(6.5f, 3.5f, 11.5f, 3.5f);
                        path.AddArc(10.5f, 3.5f, 2, 2, 270, 90);
                        path.AddLine(12.5f, 4.5f, 12.5f, 9.5f);
                        path.AddArc(10.5f, 8.5f, 2, 2, 0, 90);
                        path.AddLine(11.5f, 10.5f, 10.5f, 10.5f);
                        break;
                    case BarIcon.Close:
                        path.AddLine(4, 4, 12, 12);
                        path.StartFigure();
                        path.AddLine(12, 4, 4, 12);
                        break;
                }
                g.DrawPath(pen, path);
            }
        }
    }
}
