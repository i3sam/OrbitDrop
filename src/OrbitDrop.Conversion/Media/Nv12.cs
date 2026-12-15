namespace OrbitDrop.Conversion.Media;

/// <summary>NV12 (what Windows' video decoder gives and its encoder takes) to BGRA and back, in TV range (BT.709 for HD, BT.601 below).</summary>
public static class Nv12
{
    public static byte[] ToBgra(byte[] nv, int w, int h, bool hd)
    {
        var dst = new byte[w * h * 4];
        // Y 16–235, UV 16–240 → RGB, in fixed point (×1024).
        int cr = hd ? 1836 : 1634, cgU = hd ? 218 : 401, cgV = hd ? 546 : 832, cb = hd ? 2163 : 2066;
        int uvBase = w * h;
        Parallel.For(0, h, y =>
        {
            int row = y * w, uvRow = uvBase + (y >> 1) * w, o = row * 4;
            for (int x = 0; x < w; x++, o += 4)
            {
                int yy = (nv[row + x] - 16) * 1192; // 255/219 × 1024
                int ui = uvRow + (x & ~1);
                int u = nv[ui] - 128, v = nv[ui + 1] - 128;
                dst[o + 2] = Clamp((yy + cr * v + 512) >> 10);
                dst[o + 1] = Clamp((yy - cgU * u - cgV * v + 512) >> 10);
                dst[o] = Clamp((yy + cb * u + 512) >> 10);
                dst[o + 3] = 255;
            }
        });
        return dst;
    }

    public static byte[] FromBgra(byte[] px, int w, int h, bool hd)
    {
        var nv = new byte[w * h * 3 / 2];
        // RGB → Y (16–235) and UV (16–240), ×1024.
        double kr = hd ? 0.2126 : 0.299, kb = hd ? 0.0722 : 0.114, kg = 1 - kr - kb;
        int yr = (int)(kr * 219 / 255 * 1024), yg = (int)(kg * 219 / 255 * 1024), yb = (int)(kb * 219 / 255 * 1024);
        double us = 224 / 255.0 / (2 * (1 - kb)), vs = 224 / 255.0 / (2 * (1 - kr));
        int ur = (int)(-kr * us * 1024), ug = (int)(-kg * us * 1024), ub = (int)((1 - kb) * us * 1024);
        int vr = (int)((1 - kr) * vs * 1024), vg = (int)(-kg * vs * 1024), vb = (int)(-kb * vs * 1024);
        Parallel.For(0, h, y =>
        {
            int o = y * w * 4, row = y * w;
            for (int x = 0; x < w; x++, o += 4)
                nv[row + x] = Clamp(((yr * px[o + 2] + yg * px[o + 1] + yb * px[o] + 512) >> 10) + 16);
        });
        int uvBase = w * h;
        Parallel.For(0, h / 2, cy =>
        {
            for (int cx = 0; cx < w / 2; cx++)
            {
                int r = 0, g = 0, b = 0;
                for (int j = 0; j < 2; j++)
                    for (int i = 0; i < 2; i++)
                    {
                        int o = ((cy * 2 + j) * w + cx * 2 + i) * 4;
                        b += px[o]; g += px[o + 1]; r += px[o + 2];
                    }
                r >>= 2; g >>= 2; b >>= 2;
                int at = uvBase + cy * w + cx * 2;
                nv[at] = Clamp(((ur * r + ug * g + ub * b + 512) >> 10) + 128);
                nv[at + 1] = Clamp(((vr * r + vg * g + vb * b + 512) >> 10) + 128);
            }
        });
        return nv;
    }

    private static byte Clamp(int v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
}
