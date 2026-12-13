using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;

namespace Wakudori
{
    internal sealed class EditDefaults
    {
        public static readonly ReadOnlyCollection<Color> Colors = Array.AsReadOnly(new[]
        {
            Color.FromArgb(0xD9, 0x77, 0x57), // クレイ
            Color.FromArgb(0xD6, 0x2F, 0x2F), // 赤
            Color.FromArgb(0xF2, 0xC2, 0x30), // 黄
            Color.FromArgb(0x3A, 0x9A, 0x5B), // 緑
            Color.FromArgb(0x2F, 0x74, 0xD0), // 青
            Color.FromArgb(0x14, 0x14, 0x13), // 黒
            Color.FromArgb(0xFF, 0xFF, 0xFF)  // 白
        });

        public ReadOnlyCollection<int> StrokeWidths { get; private set; }
        public ReadOnlyCollection<int> FontSizes { get; private set; }
        public Color Color { get; internal set; }
        public Color FillColor { get; internal set; }
        public float FontSize { get; internal set; }
        // 太さは道具ごとに覚える(ペンを8にしても四角は4のまま. H32). まだ選んでいない道具は真ん中の太さ
        private readonly Dictionary<EditPartKind, float> strokeWidths = new Dictionary<EditPartKind, float>();

        public float StrokeWidthOf(EditPartKind kind)
        {
            float width;
            return strokeWidths.TryGetValue(kind, out width) ? width : StrokeWidths[1];
        }

        internal void SetStrokeWidth(EditPartKind kind, float width)
        {
            strokeWidths[kind] = width;
        }

        private EditDefaults(float scale)
        {
            StrokeWidths = ScaleOptions(scale, new[] { 2, 4, 8 });
            FontSizes = ScaleOptions(scale, new[] { 14, 18, 24, 32, 48, 64 });
            Color = Colors[0];
            FillColor = Color.Empty;
            FontSize = FontSizes[2];
        }

        // 文字のサイズの入力欄で受け付ける範囲(画像のピクセル. H32)
        public const int MinFontSize = 6;
        public const int MaxFontSize = 200;

        // 入力欄の文字を文字のサイズにする. 整数で範囲の中のときだけtrue(範囲の外や数字でなければ, 入力欄は元の数に戻す)
        public static bool TryParseFontSize(string text, out float size)
        {
            size = 0;
            int n;
            if (!int.TryParse((text ?? string.Empty).Trim(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out n)) return false;
            if (n < MinFontSize || n > MaxFontSize) return false;
            size = n;
            return true;
        }

        public static EditDefaults Scaled(float scale)
        {
            return new EditDefaults(scale);
        }

        private static ReadOnlyCollection<int> ScaleOptions(float scale, int[] options)
        {
            for (int i = 0; i < options.Length; i++)
                options[i] = Math.Max(1, (int)Math.Round(options[i] * (double)scale, MidpointRounding.AwayFromZero));
            return Array.AsReadOnly(options);
        }
    }

    internal sealed class EditDoc
    {
        private readonly List<EditPart> parts = new List<EditPart>();
        private readonly Stack<List<EditPart>> undo = new Stack<List<EditPart>>();
        private readonly Stack<List<EditPart>> redo = new Stack<List<EditPart>>();
        private List<EditPart> pendingChange;

        public Size ImageSize { get; private set; }
        public ReadOnlyCollection<EditPart> Parts { get; private set; }
        public EditPart Selected { get; private set; }
        public EditDefaults Defaults { get; private set; }
        public bool Dirty { get; private set; }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }

        public EditDoc(Size imageSize, float scale = 1f)
        {
            ImageSize = imageSize;
            Parts = parts.AsReadOnly();
            Defaults = EditDefaults.Scaled(scale);
        }

        public void Select(EditPart part)
        {
            Selected = part != null && part.Kind != EditPartKind.Pen && parts.Contains(part) ? part : null;
        }

        public EditPart HitTest(PointF p, float tolerance)
        {
            for (int i = parts.Count - 1; i >= 0; i--)
                if (parts[i].HitTest(p, tolerance)) return parts[i];
            return null;
        }

        public EditHandlePoint[] HandlesOf()
        {
            return Selected == null ? new EditHandlePoint[0] : Selected.HandlesOf();
        }

        public EditHandle HandleAt(PointF p, float tolerance)
        {
            EditHandle nearest = EditHandle.None;
            double minDistance = double.PositiveInfinity;
            foreach (EditHandlePoint handle in HandlesOf())
            {
                double dx = p.X - handle.Position.X, dy = p.Y - handle.Position.Y;
                double distance = dx * dx + dy * dy;
                if (Math.Abs(dx) > tolerance || Math.Abs(dy) > tolerance || distance >= minDistance) continue;
                nearest = handle.Handle;
                minDistance = distance;
            }
            return nearest;
        }

        public bool Add(EditPart part)
        {
            if (part == null || parts.Contains(part)) return false;
            BeginChange();
            parts.Add(part);
            CommitChange();
            Select(part);
            // 何も選んでいないときに選んだ塗りは, 次に置く部品1つだけに使う(図形でなければ使わずに捨てる).
            // 選んだ塗りが後の図形にまで残ると, 塗りを選んだ時の状態によって塗られた図形が出たり出なかったりするため
            Defaults.FillColor = Color.Empty;
            return true;
        }

        public bool DeleteSelected()
        {
            if (Selected == null) return false;
            BeginChange();
            parts.Remove(Selected);
            CommitChange();
            Selected = null;
            return true;
        }

        // 消しゴム(H29): 点pから届く広さradiusの中の書き込みを消す. ペンの線は届いた所だけ消して残りを分け,
        // ほかの部品は触れたら丸ごと消す. 撮った画像は消さない. 消したらtrue.
        // 押したときにBeginChangeを呼んでおくと, 1回のドラッグで消したものを1回の元に戻すで戻せる.
        public bool EraseAt(PointF p, float radius)
        {
            bool changed = false;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                EditPart part = parts[i];
                List<EditPart> pieces;
                if (part.EraseFromPen(p, radius, out pieces))
                {
                    parts.RemoveAt(i);
                    parts.InsertRange(i, pieces);
                    changed = true;
                }
                else if (part.TouchedByEraser(p, radius))
                {
                    parts.RemoveAt(i);
                    if (Selected == part) Selected = null;
                    changed = true;
                }
            }
            if (changed)
            {
                CommitChange(); // 押したときのBeginChangeの後で最初に消したときだけ, 元に戻す1回分になる
                Dirty = true;
            }
            return changed;
        }

        // 移動・伸縮では押したときに1回呼び, その時点の部品のCloneをドラッグ中の計算に使う.
        public void BeginChange()
        {
            if (pendingChange == null) pendingChange = Snapshot();
        }

        private void CommitChange()
        {
            if (pendingChange == null) return;
            undo.Push(pendingChange);
            pendingChange = null;
            redo.Clear();
            Dirty = true;
        }

        public void EndChange()
        {
            pendingChange = null;
        }

        public void MoveSelected(EditPart original, float dx, float dy)
        {
            if (Selected == null) return;
            RectangleF before = Selected.Bounds;
            PointF start = Selected.Start, end = Selected.End;
            Selected.MoveFrom(original, dx, dy, ImageSize);
            if (before != Selected.Bounds || start != Selected.Start || end != Selected.End) CommitChange();
        }

        public void ResizeSelected(EditPart original, EditHandle handle, PointF target, bool shift)
        {
            if (Selected == null) return;
            RectangleF before = Selected.Bounds;
            PointF start = Selected.Start, end = Selected.End;
            Selected.ResizeFrom(original, handle, target, shift);
            if (before != Selected.Bounds || start != Selected.Start || end != Selected.End) CommitChange();
        }

        public void SetColor(Color color)
        {
            if (Selected == null)
            {
                Defaults.Color = color;
                return;
            }

            if (Selected.IsShape && Selected.Color.IsEmpty)
            {
                SetFillColor(color);
                return;
            }

            if (Selected.Color == color) return;
            BeginChange();
            Selected.Color = color;
            CommitChange();
        }

        public void SetFillColor(Color color)
        {
            if (Selected == null)
            {
                Defaults.FillColor = color;
                return;
            }

            if (!Selected.IsShape || Selected.FillColor == color) return;
            BeginChange();
            Selected.FillColor = color;
            CommitChange();
        }

        // 選んだ部品があればその太さを変え, なければkindの道具で次に置く部品の太さを変える
        public void SetStrokeWidth(EditPartKind kind, float width)
        {
            if (Selected == null)
            {
                Defaults.SetStrokeWidth(kind, width);
                return;
            }

            if (Selected.Kind == EditPartKind.Text || Selected.StrokeWidth == width) return;
            BeginChange();
            Selected.StrokeWidth = width;
            CommitChange();
        }

        public void SetFontSize(float size)
        {
            if (Selected == null)
            {
                Defaults.FontSize = size;
                return;
            }

            if (Selected.Kind != EditPartKind.Text || Selected.FontSize == size) return;
            BeginChange();
            Selected.SetText(Selected.Text, size);
            CommitChange();
        }

        public void SetText(string text)
        {
            text = text ?? string.Empty;
            if (Selected == null || Selected.Kind != EditPartKind.Text || Selected.Text == text) return;
            BeginChange();
            Selected.SetText(text, Selected.FontSize);
            CommitChange();
        }

        public bool Undo()
        {
            return Restore(undo, redo);
        }

        public bool Redo()
        {
            return Restore(redo, undo);
        }

        public void MarkClean()
        {
            Dirty = false;
        }

        private List<EditPart> Snapshot()
        {
            List<EditPart> snapshot = new List<EditPart>(parts.Count);
            foreach (EditPart part in parts) snapshot.Add(part.Clone());
            return snapshot;
        }

        private bool Restore(Stack<List<EditPart>> from, Stack<List<EditPart>> to)
        {
            if (from.Count == 0) return false;
            pendingChange = null;
            to.Push(Snapshot());
            parts.Clear();
            parts.AddRange(from.Pop());
            Selected = null;
            Dirty = true;
            return true;
        }
    }
}
