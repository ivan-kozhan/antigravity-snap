using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ScreenSnip
{
    public static class MarkupRenderer
    {
        public static void RenderItems(Graphics g, Bitmap screenBmp, IEnumerable<MarkupItem> items, MarkupItem activeDraft)
        {
            if (g == null) return;

            if (items != null)
            {
                foreach (MarkupItem item in items)
                {
                    RenderItem(g, screenBmp, item);
                }
            }

            if (activeDraft != null)
            {
                RenderItem(g, screenBmp, activeDraft);
            }
        }

        public static Bitmap RenderExport(Bitmap screenBmp, Rectangle cropRect, IEnumerable<MarkupItem> items)
        {
            Bitmap result = new Bitmap(cropRect.Width, cropRect.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.DrawImage(
                    screenBmp,
                    new Rectangle(0, 0, cropRect.Width, cropRect.Height),
                    cropRect,
                    GraphicsUnit.Pixel
                );

                g.TranslateTransform(-cropRect.X, -cropRect.Y);
                RenderItems(g, screenBmp, items, null);
            }
            return result;
        }

        private static void RenderItem(Graphics g, Bitmap screenBmp, MarkupItem item)
        {
            if (item == null) return;

            ArrowItem arrow = item as ArrowItem;
            if (arrow != null)
            {
                RenderArrow(g, arrow);
                return;
            }

            RectItem rect = item as RectItem;
            if (rect != null)
            {
                RenderRect(g, rect);
                return;
            }

            PenItem pen = item as PenItem;
            if (pen != null)
            {
                RenderPen(g, pen);
                return;
            }

            TextItem text = item as TextItem;
            if (text != null)
            {
                RenderText(g, text);
                return;
            }

            MosaicItem mosaic = item as MosaicItem;
            if (mosaic != null)
            {
                RenderMosaic(g, screenBmp, mosaic);
            }
        }

        private static void RenderArrow(Graphics g, ArrowItem item)
        {
            float dx = item.End.X - item.Start.X;
            float dy = item.End.Y - item.Start.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1f) return;

            float ux = dx / len;
            float uy = dy / len;
            float px = -uy;
            float py = ux;

            float strokeWidth = MarkupStyle.GetStrokeWidth(item.Size);
            float headLen = MarkupStyle.GetArrowHeadLength(item.Size);
            float headWidth = MarkupStyle.GetArrowHeadWidth(item.Size);

            if (len < headLen * 1.1f)
            {
                float scale = len / (headLen * 1.1f);
                headLen *= scale;
                headWidth *= scale;
            }

            float shaftEndDist = headLen * 0.75f;
            PointF shaftEnd = new PointF(
                item.End.X - ux * shaftEndDist,
                item.End.Y - uy * shaftEndDist
            );

            SmoothingMode prevSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (len > shaftEndDist)
            {
                using (Pen pen = new Pen(item.Color, strokeWidth))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Flat;
                    g.DrawLine(pen, new PointF(item.Start.X, item.Start.Y), shaftEnd);
                }
            }

            float halfW = headWidth * 0.5f;
            PointF[] headPoly = new PointF[]
            {
                new PointF(item.End.X, item.End.Y),
                new PointF(item.End.X - ux * headLen + px * halfW, item.End.Y - uy * headLen + py * halfW),
                new PointF(item.End.X - ux * (headLen * 0.78f), item.End.Y - uy * (headLen * 0.78f)),
                new PointF(item.End.X - ux * headLen - px * halfW, item.End.Y - uy * headLen - py * halfW)
            };

            using (SolidBrush brush = new SolidBrush(item.Color))
            {
                g.FillPolygon(brush, headPoly);
            }

            g.SmoothingMode = prevSmoothing;
        }

        private static void RenderRect(Graphics g, RectItem item)
        {
            if (item.Bounds.Width <= 0 || item.Bounds.Height <= 0) return;

            SmoothingMode prevSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (Pen pen = new Pen(item.Color, MarkupStyle.GetStrokeWidth(item.Size)))
            {
                pen.LineJoin = LineJoin.Miter;
                g.DrawRectangle(pen, item.Bounds);
            }

            g.SmoothingMode = prevSmoothing;
        }

        private static void RenderPen(Graphics g, PenItem item)
        {
            if (item.Points == null || item.Points.Count == 0) return;

            float width = MarkupStyle.GetStrokeWidth(item.Size);
            SmoothingMode prevSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (item.Points.Count == 1)
            {
                Point p = item.Points[0];
                using (SolidBrush brush = new SolidBrush(item.Color))
                {
                    g.FillEllipse(brush, p.X - width * 0.5f, p.Y - width * 0.5f, width, width);
                }
            }
            else
            {
                using (Pen pen = new Pen(item.Color, width))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, item.Points.ToArray());
                }
            }

            g.SmoothingMode = prevSmoothing;
        }

        private static void RenderText(Graphics g, TextItem item)
        {
            if (string.IsNullOrEmpty(item.Text)) return;

            SmoothingMode prevSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            FontFamily family = null;
            bool disposeFamily = false;
            try
            {
                family = new FontFamily("Segoe UI");
                disposeFamily = true;
            }
            catch
            {
                family = FontFamily.GenericSansSerif;
            }

            try
            {
                using (GraphicsPath path = new GraphicsPath())
                using (StringFormat format = new StringFormat(StringFormat.GenericDefault))
                {
                    format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                    float emSize = item.FontPixels > 4f ? item.FontPixels : 20f;
                    path.AddString(
                        item.Text,
                        family,
                        (int)FontStyle.Bold,
                        emSize,
                        new PointF(item.Origin.X, item.Origin.Y),
                        format
                    );

                    Color outlineColor = MarkupStyle.IsDarkColor(item.Color)
                        ? Color.FromArgb(210, 255, 255, 255)
                        : Color.FromArgb(200, 15, 23, 42);

                    using (Pen outlinePen = new Pen(outlineColor, 3f))
                    {
                        outlinePen.LineJoin = LineJoin.Round;
                        g.DrawPath(outlinePen, path);
                    }

                    using (SolidBrush fillBrush = new SolidBrush(item.Color))
                    {
                        g.FillPath(fillBrush, path);
                    }
                }
            }
            finally
            {
                if (disposeFamily && family != null)
                {
                    family.Dispose();
                }
                g.SmoothingMode = prevSmoothing;
            }
        }

        private static void RenderMosaic(Graphics g, Bitmap screenBmp, MosaicItem item)
        {
            if (screenBmp == null) return;

            Rectangle bmpRect = new Rectangle(0, 0, screenBmp.Width, screenBmp.Height);
            Rectangle rect = Rectangle.Intersect(item.Bounds, bmpRect);
            if (rect.Width <= 0 || rect.Height <= 0) return;

            int blockSize = MarkupStyle.GetMosaicBlockSize(item.Size);
            int smallW = Math.Max(1, rect.Width / blockSize);
            int smallH = Math.Max(1, rect.Height / blockSize);

            using (Bitmap small = new Bitmap(smallW, smallH, PixelFormat.Format32bppArgb))
            {
                using (Graphics sg = Graphics.FromImage(small))
                {
                    sg.InterpolationMode = InterpolationMode.Bilinear;
                    sg.PixelOffsetMode = PixelOffsetMode.Half;
                    sg.DrawImage(
                        screenBmp,
                        new Rectangle(0, 0, smallW, smallH),
                        rect,
                        GraphicsUnit.Pixel
                    );
                }

                InterpolationMode prevInterp = g.InterpolationMode;
                PixelOffsetMode prevOffset = g.PixelOffsetMode;
                SmoothingMode prevSmooth = g.SmoothingMode;

                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SmoothingMode = SmoothingMode.None;

                g.DrawImage(
                    small,
                    rect,
                    new Rectangle(0, 0, smallW, smallH),
                    GraphicsUnit.Pixel
                );

                g.InterpolationMode = prevInterp;
                g.PixelOffsetMode = prevOffset;
                g.SmoothingMode = prevSmooth;
            }
        }
    }
}
