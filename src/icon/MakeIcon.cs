// Draws app.ico (16/32/48/256): orange crosshair ring with a check mark on a dark rounded square.
// Only needed when the icon should change: build with make_icon.cmd, the result is ..\..\app.ico.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static readonly Color Bg = Color.FromArgb(0x1E, 0x1F, 0x22), Bg2 = Color.FromArgb(0x2B, 0x2D, 0x31);
    static readonly Color Orange = Color.FromArgb(0xF7, 0x93, 0x1E);

    static GraphicsPath Rounded(RectangleF r, float rad)
    {
        GraphicsPath p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    static Bitmap Draw(int s)
    {
        Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float k = s / 256f;
            RectangleF box = new RectangleF(4 * k, 4 * k, 248 * k, 248 * k);
            using (GraphicsPath bgp = Rounded(box, 44 * k))
            using (LinearGradientBrush lg = new LinearGradientBrush(box, Bg2, Bg, 90f))
            {
                g.FillPath(lg, bgp);
                if (s >= 32) using (Pen edge = new Pen(Color.FromArgb(90, Orange), Math.Max(1f, 4 * k))) g.DrawPath(edge, bgp);
            }
            float c = 128 * k, R = (s <= 16 ? 84 : 78) * k;
            float w = Math.Max(1.6f, (s <= 16 ? 26 : 18) * k);
            using (Pen ring = new Pen(Orange, w))
            {
                g.DrawEllipse(ring, c - R, c - R, 2 * R, 2 * R);
                if (s >= 32)
                {
                    float a = R - 10 * k, b = R + 26 * k;   // crosshair ticks through the ring
                    g.DrawLine(ring, c, c - a, c, c - b); g.DrawLine(ring, c, c + a, c, c + b);
                    g.DrawLine(ring, c - a, c, c - b, c); g.DrawLine(ring, c + a, c, c + b, c);
                }
            }
            using (Pen chk = new Pen(Color.FromArgb(0xF2, 0xF2, 0xF2), Math.Max(2f, (s <= 16 ? 30 : 24) * k)))
            {
                chk.StartCap = LineCap.Round; chk.EndCap = LineCap.Round; chk.LineJoin = LineJoin.Round;
                g.DrawLines(chk, new PointF[] { new PointF(c - 36 * k, c + 2 * k), new PointF(c - 10 * k, c + 28 * k), new PointF(c + 40 * k, c - 26 * k) });
            }
        }
        return bmp;
    }

    // 32 bpp DIB entry (BITMAPINFOHEADER + bottom-up BGRA + AND mask) for the small sizes, PNG for 256.
    static byte[] Dib(Bitmap b)
    {
        int s = b.Width; MemoryStream m = new MemoryStream(); BinaryWriter w = new BinaryWriter(m);
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = s - 1; y >= 0; y--) for (int x = 0; x < s; x++) { Color c = b.GetPixel(x, y); w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A); }
        int stride = ((s + 31) / 32) * 4;
        for (int y = s - 1; y >= 0; y--)
        {
            byte[] row = new byte[stride];
            for (int x = 0; x < s; x++) if (b.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }
        return m.ToArray();
    }

    static void Main(string[] a)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 256 };
        byte[][] data = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
            using (Bitmap b = Draw(sizes[i]))
            {
                if (sizes[i] == 256) { MemoryStream ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); data[i] = ms.ToArray(); b.Save(a[1]); }
                else data[i] = Dib(b);
            }
        using (BinaryWriter w = new BinaryWriter(File.Create(a[0])))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int off = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                w.Write(data[i].Length); w.Write(off); off += data[i].Length;
            }
            foreach (byte[] d in data) w.Write(d);
        }
    }
}
