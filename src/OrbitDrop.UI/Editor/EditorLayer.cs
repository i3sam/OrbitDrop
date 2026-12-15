using System.Windows;
using System.Windows.Media;

namespace OrbitDrop.UI.Editor;

/// <summary>
/// Draws the marks, the one being drawn, and the crop frame over the photo, in image pixel coordinates (the
/// surrounding Viewbox scales everything to the window).
/// </summary>
public sealed class EditorLayer : FrameworkElement
{
    public IReadOnlyList<Mark> Marks { get; set; } = [];
    public Mark? Pending { get; set; }
    public Rect? Crop { get; set; }
    public bool ShowCrop { get; set; }
    /// <summary>The selected drawing's frame (Move tool), with its resize handle at the bottom right.</summary>
    public Rect? Selected { get; set; }
    /// <summary>The selection is a text: side handles too.</summary>
    public bool SideHandles { get; set; }
    public Size ImageSize { get; set; }

    /// <summary>Screen-independent sizes: one "unit" is about one screen pixel at the current zoom.</summary>
    public double Unit { get; set; } = 1;

    public void Refresh() => InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize) => ImageSize;

    protected override void OnRender(DrawingContext dc)
    {
        foreach (var m in Marks)
        {
            if (m is RedactMark { Kind: not RedactKind.Black }) continue; // already in the preview pixels
            EditRenderer.Draw(dc, m);
        }
        if (Pending is RedactMark { Kind: not RedactKind.Black } p)
        {
            var dash = new Pen(Brushes.White, 2 * Unit) { DashStyle = new DashStyle([4, 3], 0) };
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), dash, p.Area);
        }
        else if (Pending is not null) EditRenderer.Draw(dc, Pending);

        if (Selected is { } sel && !sel.IsEmpty)
        {
            var dash = new Pen(Brushes.White, 1.5 * Unit) { DashStyle = new DashStyle([4, 3], 0) };
            var dark = new Pen(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), 3.5 * Unit);
            var frame = Rect.Inflate(sel, 4 * Unit, 4 * Unit);
            dc.DrawRectangle(null, dark, frame);
            dc.DrawRectangle(null, dash, frame);
            // 12-03 (owner: "if I go to the corners of the text box I can't reduce size"): a handle on every corner, and
            // for texts one on each side too (the sides change the width the words wrap at).
            double s = 14 * Unit;
            var edge = new Pen(Brushes.Black, 1 * Unit);
            foreach (var corner in new[] { sel.TopLeft, sel.TopRight, sel.BottomLeft, sel.BottomRight })
                dc.DrawRoundedRectangle(Brushes.White, edge, new Rect(corner.X - s / 2, corner.Y - s / 2, s, s), 3 * Unit, 3 * Unit);
            if (SideHandles)
                foreach (double x in new[] { sel.Left, sel.Right })
                    dc.DrawRoundedRectangle(Brushes.White, edge, new Rect(x - s * 0.3, sel.Top + sel.Height / 2 - s * 0.8, s * 0.6, s * 1.6), 3 * Unit, 3 * Unit);
        }

        if (ShowCrop && Crop is { } c)
        {
            var full = new RectangleGeometry(new Rect(ImageSize));
            var outside = Geometry.Combine(full, new RectangleGeometry(c), GeometryCombineMode.Exclude, null);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), null, outside);

            var thin = new Pen(new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), 1 * Unit);
            for (int i = 1; i <= 2; i++) // rule of thirds
            {
                dc.DrawLine(thin, new Point(c.X + c.Width * i / 3, c.Y), new Point(c.X + c.Width * i / 3, c.Bottom));
                dc.DrawLine(thin, new Point(c.X, c.Y + c.Height * i / 3), new Point(c.Right, c.Y + c.Height * i / 3));
            }
            dc.DrawRectangle(null, new Pen(Brushes.White, 1.5 * Unit), c);

            // L-shaped corner handles, Photos-style.
            var handle = new Pen(Brushes.White, 4 * Unit) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
            double len = Math.Min(22 * Unit, Math.Min(c.Width, c.Height) / 3);
            foreach (var (corner, dx, dy) in new[] { (c.TopLeft, 1, 1), (c.TopRight, -1, 1), (c.BottomLeft, 1, -1), (c.BottomRight, -1, -1) })
            {
                dc.DrawLine(handle, corner, corner + new Vector(dx * len, 0));
                dc.DrawLine(handle, corner, corner + new Vector(0, dy * len));
            }
            // 1.0.4: short bars in the middle of each side: they can be pulled too.
            double bar = Math.Min(18 * Unit, Math.Min(c.Width, c.Height) / 4);
            dc.DrawLine(handle, new Point(c.Left + c.Width / 2 - bar, c.Top), new Point(c.Left + c.Width / 2 + bar, c.Top));
            dc.DrawLine(handle, new Point(c.Left + c.Width / 2 - bar, c.Bottom), new Point(c.Left + c.Width / 2 + bar, c.Bottom));
            dc.DrawLine(handle, new Point(c.Left, c.Top + c.Height / 2 - bar), new Point(c.Left, c.Top + c.Height / 2 + bar));
            dc.DrawLine(handle, new Point(c.Right, c.Top + c.Height / 2 - bar), new Point(c.Right, c.Top + c.Height / 2 + bar));
        }
    }
}
