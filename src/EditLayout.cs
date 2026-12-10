using System;
using System.Drawing;

namespace Wakudori
{
    internal sealed class EditView
    {
        private readonly Size imageSize;
        private readonly RectangleF stage;
        private PointF origin;
        private bool reachedStandardMinimum;

        public float FitScale { get; private set; }
        public float Scale { get; private set; }
        public RectangleF ImageRect
        {
            get { return new RectangleF(origin.X, origin.Y, imageSize.Width * Scale, imageSize.Height * Scale); }
        }

        public EditView(RectangleF stage, Size imageSize)
        {
            if (stage.Width <= 0 || stage.Height <= 0) throw new ArgumentOutOfRangeException("stage");
            if (imageSize.Width <= 0 || imageSize.Height <= 0) throw new ArgumentOutOfRangeException("imageSize");
            this.stage = stage;
            this.imageSize = imageSize;
            FitScale = Math.Min(1f, Math.Min(stage.Width / imageSize.Width, stage.Height / imageSize.Height));
            Scale = FitScale;
            SetOrigin(stage.Left, stage.Top);
        }

        public void Zoom(PointF cursor, int steps)
        {
            if (steps == 0) return;
            PointF anchor = ToImage(cursor);
            float requested = Scale * (float)Math.Pow(1.25, steps);
            if (requested >= 0.1f) reachedStandardMinimum = true;
            float minimum = FitScale >= 0.1f || reachedStandardMinimum ? Math.Max(FitScale, 0.1f) : FitScale;
            Scale = (float)Math.Max(minimum, Math.Min(4, requested));
            SetOrigin(cursor.X - anchor.X * Scale, cursor.Y - anchor.Y * Scale);
        }

        public void Pan(float dx, float dy)
        {
            SetOrigin(origin.X + dx, origin.Y + dy);
        }

        public PointF ToImage(PointF screen)
        {
            return new PointF((screen.X - origin.X) / Scale, (screen.Y - origin.Y) / Scale);
        }

        public PointF ToScreen(PointF image)
        {
            return new PointF(origin.X + image.X * Scale, origin.Y + image.Y * Scale);
        }

        private void SetOrigin(float x, float y)
        {
            origin = new PointF(
                ClampOrigin(x, stage.Left, stage.Width, imageSize.Width * Scale),
                ClampOrigin(y, stage.Top, stage.Height, imageSize.Height * Scale));
        }

        private static float ClampOrigin(float origin, float stageStart, float stageLength, float imageLength)
        {
            float gap = stageLength - imageLength;
            if (gap >= 0) return stageStart + gap / 2;
            return Math.Max(stageStart + gap, Math.Min(origin, stageStart));
        }
    }

    internal static class EditLayout
    {
        public static Rectangle PlaceWindow(Rectangle workArea, int openWindows, float scale)
        {
            int width = (int)Math.Round(workArea.Width * 0.6, MidpointRounding.AwayFromZero);
            int height = (int)Math.Round(workArea.Height * 0.6, MidpointRounding.AwayFromZero);
            int offset = (int)Math.Round(openWindows * 24.0 * scale, MidpointRounding.AwayFromZero);
            Rectangle center = new Rectangle(workArea.Left + (workArea.Width - width) / 2,
                workArea.Top + (workArea.Height - height) / 2, width, height);
            Rectangle shifted = center;
            shifted.Offset(offset, offset);
            return workArea.Contains(shifted) ? shifted : center;
        }
    }
}
