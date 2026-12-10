using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Wakudori
{
    internal sealed partial class EditForm
    {
        private readonly Timer outputFlash = new Timer { Interval = 300 };
        private string savedPath;
        private long savedLength;
        private long savedLastWriteUtcTicks;

        private void DrawForOutput(Action<Bitmap> output)
        {
            using (Bitmap image = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(image))
                {
                    g.PageUnit = GraphicsUnit.Pixel;
                    g.DrawImageUnscaled(original, 0, 0);
                    EditRender.Draw(g, doc);
                }
                output(image);
            }
        }

        private void CopyEditedImage()
        {
            if (drag != DragKind.None) return;
            FinishTextEdit(true);
            CompleteOutput(OutputSteps.Run(null, delegate { DrawForOutput(CaptureOutput.CopyToClipboard); }));
        }

        private void SaveEditedImage()
        {
            if (drag != DragKind.None) return;
            FinishTextEdit(true);
            Exception logError = null;
            CompleteOutput(OutputSteps.Run(delegate
            {
                DrawForOutput(delegate(Bitmap image)
                {
                    if (savedPath == null || !SavedFileIdentity.Matches(
                        System.IO.File.Exists(savedPath), savedLength, savedLastWriteUtcTicks,
                        System.IO.File.Exists(savedPath) ? new System.IO.FileInfo(savedPath).Length : 0,
                        System.IO.File.Exists(savedPath) ? System.IO.File.GetLastWriteTimeUtc(savedPath).Ticks : 0))
                        savedPath = CaptureOutput.SavePng(image, saveDir, regionName, capturedAt, out logError);
                    else logError = CaptureOutput.OverwritePng(image, savedPath, capturedAt);
                    savedLength = new System.IO.FileInfo(savedPath).Length;
                    savedLastWriteUtcTicks = System.IO.File.GetLastWriteTimeUtc(savedPath).Ticks;
                });
                return savedPath;
            }, null));
            if (logError != null)
                Notice.Show("撮影記録に追記できませんでした", "画像はファイルに保存しました.\r\n"
                    + savedPath + "\r\n\r\n" + logError.Message, NoticeKind.Error);
        }

        private void CompleteOutput(OutputSteps result)
        {
            if (!result.AnyDone)
            {
                Notice.Show(result.Heading, result.Body, NoticeKind.Error);
                return;
            }
            doc.MarkClean();
            BackColor = Theme.Accent;
            outputFlash.Stop();
            outputFlash.Start();
        }
    }
}
