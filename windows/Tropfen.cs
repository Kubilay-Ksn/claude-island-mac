// Start: Die Island setzt sich aus Glastropfen zusammen.  Beenden: Sie fällt als Tropfen bis an den unteren Bildschirmrand und zerplatzt.
// Die Tropfen sind dasselbe klare Glas wie in Prisma.cs: Sie brechen live, was wirklich hinter ihnen liegt.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using WF = System.Windows.Forms;

namespace ClaudeIsland
{
    // Rechteck mit runden Ecken; ein Tropfen ist der Sonderfall B = H = 2R.  Mitte, Maße in Bildschirmpunkten.
    struct Blase { public float X, Y, B, H, R; public Blase(double x, double y, double b, double h, double r) { X = (float)x; Y = (float)y; B = (float)b; H = (float)h; R = (float)Math.Max(.5, Math.Min(r, Math.Min(b, h) / 2)); } }

    // Reine Rechnung, ohne Windows
    static class Tropfenlauf
    {
        public const double Startdauer = 1.75, PilleBreite = 200, PilleHoehe = 34;
        static double Weich(double v, double b, double t) { t = Math.Max(0, Math.Min(1, (t - v) / (b - v))); return t * t * (3 - 2 * t); }

        // x, y: Mitte der fertigen Pille
        public static List<Blase> Sammeln(double t, double x, double y, double k)
        {
            var l = new List<Blase>(); var z = new Random(7); const int n = 18; double voll = 0, ruck = 0;
            for (int i = 0; i < n; i++)
            {
                double seite = i % 2 == 0 ? -1 : 1, sx = seite * (40 + z.NextDouble() * 190), sy = 35 + z.NextDouble() * 165, r = 7 + z.NextDouble() * 11, ziel = (z.NextDouble() - .5) * 110, ab = i * .045 + z.NextDouble() * .04, dreh = seite * (20 + z.NextDouble() * 45), s = (t - ab) / .8;
                if (s <= 0) continue;
                if (s >= 1) { voll += 1.0 / n; double seit = t - ab - .8; ruck += Math.Exp(-seit * 9) * Math.Sin(seit * 26) * .9; continue; }
                double e = s * s * (2.6 * s - 1.6) * .35 + s * s * s * .65, bogen = Math.Sin(Math.PI * s) * dreh, da = Math.Min(1, s * 5); da = da * (2 - da);
                l.Add(new Blase(x + (sx + (ziel - sx) * e) * k + bogen * k * .5, y + sy * (1 - e) * k + Math.Abs(bogen) * k * .25, 2 * r * da * k, 2 * r * da * (1 + .35 * e * (1 - e)) * k, r * da * k));
            }
            if (voll > 0)
            {
                double w = Weich(0, 1, Math.Min(1, voll * 1.05)), ende = Weich(Startdauer - .25, Startdauer, t); ruck *= 1 - ende;
                double b = 22 + (PilleBreite - 22) * w, h = 22 + (PilleHoehe - 22) * Math.Min(1, w * 1.6); l.Insert(0, new Blase(x, y, (b + ruck * 5) * k, (h - ruck * 2) * k, 99 * k));
            }
            return l;
        }

        // Fall ab der jetzigen Pille (Mitte x, y; Maße b, h, r) bis zum Boden.  null = vorbei
        public static List<Blase> Fallen(double t, double x, double y, double b, double h, double r, double boden, double k)
        {
            const double hol = .26, fall = .62; var l = new List<Blase>(); double dick = 46 * k, unten = boden - dick * .5;
            if (t < hol + fall)
            {
                // erst zusammenziehen und kurz nach oben ausholen, dann fallen und dabei länger werden
                double m = Weich(0, hol + .16, t), hoch = Math.Sin(Math.PI * Math.Min(1, t / hol)) * -7 * k, f = Math.Max(0, t - hol) / fall, yy = y + hoch + (unten - y) * f * f, zug = 1 + .55 * f;
                l.Add(new Blase(x, yy, b + (dick * 1.12 / zug - b) * m, h + (dick * zug - h) * m, r + (dick - r) * m));
                if (f > .12) for (int i = 1; i < 4; i++) { double g = f - .055 * i; if (g > 0) l.Add(new Blase(x + Math.Sin(i * 2.4 + 1) * 5 * k, y + (unten - y) * g * g - dick * .35 * i, (13 - 3 * i) * k, (15 - 3 * i) * k, 9 * k)); }
                return l;
            }
            double p = t - hol - fall; if (p > 1.25) return null;
            double flach = Math.Exp(-p * 7), breit = 60 + 210 * (1 - Math.Exp(-p * 9)), hh = (46 * flach + 7) * (1 - Weich(.35, 1.0, p)); if (hh > .8) l.Add(new Blase(x, boden - hh * k * .3, breit * (1 - .35 * Weich(.45, 1.0, p)) * k, hh * k, 99 * k));
            var z = new Random(11);
            for (int i = 0; i < 30; i++)
            {
                double w = Math.PI * (.1 + .8 * (i + z.NextDouble()) / 30), v = 300 + z.NextDouble() * 720, gr = 3.2 + z.NextDouble() * z.NextDouble() * 13, vx = Math.Cos(w) * v * .75, vy = Math.Sin(w) * v; gr *= 1 - Weich(.75, 1.2, p);
                double py = boden - 6 * k - (vy * p - 1150 * p * p) * k; if (gr < .6 || py > boden + gr * k) continue;
                double tempo = Math.Min(1.35, 1 + Math.Abs(vy - 2300 * p) / 2600); l.Add(new Blase(x + vx * p * k, py, 2 * gr / Math.Sqrt(tempo) * k, 2 * gr * tempo * k, gr * k));
            }
            return l;
        }

        public static void Kasten(List<Blase> l, float luft, out int x, out int y, out int b, out int h)
        {
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f; foreach (var a in l) { x0 = Math.Min(x0, a.X - a.B / 2); x1 = Math.Max(x1, a.X + a.B / 2); y0 = Math.Min(y0, a.Y - a.H / 2); y1 = Math.Max(y1, a.Y + a.H / 2); }
            x = (int)Math.Floor(x0 - luft); y = (int)Math.Floor(y0 - luft); b = (int)Math.Ceiling(x1 + luft) - x; h = (int)Math.Ceiling(y1 + luft) - y;
        }

        // Wie Brechung.Zeichne, aber für viele Tropfen, die ineinanderfließen.  zx, zy: Ecke der Zielfläche auf dem Bildschirm
        public static void Zeichne(int[] q, int qb, int qh, int ox, int oy, int[] z, int zb, int zh, int zx, int zy, List<Blase> l, float k)
        {
            const int K = 16; float fliess = 13 * k, luft = Brechung.Luft * k; var nah = new Blase[l.Count];
            for (int kj = 0; kj < zh; kj += K) for (int ki = 0; ki < zb; ki += K)
            {
                int n = 0; float mx = zx + ki + K / 2, my = zy + kj + K / 2; foreach (var a in l) if (Math.Abs(mx - a.X) < a.B / 2 + luft + fliess + K && Math.Abs(my - a.Y) < a.H / 2 + luft + fliess + K) nah[n++] = a;
                for (int j = kj; j < Math.Min(zh, kj + K); j++) for (int i = ki; i < Math.Min(zb, ki + K); i++)
                {
                    float d = -1e9f, nx = 0, ny = 0, gross = 0;
                    for (int c = 0; c < n; c++)
                    {
                        var a = nah[c]; float px = zx + i + .5f - a.X, py = zy + j + .5f - a.Y, qx = Math.Abs(px) - a.B / 2 + a.R, qy = Math.Abs(py) - a.H / 2 + a.R, dd, ax = 0, ay = 0;
                        if (qx > 0 && qy > 0) { float w = (float)Math.Sqrt(qx * qx + qy * qy); dd = a.R - w; ax = (px < 0 ? -qx : qx) / w; ay = (py < 0 ? -qy : qy) / w; } else if (qx > qy) { dd = a.R - qx; ax = px < 0 ? -1 : 1; } else { dd = a.R - qy; ay = py < 0 ? -1 : 1; }
                        if (c == 0) { d = dd; nx = ax; ny = ay; gross = a.R; continue; }
                        // weiches Verschmelzen, bei kleinen Tropfen enger
                        float f = Math.Min(fliess, (gross + a.R) * .7f), m = .5f + .5f * (dd - d) / f; m = m < 0 ? 0 : m > 1 ? 1 : m;
                        d += (dd - d) * m + f * m * (1 - m) * .5f; nx += (ax - nx) * m; ny += (ay - ny) * m; gross += (a.R - gross) * m;
                    }
                    int o = j * zb + i; if (n == 0 || d < -luft) { z[o] = 0; continue; }
                    float dick = Math.Max(1.5f, Math.Min(15 * k, gross * .9f)); if (d >= dick) { z[o] = 0x08080808; continue; }
                    float len = (float)Math.Sqrt(nx * nx + ny * ny); if (len > .01f) { nx /= len; ny /= len; }
                    z[o] = Brechung.Kante(q, qb, qh, i + .5f - ox, j + .5f - oy, d, nx, ny, dick, Math.Min(25 * k, dick * 2.1f), k, .03f, 255, 255, 255);
                }
            }
        }
    }

    class Tropfen : WF.NativeWindow
    {
        public string Fehler; public int Bilder; public double Dauer;
        public Tropfen()
        {
            CreateHandle(new WF.CreateParams { Caption = "", Style = unchecked((int)0x80000000), ExStyle = 0x08000000 | 0x00080000 | 0x80 | 0x20 | 0x8, Width = 10, Height = 10 });
            Prisma.SetWindowDisplayAffinity(Handle, 0x11);
        }

        // bild(t) liefert die Tropfen oder null am Ende.  fertig läuft in diesem Faden, danach bleibt das letzte Bild noch kurz stehen.
        public void Spiele(Func<double, List<Blase>> bild, float k, Action fertig, int nachklang)
        {
            Prisma.ShowWindow(Handle, 4); SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);
            new Thread(() =>
            {
                try { Lauf(bild, k); } catch (Exception ex) { Fehler = ex.Message; }
                fertig(); if (nachklang > 0) Thread.Sleep(nachklang); Prisma.ShowWindow(Handle, 0);
            }) { IsBackground = true, Name = "Tropfen", Priority = ThreadPriority.AboveNormal }.Start();
        }

        void Lauf(Func<double, List<Blase>> bild, float k)
        {
            var quelle = new Prisma.Flaeche(); var ziel = new Prisma.Flaeche(); int[] q = null, z = null; var uhr = System.Diagnostics.Stopwatch.StartNew(); var schirm = WF.Screen.PrimaryScreen.Bounds; int weit = (int)Math.Ceiling(36 * k);
            try
            {
                while (true)
                {
                    var l = bild(uhr.Elapsed.TotalSeconds); if (l == null) break; if (l.Count == 0) { Thread.Sleep(8); continue; }
                    int x, y, b, h; Tropfenlauf.Kasten(l, Brechung.Luft * k + 2, out x, out y, out b, out h);
                    int x1 = Math.Min(schirm.Right, x + b), y1 = Math.Min(schirm.Bottom, y + h); x = Math.Max(schirm.Left, x); y = Math.Max(schirm.Top, y); b = x1 - x; h = y1 - y; if (b < 2 || h < 2) { Thread.Sleep(8); continue; }
                    int qx = Math.Max(schirm.Left, x - weit), qy = Math.Max(schirm.Top, y - weit), qb = Math.Min(schirm.Right, x + b + weit) - qx, qh = Math.Min(schirm.Bottom, y + h + weit) - qy;
                    quelle.Groesse(qb, qh); IntPtr dc = Prisma.GetDC(IntPtr.Zero); bool ok = Prisma.BitBlt(quelle.Dc, 0, 0, qb, qh, dc, qx, qy, 0x00CC0020); Prisma.ReleaseDC(IntPtr.Zero, dc); if (!ok) throw new Exception("Bildschirm nicht lesbar");
                    Prisma.GdiFlush(); if (q == null || q.Length < qb * qh) q = new int[qb * qh]; Marshal.Copy(quelle.Bits, q, 0, qb * qh);
                    if (z == null || z.Length < b * h) z = new int[b * h]; Tropfenlauf.Zeichne(q, qb, qh, qx - x, qy - y, z, b, h, x, y, l, k);
                    ziel.Groesse(b, h); Marshal.Copy(z, 0, ziel.Bits, b * h);
                    var wo = new Prisma.PUNKT { X = x, Y = y }; var gross = new Prisma.PUNKT { X = b, Y = h }; var null_ = new Prisma.PUNKT(); var misch = new Prisma.MISCH { Alpha = 255, Format = 1 };
                    Prisma.UpdateLayeredWindow(Handle, IntPtr.Zero, ref wo, ref gross, ziel.Dc, ref null_, 0, ref misch, 2); Bilder++; DwmFlush();
                }
            }
            finally { Dauer = uhr.Elapsed.TotalSeconds; quelle.Weg(); ziel.Weg(); }
        }
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr n, int x, int y, int b, int hh, uint f);
    }
}
