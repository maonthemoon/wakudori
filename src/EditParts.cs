using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;

namespace Wakudori
{
    internal enum EditPartKind { Pen, Rect, Ellipse, Triangle, Line, Arrow, Text }

    [Flags]
    internal enum EditHandle
    {
        None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8,
        TopLeft = Top | Left, TopRight = Top | Right,
        BottomLeft = Bottom | Left, BottomRight = Bottom | Right,
        Start = 16, End = 32
    }

    internal struct EditHandlePoint
    {
        public readonly EditHandle Handle;
        public readonly PointF Position;

        public EditHandlePoint(EditHandle handle, float x, float y)
            : this(handle, new PointF(x, y)) { }

        public EditHandlePoint(EditHandle handle, PointF position)
        {
            Handle = handle;
            Position = position;
        }
    }

    internal sealed class EditPart
    {
        private RectangleF rect;
        private SizeF textSize;
        private List<PointF> points;

        public EditPartKind Kind { get; private set; }
        public Color Color { get; internal set; }
        public Color FillColor { get; internal set; }
        public float StrokeWidth { get; internal set; }
        public float FontSize { get; private set; }
        public PointF Start { get; private set; }
        public PointF End { get; private set; }
        public string Text { get; private set; }
        public ReadOnlyCollection<PointF> Points { get; private set; }

        public bool IsShape { get { return IsShapeKind(Kind); } }
        private bool IsSegment { get { return Kind == EditPartKind.Line || Kind == EditPartKind.Arrow; } }

        public RectangleF Bounds
        {
            get
            {
                if (IsSegment) return Between(Start, End);
                if (Kind == EditPartKind.Text) return new RectangleF(Start, textSize);
                return rect;
            }
        }

        private EditPart(EditPartKind kind, Color color, float strokeWidth)
        {
            Kind = kind;
            Color = color;
            StrokeWidth = strokeWidth;
        }

        public static EditPart FromDrag(EditPartKind kind, PointF start, PointF end, EditDefaults defaults,
            bool shift, bool hide = false)
        {
            if (hide)
            {
                // 隠す四角はドラッグした範囲を覆う.
                if (!shift) return null;
                kind = EditPartKind.Rect;
                shift = false;
            }

            if (IsShapeKind(kind))
            {
                RectangleF bounds = Between(start, end);
                if (bounds.Width < 3 && bounds.Height < 3) return null;
                float dx = end.X - start.X, dy = end.Y - start.Y;
                if (shift)
                {
                    float side = Math.Max(bounds.Width, bounds.Height);
                    dx = dx < 0 ? -side : side;
                    dy = dy < 0 ? -side : side;
                }
                // 真横・真上へのドラッグでも, 囲む四角には幅と高さを持たせる.
                if (dx == 0) dx = 2f;
                if (dy == 0) dy = 2f;
                EditPart shape = new EditPart(kind, hide ? Color.Empty : defaults.Color, defaults.StrokeWidthOf(kind));
                shape.rect = Between(start, new PointF(start.X + dx, start.Y + dy));
                shape.FillColor = hide ? Color.Black : defaults.FillColor;
                return shape;
            }

            if (kind != EditPartKind.Line && kind != EditPartKind.Arrow) return null;
            if (DistanceSquared(end, start) < 9) return null;
            EditPart line = new EditPart(kind, defaults.Color, defaults.StrokeWidthOf(kind));
            line.Start = start;
            line.End = shift ? SnapTo45(start, end) : end;
            return line;
        }

        public static EditPart CreatePen(PointF start, EditDefaults defaults)
        {
            EditPart pen = new EditPart(EditPartKind.Pen, defaults.Color, defaults.StrokeWidthOf(EditPartKind.Pen));
            pen.points = new List<PointF> { start };
            pen.Points = pen.points.AsReadOnly();
            pen.rect = new RectangleF(start, SizeF.Empty);
            return pen;
        }

        public bool AddPoint(PointF point)
        {
            if (points == null || points[points.Count - 1] == point) return false;
            points.Add(point);
            rect = RectangleF.FromLTRB(Math.Min(rect.Left, point.X), Math.Min(rect.Top, point.Y),
                Math.Max(rect.Right, point.X), Math.Max(rect.Bottom, point.Y));
            return true;
        }

        // 消しゴム(H29): ペンの線のうち, 点pから届く所(radius + 線の太さの半分)を除き, 残りを続いた部分ごとの線に分ける.
        // 届かなければfalse. 届いたらtrueで, piecesに残る線(なくなれば空)を返す.
        internal bool EraseFromPen(PointF p, float radius, out List<EditPart> pieces)
        {
            pieces = null;
            if (Kind != EditPartKind.Pen) return false;
            float reach = radius + StrokeWidth / 2;
            if (!Contains(RectangleF.Inflate(rect, reach, reach), p)) return false;
            double limit = (double)reach * reach;

            bool touched = points.Count == 1 && DistanceSquared(points[0], p) <= limit;
            for (int i = 1; i < points.Count && !touched; i++)
                touched = SegmentDistanceSquared(p, points[i - 1], points[i]) <= limit;
            if (!touched) return false;

            // 線を細かい点に分け, 届く点で切る. 点の間が粗いと, 届く所をまたいだ線が残るため.
            pieces = new List<EditPart>();
            List<PointF> run = new List<PointF>();
            float step = Math.Max(0.5f, reach / 3);
            for (int i = 1; i < points.Count; i++)
            {
                PointF a = points[i - 1], b = points[i];
                int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(DistanceSquared(a, b)) / step));
                for (int k = i == 1 ? 0 : 1; k <= n; k++)
                {
                    PointF q = new PointF(a.X + (b.X - a.X) * k / n, a.Y + (b.Y - a.Y) * k / n);
                    if (DistanceSquared(q, p) <= limit) AddPenPiece(pieces, run);
                    else run.Add(q);
                }
            }
            AddPenPiece(pieces, run);
            return true;
        }

        // 2点以上残っていれば, この線と同じ色と太さの線にする. 1点だけの切れ端は捨てる.
        private void AddPenPiece(List<EditPart> pieces, List<PointF> run)
        {
            if (run.Count >= 2)
            {
                EditPart piece = new EditPart(EditPartKind.Pen, Color, StrokeWidth);
                piece.points = new List<PointF>(run);
                piece.Points = piece.points.AsReadOnly();
                piece.rect = new RectangleF(run[0], SizeF.Empty);
                foreach (PointF q in run)
                    piece.rect = RectangleF.FromLTRB(Math.Min(piece.rect.Left, q.X), Math.Min(piece.rect.Top, q.Y),
                        Math.Max(piece.rect.Right, q.X), Math.Max(piece.rect.Bottom, q.Y));
                pieces.Add(piece);
            }
            run.Clear();
        }

        // 消しゴム(H29): ペン以外の部品に, 点pから届く広さradiusで触れたか. 触れたら丸ごと消す.
        internal bool TouchedByEraser(PointF p, float radius)
        {
            if (Kind == EditPartKind.Pen) return false;
            if (Kind == EditPartKind.Text) return RectangleF.Inflate(Bounds, radius, radius).Contains(p);
            return HitTest(p, radius);
        }

        public static EditPart CreateText(PointF position, string text, EditDefaults defaults)
        {
            EditPart part = new EditPart(EditPartKind.Text, defaults.Color, 0);
            part.Start = position;
            part.SetText(text, defaults.FontSize);
            return part;
        }

        public void SetTextSize(SizeF size)
        {
            if (Kind == EditPartKind.Text) textSize = size;
        }

        internal void SetText(string text, float size)
        {
            Text = text ?? string.Empty;
            FontSize = size;
            string[] lines = Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int longest = 0;
            foreach (string line in lines)
                longest = Math.Max(longest, StringInfo.ParseCombiningCharacters(line).Length);
            SetTextSize(new SizeF(size * longest * 0.6f, size * 1.4f * lines.Length));
        }

        public EditPart Clone()
        {
            EditPart copy = (EditPart)MemberwiseClone();
            if (points != null)
            {
                copy.points = new List<PointF>(points);
                copy.Points = copy.points.AsReadOnly();
            }
            return copy;
        }

        public PointF[] TrianglePoints()
        {
            return new[]
            {
                new PointF(rect.Left + rect.Width / 2, rect.Top),
                new PointF(rect.Left, rect.Bottom),
                new PointF(rect.Right, rect.Bottom)
            };
        }

        // 矢印の塗りつぶし先端. 描画と当たり判定で同じ座標を使う.
        // 矢印の線の終わり(先の三角の付け根の真ん中). 線はここまで引き, 先は三角で塗る
        public PointF ArrowShaftEnd()
        {
            PointF[] head = ArrowHeadPoints();
            return new PointF((head[1].X + head[2].X) / 2, (head[1].Y + head[2].Y) / 2);
        }

        public PointF[] ArrowHeadPoints()
        {
            float dx = End.X - Start.X, dy = End.Y - Start.Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length == 0) return new[] { End, End, End };
            float head = Math.Max(StrokeWidth * 3, 10);
            float ux = dx / length, uy = dy / length;
            PointF foot = new PointF(End.X - ux * head, End.Y - uy * head);
            float wing = head / 2;
            return new[] { End,
                new PointF(foot.X - uy * wing, foot.Y + ux * wing),
                new PointF(foot.X + uy * wing, foot.Y - ux * wing) };
        }

        public bool HitTest(PointF p, float tolerance)
        {
            if (Kind == EditPartKind.Pen) return false;
            if (Kind == EditPartKind.Text) return Bounds.Contains(p);

            bool filled = IsShape && !FillColor.IsEmpty;
            if (!filled && Color.IsEmpty) return false;
            float hitReach = filled ? 0 : StrokeWidth / 2 + tolerance;
            float reach = hitReach;
            if (Kind == EditPartKind.Arrow) reach += Math.Max(StrokeWidth * 3, 10);
            if (!Contains(RectangleF.Inflate(Bounds, reach, reach), p)) return false;
            double limit = (double)hitReach * hitReach;

            if (Kind == EditPartKind.Arrow)
            {
                PointF[] head = ArrowHeadPoints();
                return SegmentDistanceSquared(p, Start, End) <= limit ||
                    PointInTriangle(p, head, tolerance) ||
                    SegmentDistanceSquared(p, head[0], head[1]) <= (double)tolerance * tolerance ||
                    SegmentDistanceSquared(p, head[1], head[2]) <= (double)tolerance * tolerance ||
                    SegmentDistanceSquared(p, head[2], head[0]) <= (double)tolerance * tolerance;
            }
            if (IsSegment) return SegmentDistanceSquared(p, Start, End) <= limit;
            if (Kind == EditPartKind.Ellipse) return HitsEllipse(p, filled, limit);
            if (Kind == EditPartKind.Triangle)
            {
                PointF[] v = TrianglePoints();
                if (filled) return Cross(v[0], v[1], p) <= 0 && Cross(v[1], v[2], p) <= 0 && Cross(v[2], v[0], p) <= 0;
                return SegmentDistanceSquared(p, v[0], v[1]) <= limit ||
                    SegmentDistanceSquared(p, v[1], v[2]) <= limit || SegmentDistanceSquared(p, v[2], v[0]) <= limit;
            }

            if (filled) return true;
            PointF a = rect.Location, b = new PointF(rect.Right, rect.Top);
            PointF c = new PointF(rect.Right, rect.Bottom), d = new PointF(rect.Left, rect.Bottom);
            return SegmentDistanceSquared(p, a, b) <= limit || SegmentDistanceSquared(p, b, c) <= limit ||
                SegmentDistanceSquared(p, c, d) <= limit || SegmentDistanceSquared(p, d, a) <= limit;
        }

        public EditHandlePoint[] HandlesOf()
        {
            if (IsSegment)
                return new[] { new EditHandlePoint(EditHandle.Start, Start), new EditHandlePoint(EditHandle.End, End) };
            if (!IsShape) return new EditHandlePoint[0];

            float x = rect.Left + rect.Width / 2, y = rect.Top + rect.Height / 2;
            return new[]
            {
                new EditHandlePoint(EditHandle.TopLeft, rect.Left, rect.Top),
                new EditHandlePoint(EditHandle.Top, x, rect.Top),
                new EditHandlePoint(EditHandle.TopRight, rect.Right, rect.Top),
                new EditHandlePoint(EditHandle.Right, rect.Right, y),
                new EditHandlePoint(EditHandle.BottomRight, rect.Right, rect.Bottom),
                new EditHandlePoint(EditHandle.Bottom, x, rect.Bottom),
                new EditHandlePoint(EditHandle.BottomLeft, rect.Left, rect.Bottom),
                new EditHandlePoint(EditHandle.Left, rect.Left, y)
            };
        }

        internal void MoveFrom(EditPart original, float dx, float dy, Size imageSize)
        {
            RectangleF bounds = original.Bounds;
            dx = VisibleOrigin(bounds.Left + dx, bounds.Width, imageSize.Width) - bounds.Left;
            dy = VisibleOrigin(bounds.Top + dy, bounds.Height, imageSize.Height) - bounds.Top;
            if (IsShape) rect = new RectangleF(bounds.Left + dx, bounds.Top + dy, bounds.Width, bounds.Height);
            else
            {
                Start = new PointF(original.Start.X + dx, original.Start.Y + dy);
                if (IsSegment) End = new PointF(original.End.X + dx, original.End.Y + dy);
            }
        }

        internal void ResizeFrom(EditPart original, EditHandle handle, PointF target, bool shift)
        {
            if (IsSegment)
            {
                if (handle == EditHandle.Start)
                {
                    End = original.End;
                    Start = shift ? SnapTo45(End, target) : target;
                }
                else if (handle == EditHandle.End)
                {
                    Start = original.Start;
                    End = shift ? SnapTo45(Start, target) : target;
                }
                return;
            }

            if (!IsShape || handle == EditHandle.None || handle == EditHandle.Start || handle == EditHandle.End) return;
            RectangleF box = original.rect;
            bool left = (handle & EditHandle.Left) != 0, top = (handle & EditHandle.Top) != 0;
            bool resizeX = (handle & (EditHandle.Left | EditHandle.Right)) != 0;
            bool resizeY = (handle & (EditHandle.Top | EditHandle.Bottom)) != 0;
            float fixedX = left ? box.Right : box.Left, fixedY = top ? box.Bottom : box.Top;
            float dx = target.X - fixedX, dy = target.Y - fixedY;
            float width = Math.Max(2, Math.Abs(dx)), height = Math.Max(2, Math.Abs(dy));
            if (shift && resizeX && resizeY)
            {
                float scale = Math.Max(width / box.Width, height / box.Height);
                width = box.Width * scale;
                height = box.Height * scale;
            }

            // 固定した辺を越えたら, つまみを反対側へ移す.
            float x = dx < 0 || (dx == 0 && left) ? fixedX - width : fixedX;
            float y = dy < 0 || (dy == 0 && top) ? fixedY - height : fixedY;
            // 置いたときから細い形は, 固定した辺の中央を保って短い辺を2ピクセルに広げる.
            float unchangedWidth = Math.Max(2, box.Width), unchangedHeight = Math.Max(2, box.Height);
            rect = new RectangleF(resizeX ? x : box.Left + (box.Width - unchangedWidth) / 2,
                resizeY ? y : box.Top + (box.Height - unchangedHeight) / 2,
                resizeX ? width : unchangedWidth, resizeY ? height : unchangedHeight);
        }

        private static bool IsShapeKind(EditPartKind kind)
        {
            return kind == EditPartKind.Rect || kind == EditPartKind.Ellipse || kind == EditPartKind.Triangle;
        }

        private static RectangleF Between(PointF a, PointF b)
        {
            return new RectangleF(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        }

        private static bool Contains(RectangleF bounds, PointF p)
        {
            return p.X >= bounds.Left && p.X <= bounds.Right && p.Y >= bounds.Top && p.Y <= bounds.Bottom;
        }

        private static float VisibleOrigin(float origin, float length, float imageLength)
        {
            float overlap = Math.Min(8, Math.Min(length, imageLength));
            return Math.Max(overlap - length, Math.Min(origin, imageLength - overlap));
        }

        private static PointF SnapTo45(PointF anchor, PointF point)
        {
            double dx = (double)point.X - anchor.X, dy = (double)point.Y - anchor.Y;
            double step = Math.PI / 4;
            double angle = Math.Round(Math.Atan2(dy, dx) / step, MidpointRounding.AwayFromZero) * step;
            double length = Math.Sqrt(dx * dx + dy * dy);
            return new PointF((float)(anchor.X + length * Math.Cos(angle)), (float)(anchor.Y + length * Math.Sin(angle)));
        }

        private static double DistanceSquared(PointF a, PointF b)
        {
            double dx = (double)a.X - b.X, dy = (double)a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        private static double SegmentDistanceSquared(PointF p, PointF a, PointF b)
        {
            double dx = (double)b.X - a.X, dy = (double)b.Y - a.Y;
            double x = (double)p.X - a.X, y = (double)p.Y - a.Y;
            double length = dx * dx + dy * dy;
            double t = length == 0 ? 0 : Math.Max(0, Math.Min(1, (x * dx + y * dy) / length));
            x -= t * dx;
            y -= t * dy;
            return x * x + y * y;
        }

        private static double Cross(PointF a, PointF b, PointF p)
        {
            return ((double)b.X - a.X) * ((double)p.Y - a.Y) - ((double)b.Y - a.Y) * ((double)p.X - a.X);
        }

        private static bool PointInTriangle(PointF p, PointF[] v, float tolerance)
        {
            double a = Cross(v[0], v[1], p), b = Cross(v[1], v[2], p), c = Cross(v[2], v[0], p);
            bool inside = (a >= 0 && b >= 0 && c >= 0) || (a <= 0 && b <= 0 && c <= 0);
            if (inside) return true;
            if (tolerance <= 0) return false;
            double limit = (double)tolerance * tolerance;
            return SegmentDistanceSquared(p, v[0], v[1]) <= limit ||
                SegmentDistanceSquared(p, v[1], v[2]) <= limit || SegmentDistanceSquared(p, v[2], v[0]) <= limit;
        }

        private bool HitsEllipse(PointF p, bool filled, double limit)
        {
            double a = rect.Width / 2.0, b = rect.Height / 2.0;
            double x = Math.Abs(p.X - (rect.Left + a)), y = Math.Abs(p.Y - (rect.Top + b));
            if (filled) return x * x / (a * a) + y * y / (b * b) <= 1;

            // 第1象限に写し, 楕円上で距離が最小になる角度を二分探索する.
            // 距離の二乗の微分を sin(t)*cos(t) で割ると, この区間で単調に増える.
            double low = 0, high = Math.PI / 2;
            for (int i = 0; i < 32; i++)
            {
                double angle = (low + high) / 2;
                double sin = Math.Sin(angle), cos = Math.Cos(angle);
                if (a * x * sin - b * y * cos - (a * a - b * b) * sin * cos < 0) low = angle;
                else high = angle;
            }
            double nearest = (low + high) / 2;
            double dx = x - a * Math.Cos(nearest), dy = y - b * Math.Sin(nearest);
            return dx * dx + dy * dy <= limit;
        }
    }
}
