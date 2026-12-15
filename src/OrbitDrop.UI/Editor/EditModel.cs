using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrbitDrop.UI.Editor;

/// <summary>Something drawn on the photo, in image pixel coordinates.</summary>
public abstract record Mark(Color Color, double Width);
public sealed record PenMark(Color Color, double Width, IReadOnlyList<Point> Points) : Mark(Color, Width);
public sealed record ArrowMark(Color Color, double Width, Point From, Point To) : Mark(Color, Width);
public sealed record BoxMark(Color Color, double Width, Rect Area) : Mark(Color, Width);
public sealed record TextMark(Color Color, double Width, Point At, string Text, double Size) : Mark(Color, Width)
{
    // 1.0 · text styles (owner, 2026-11-21): the font, bold, an outline and a shadow.
    public string Font { get; init; } = "Segoe UI Variable Display, Segoe UI";
    public bool Bold { get; init; } = true;
    public bool Outline { get; init; }
    public bool Shadow { get; init; }
    /// <summary>12-03 · a background behind the text (owner: "the background stuff for text is ass").</summary>
    public TextBack Back { get; init; }
    /// <summary>12-03 · drawn as a box (owner: "make text like a drawable box"): the words wrap at this width; 0 = one line, as wide as it needs.</summary>
    public double BoxWidth { get; init; }
}
/// <summary>
/// Behind a text: nothing; a solid rounded box in the text's colour with the text in black or white on it; a soft dark
/// (or light, for dark text) see-through box behind the text in its own colour.
/// </summary>
public enum TextBack { None, Box, Soft }
public enum RedactKind { Black, Pixelate, Blur, Spotlight }
public sealed record RedactMark(Rect Area, RedactKind Kind) : Mark(Colors.Black, 0);

// 1.0 · The Editor's extra tools (owner, 2026-11-21: "more tools below each tool").
public enum ShapeKind { Ellipse, Highlight, Filled }
/// <summary>An ellipse, a see-through highlighter box, or a filled box.</summary>
public sealed record ShapeMark(Color Color, double Width, Rect Area, ShapeKind Kind) : Mark(Color, Width);
/// <summary>A straight line with 0, 1 or 2 arrow heads.</summary>
public sealed record LineMark(Color Color, double Width, Point From, Point To, int Heads) : Mark(Color, Width);
/// <summary>A numbered circle (1, 2, 3…) for step-by-step pictures.</summary>
public sealed record StepMark(Color Color, double Width, Point At, int Number, double Size) : Mark(Color, Width);
/// <summary>Text on a filled rounded label.</summary>
/// <summary>1.0 · A picture on the picture (a logo, a sticker, a second photo), in <paramref name="Area"/>; moved and resized like any drawing.</summary>
public sealed record PictureMark(Rect Area, BitmapSource Picture) : Mark(Colors.Transparent, 0);
public sealed record LabelMark(Color Color, double Width, Point At, string Text, double Size) : Mark(Color, Width);

/// <summary>Brightness, contrast, saturation and warmth, each −1…+1 (0 = unchanged).</summary>
public sealed record Adjustments(double Brightness = 0, double Contrast = 0, double Saturation = 0, double Warmth = 0)
{
    // 1.0 · more sliders (owner, 2026-11-21): shadows and highlights (−1…+1), sharpness and vignette (0…1).
    public double Shadows { get; init; }
    public double Highlights { get; init; }
    public double Sharpness { get; init; }
    public double Vignette { get; init; }
    public bool IsIdentity => Brightness == 0 && Contrast == 0 && Saturation == 0 && Warmth == 0 && Shadows == 0 && Highlights == 0 && Sharpness == 0 && Vignette == 0;
}

/// <summary>
/// Pixel and drawing operations shared by the live preview and the full-resolution export, so what you see is what
/// gets saved. Bitmaps are BGRA32.
/// </summary>
public static class EditRenderer
{
    public static byte[] Pixels(BitmapSource bgra)
    {
        var px = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        return px;
    }

    public static BitmapSource FromPixels(byte[] px, int w, int h)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        b.Freeze();
        return b;
    }

    /// <summary>Applies <paramref name="a"/> in place. A lookup table keeps it fast enough for live sliders.</summary>
    public static void Adjust(byte[] px, Adjustments a)
    {
        if (a.IsIdentity) return;
        // Brightness shifts, contrast pivots around mid-grey; warmth nudges red up and blue down (or the reverse).
        double contrast = a.Contrast >= 0 ? 1 + a.Contrast * 1.5 : 1 + a.Contrast * 0.8;
        var lut = new byte[3][];
        for (int c = 0; c < 3; c++)
        {
            lut[c] = new byte[256];
            double warm = c == 2 ? a.Warmth * 28 : c == 0 ? -a.Warmth * 28 : a.Warmth * 6; // BGRA: 0 = blue, 2 = red
            for (int v = 0; v < 256; v++)
            {
                double x = (v - 128) * contrast + 128 + a.Brightness * 80 + warm;
                lut[c][v] = (byte)Math.Clamp(Math.Round(x), 0, 255);
            }
        }
        double sat = 1 + a.Saturation;
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = lut[0][px[i]], g = lut[1][px[i + 1]], r = lut[2][px[i + 2]];
            if (sat != 1)
            {
                double y = 0.0722 * b + 0.7152 * g + 0.2126 * r;
                b = y + (b - y) * sat; g = y + (g - y) * sat; r = y + (r - y) * sat;
            }
            px[i] = (byte)Math.Clamp(b, 0, 255);
            px[i + 1] = (byte)Math.Clamp(g, 0, 255);
            px[i + 2] = (byte)Math.Clamp(r, 0, 255);
        }
    }

    /// <summary>Shadows, highlights, sharpness and vignette (the 1.0 sliders), in place.</summary>
    public static void AdjustMore(byte[] px, int w, int h, Adjustments a)
    {
        if (a.Shadows != 0 || a.Highlights != 0)
        {
            var lut = new byte[256];
            for (int v = 0; v < 256; v++)
            {
                double x = v / 255.0;
                double low = (1 - x) * (1 - x), high = x * x; // shadows move the dark end, highlights the bright end
                x += a.Shadows * 0.45 * low * x * 2.2 + a.Highlights * 0.45 * high * (1 - x) * 2.2 - (a.Highlights < 0 ? 0 : 0);
                lut[v] = (byte)Math.Clamp(Math.Round(x * 255), 0, 255);
            }
            for (int i = 0; i < px.Length; i += 4) { px[i] = lut[px[i]]; px[i + 1] = lut[px[i + 1]]; px[i + 2] = lut[px[i + 2]]; }
        }
        if (a.Sharpness > 0 && w > 2 && h > 2)
        {
            var src = (byte[])px.Clone();
            double k = a.Sharpness * 1.2;
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                    for (int c = 0; c < 3; c++)
                    {
                        int i = (y * w + x) * 4 + c;
                        double blur = (src[i - 4] + src[i + 4] + src[i - w * 4] + src[i + w * 4]) / 4.0;
                        px[i] = (byte)Math.Clamp(src[i] + k * (src[i] - blur), 0, 255);
                    }
        }
        if (a.Vignette > 0)
        {
            double cx = w / 2.0, cy = h / 2.0, max = Math.Sqrt(cx * cx + cy * cy);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / max;
                    double f = 1 - a.Vignette * 0.75 * Math.Pow(Math.Clamp((d - 0.45) / 0.55, 0, 1), 1.6);
                    int i = (y * w + x) * 4;
                    px[i] = (byte)(px[i] * f); px[i + 1] = (byte)(px[i + 1] * f); px[i + 2] = (byte)(px[i + 2] * f);
                }
        }
    }

    /// <summary>Where a text's background box goes: the text's own box with even room around it (the text stays at <c>At</c>).</summary>
    public static Rect TextBackBox(TextMark t, double width, double height)
    {
        double padX = t.Size * 0.34, padY = t.Size * 0.12;
        return new Rect(t.At.X - padX, t.At.Y - padY, width + padX * 2, height + padY * 2);
    }

    /// <summary>White or black text, whichever reads better on <paramref name="c"/>.</summary>
    public static Brush Contrast(Color c) => 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B > 150 ? Brushes.Black : Brushes.White;

    /// <summary>The pixel marks (blur box, soft blur, spotlight), in place, on a copy scaled by <paramref name="scale"/>.</summary>
    public static void ApplyPixelMarks(byte[] px, int w, int h, IEnumerable<Mark> marks, double scale, double imageLongSide)
    {
        foreach (var r in marks.OfType<RedactMark>())
        {
            if (r.Kind == RedactKind.Pixelate) Pixelate(px, w, h, r.Area, scale, imageLongSide);
            else if (r.Kind == RedactKind.Blur) SoftBlur(px, w, h, r.Area, scale, imageLongSide);
            else if (r.Kind == RedactKind.Spotlight) Spotlight(px, w, h, r.Area, scale);
        }
    }

    /// <summary>A real, smooth blur inside the area (three box blurs ≈ a gaussian), strong enough that text can't be read.</summary>
    public static void SoftBlur(byte[] px, int w, int h, Rect area, double scale, double imageLongSide)
    {
        int x0 = Math.Clamp((int)(area.X * scale), 0, w), y0 = Math.Clamp((int)(area.Y * scale), 0, h);
        int x1 = Math.Clamp((int)Math.Ceiling(area.Right * scale), 0, w), y1 = Math.Clamp((int)Math.Ceiling(area.Bottom * scale), 0, h);
        int bw = x1 - x0, bh = y1 - y0;
        if (bw < 2 || bh < 2) return;
        int radius = Math.Max(2, (int)Math.Round(imageLongSide / 120 * scale));
        var buf = new float[bw * bh * 4];
        for (int y = 0; y < bh; y++) for (int x = 0; x < bw; x++) for (int c = 0; c < 4; c++) buf[(y * bw + x) * 4 + c] = px[((y + y0) * w + x + x0) * 4 + c];
        var tmp = new float[buf.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxPass(buf, tmp, bw, bh, radius, horizontal: true);
            BoxPass(tmp, buf, bw, bh, radius, horizontal: false);
        }
        for (int y = 0; y < bh; y++) for (int x = 0; x < bw; x++) for (int c = 0; c < 4; c++) px[((y + y0) * w + x + x0) * 4 + c] = (byte)Math.Clamp(buf[(y * bw + x) * 4 + c], 0, 255);
    }

    private static void BoxPass(float[] src, float[] dst, int w, int h, int r, bool horizontal)
    {
        int len = horizontal ? w : h, lines = horizontal ? h : w;
        for (int line = 0; line < lines; line++)
            for (int c = 0; c < 4; c++)
            {
                float sum = 0; int n = 0;
                int At(int i) => horizontal ? (line * w + i) * 4 + c : (i * w + line) * 4 + c;
                for (int i = 0; i <= Math.Min(r, len - 1); i++) { sum += src[At(i)]; n++; }
                for (int i = 0; i < len; i++)
                {
                    dst[At(i)] = sum / n;
                    int add = i + r + 1, drop = i - r;
                    if (add < len) { sum += src[At(add)]; n++; }
                    if (drop >= 0) { sum -= src[At(drop)]; n--; }
                }
            }
    }

    /// <summary>Everything outside the area gets darker, so the eye goes straight to it.</summary>
    public static void Spotlight(byte[] px, int w, int h, Rect area, double scale)
    {
        var a = new Rect(area.X * scale, area.Y * scale, area.Width * scale, area.Height * scale);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (a.Contains(x + 0.5, y + 0.5)) continue;
                int i = (y * w + x) * 4;
                px[i] = (byte)(px[i] * 0.38); px[i + 1] = (byte)(px[i + 1] * 0.38); px[i + 2] = (byte)(px[i + 2] * 0.38);
            }
    }

    /// <summary>Pixelates <paramref name="area"/> (image coordinates scaled by <paramref name="scale"/>) in place.</summary>
    public static void Pixelate(byte[] px, int w, int h, Rect area, double scale, double imageLongSide)
    {
        int block = Math.Max(4, (int)Math.Round(imageLongSide / 60 * scale));
        int x0 = Math.Clamp((int)(area.X * scale), 0, w), y0 = Math.Clamp((int)(area.Y * scale), 0, h);
        int x1 = Math.Clamp((int)Math.Ceiling(area.Right * scale), 0, w), y1 = Math.Clamp((int)Math.Ceiling(area.Bottom * scale), 0, h);
        for (int by = y0; by < y1; by += block)
        for (int bx = x0; bx < x1; bx += block)
        {
            int ex = Math.Min(bx + block, x1), ey = Math.Min(by + block, y1);
            long sb = 0, sg = 0, sr = 0, sa = 0, n = 0;
            for (int y = by; y < ey; y++)
            for (int x = bx; x < ex; x++)
            {
                int i = (y * w + x) * 4;
                sb += px[i]; sg += px[i + 1]; sr += px[i + 2]; sa += px[i + 3]; n++;
            }
            if (n == 0) continue;
            byte b = (byte)(sb / n), g = (byte)(sg / n), r = (byte)(sr / n), al = (byte)(sa / n);
            for (int y = by; y < ey; y++)
            for (int x = bx; x < ex; x++)
            {
                int i = (y * w + x) * 4;
                px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = al;
            }
        }
    }

    /// <summary>Draws vector marks (everything except pixelation, which is a pixel operation).</summary>
    public static void Draw(DrawingContext dc, Mark mark)
    {
        var brush = new SolidColorBrush(mark.Color);
        brush.Freeze();
        var pen = new Pen(brush, mark.Width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        switch (mark)
        {
            case PenMark p when p.Points.Count > 0:
            {
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(p.Points[0], false, false);
                    if (p.Points.Count == 1) ctx.LineTo(p.Points[0] + new Vector(0.01, 0), true, true);
                    else if (p.Points.Count == 2) ctx.LineTo(p.Points[1], true, true);
                    else
                    {
                        // A smooth curve through the middles of the segments (the mouse only reports every few pixels).
                        for (int i = 1; i < p.Points.Count - 1; i++)
                        {
                            var a = p.Points[i]; var b = p.Points[i + 1];
                            ctx.QuadraticBezierTo(a, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), true, true);
                        }
                        ctx.LineTo(p.Points[^1], true, true);
                    }
                }
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
                break;
            }
            case ArrowMark a:
            {
                dc.DrawLine(pen, a.From, a.To);
                var dir = a.To - a.From;
                if (dir.Length < 1) break;
                dir.Normalize();
                double head = Math.Max(a.Width * 4, 12);
                var normal = new Vector(-dir.Y, dir.X);
                var tip = a.To;
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(tip, true, true);
                    ctx.LineTo(tip - dir * head + normal * head * 0.55, true, true);
                    ctx.LineTo(tip - dir * head - normal * head * 0.55, true, true);
                }
                geo.Freeze();
                dc.DrawGeometry(brush, pen, geo);
                break;
            }
            case BoxMark b:
                dc.DrawRoundedRectangle(null, pen, b.Area, mark.Width, mark.Width);
                break;
            case ShapeMark { Kind: ShapeKind.Ellipse } e:
                dc.DrawEllipse(null, pen, new Point(e.Area.X + e.Area.Width / 2, e.Area.Y + e.Area.Height / 2), e.Area.Width / 2, e.Area.Height / 2);
                break;
            case ShapeMark { Kind: ShapeKind.Highlight } hl:
            {
                var marker = new SolidColorBrush(Color.FromArgb(0x66, hl.Color.R, hl.Color.G, hl.Color.B));
                marker.Freeze();
                dc.DrawRectangle(marker, null, hl.Area);
                break;
            }
            case ShapeMark { Kind: ShapeKind.Filled } f:
                dc.DrawRoundedRectangle(brush, null, f.Area, f.Width, f.Width);
                break;
            case LineMark l:
            {
                dc.DrawLine(pen, l.From, l.To);
                var dir = l.To - l.From;
                if (dir.Length < 1 || l.Heads == 0) break;
                dir.Normalize();
                double head = Math.Max(l.Width * 4, 12);
                var normal = new Vector(-dir.Y, dir.X);
                foreach (var (tip, d) in l.Heads >= 2 ? new[] { (l.To, dir), (l.From, -dir) } : new[] { (l.To, dir) })
                {
                    var geo = new StreamGeometry();
                    using (var ctx = geo.Open())
                    {
                        ctx.BeginFigure(tip, true, true);
                        ctx.LineTo(tip - d * head + normal * head * 0.55, true, true);
                        ctx.LineTo(tip - d * head - normal * head * 0.55, true, true);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(brush, pen, geo);
                }
                break;
            }
            case StepMark s:
            {
                double r = s.Size / 2;
                dc.DrawEllipse(brush, new Pen(Brushes.White, Math.Max(2, s.Size / 14)), s.At, r, r);
                var ink = Contrast(s.Color);
                var number = new FormattedText(s.Number.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(OrbitDrop.UI.LocUi.Display, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), s.Size * 0.56, ink, 1.0);
                dc.DrawText(number, new Point(s.At.X - number.Width / 2, s.At.Y - number.Height / 2));
                break;
            }
            case PictureMark pm:
                dc.DrawImage(pm.Picture, pm.Area);
                break;
            case LabelMark lb:
            {
                var text = new FormattedText(lb.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(OrbitDrop.UI.LocUi.Display, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), lb.Size, Contrast(lb.Color), 1.0);
                double padX = lb.Size * 0.45, padY = lb.Size * 0.18;
                var box = new Rect(lb.At.X, lb.At.Y, text.Width + padX * 2, text.Height + padY * 2);
                dc.DrawRoundedRectangle(brush, null, box, box.Height * 0.3, box.Height * 0.3);
                dc.DrawText(text, new Point(lb.At.X + padX, lb.At.Y + padY));
                break;
            }
            case TextMark t:
            {
                Brush ink = t.Back == TextBack.Box ? Contrast(t.Color) : brush; // the box takes the colour, the text goes black or white on it
                var text = new FormattedText(t.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily(t.Font), FontStyles.Normal, t.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
                    t.Size, ink, 1.0);
                if (t.BoxWidth > 0) { text.MaxTextWidth = t.BoxWidth; text.Trimming = TextTrimming.None; } // wrap, never "b…"
                if (t.Back != TextBack.None)
                {
                    var back = TextBackBox(t, t.BoxWidth > 0 ? t.BoxWidth : text.Width, text.Height);
                    bool light = 0.2126 * t.Color.R + 0.7152 * t.Color.G + 0.0722 * t.Color.B > 150;
                    var fill = t.Back == TextBack.Box ? new SolidColorBrush(t.Color) : new SolidColorBrush(light ? Color.FromArgb(0x9E, 0x10, 0x10, 0x14) : Color.FromArgb(0xD2, 0xFF, 0xFF, 0xFF));
                    double r = Math.Min(back.Height / 2, t.Size * 0.3);
                    dc.DrawRoundedRectangle(fill, null, back, r, r);
                }
                if (t.Shadow)
                {
                    var shadow = text.BuildGeometry(t.At + new Vector(t.Size * 0.06, t.Size * 0.08));
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), null, shadow);
                }
                if (t.Outline)
                {
                    var geo = text.BuildGeometry(t.At);
                    var edge = new Pen(t.Back == TextBack.Box ? new SolidColorBrush(t.Color) : Contrast(t.Color), Math.Max(2, t.Size / 9)) { LineJoin = PenLineJoin.Round };
                    dc.DrawGeometry(null, edge, geo);
                    dc.DrawGeometry(ink, null, geo);
                }
                else dc.DrawText(text, t.At);
                break;
            }
            case RedactMark { Kind: RedactKind.Black } r:
                dc.DrawRectangle(Brushes.Black, null, r.Area);
                break;
        }
    }

    /// <summary>
    /// The full-resolution result: adjustments, pixelation, then marks, then the crop. Used for saving; the editor's
    /// preview runs the same steps on a smaller copy.
    /// </summary>
    public static BitmapSource Export(BitmapSource source, Adjustments adjust, IReadOnlyList<Mark> marks, Int32Rect? crop)
    {
        int w = source.PixelWidth, h = source.PixelHeight;
        byte[] px = Pixels(source);
        Adjust(px, adjust);
        AdjustMore(px, w, h, adjust);
        ApplyPixelMarks(px, w, h, marks, 1, Math.Max(w, h));
        var basis = FromPixels(px, w, h);

        BitmapSource composed = basis;
        var vector = marks.Where(m => m is not RedactMark { Kind: not RedactKind.Black }).ToList();
        if (vector.Count > 0)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(basis, new Rect(0, 0, w, h));
                foreach (var m in vector) Draw(dc, m);
            }
            var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            var bgra = new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0);
            composed = FromPixels(Pixels(bgra), w, h);
        }

        if (crop is { } c && (c.Width != w || c.Height != h))
        {
            var cropped = new CroppedBitmap(composed, c);
            composed = FromPixels(Pixels(cropped), c.Width, c.Height);
        }
        return composed;
    }
}
