// Prism Wrap Glass: klares Glas ohne Milch. Die Mitte ist wirklich durchsichtig, nur die Kante bricht das Bild dahinter.
// Dafür liest ein eigener Faden laufend den Bildschirm rund um die Pille, ohne die Island selbst, und biegt ihn in die Kante, je Farbe
// etwas anders. Daher kommen die Regenbogensäume. Die Bilder bleiben im Arbeitsspeicher und werden nirgends abgelegt.
// Preis dafür: In Bildschirmfotos und Aufnahmen ist die Island in diesem Stil nicht zu sehen.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using WF = System.Windows.Forms;

namespace ClaudeIsland
{
    // Reine Rechnung, ohne Windows
    static class Brechung
    {
        public const float Luft = 8;      // Platz um die Pille für den Schatten
        public static float Reichweite(float k) { return 34 * k; }

        // q: Bildschirm, dessen Ecke bei (ox, oy) der Zielfläche liegt.  z: Zielfläche, vormultipliziert.  x..r: Pille in der Zielfläche.
        public static void Zeichne(int[] q, int qb, int qh, int ox, int oy, int[] z, int zb, int zh, float x, float y, float b, float h, float r, float k, float ton, bool hell)
        {
            float cx = x + b / 2, cy = y + h / 2, ex = b / 2 - r, ey = h / 2 - r, dick = Math.Min(13 * k, Math.Min(r * .82f, h * .27f)), weit = 25 * k, luft = Luft * k;
            float tr = hell ? 255 : 12, tg = hell ? 255 : 12, tb = hell ? 255 : 16; int mitte = Punkt(ton, tr * ton, tg * ton, tb * ton);
            for (int j = 0; j < zh; j++)
            {
                float py = j + .5f - cy, qy = Math.Abs(py) - ey;
                for (int i = 0; i < zb; i++)
                {
                    float px = i + .5f - cx, qx = Math.Abs(px) - ex, nx = 0, ny = 0, d;
                    if (qx > 0 && qy > 0) { float l = (float)Math.Sqrt(qx * qx + qy * qy); d = r - l; if (l > .001f) { nx = (px < 0 ? -qx : qx) / l; ny = (py < 0 ? -qy : qy) / l; } }
                    else if (qx > qy) { d = r - qx; nx = px < 0 ? -1 : 1; } else { d = r - qy; ny = py < 0 ? -1 : 1; }
                    int o = j * zb + i;
                    if (d >= dick) { z[o] = mitte; continue; } if (d <= -luft) { z[o] = 0; continue; }
                    z[o] = Kante(q, qb, qh, i + .5f - ox, j + .5f - oy, d, nx, ny, dick, weit, k, ton, tr, tg, tb);
                }
            }
        }

        // Ein Bildpunkt in Randnähe: d = Abstand nach innen, n = Richtung nach außen
        public static int Kante(int[] q, int qb, int qh, float gx, float gy, float d, float nx, float ny, float dick, float weit, float k, float ton, float tr, float tg, float tb)
        {
            float wand = Math.Min(2.1f * k, dick * .25f), luft = Luft * k;
            // Weicher Schatten außen, damit sich die Pille auch auf Weiß abhebt
            float s = d > 0 ? 0 : 1 + d / luft; s = s <= 0 ? 0 : s * s * .2f;
            if (d <= -.5f) return Punkt(s, 0, 0, 0);

            float dd = Math.Max(0, d), u = dd / dick, v = 1 - u, bieg = weit * v * v * (.35f + .65f * v), R, G, B, breit = weit / dick * v * .6f;
            if (dd < wand)      // Glaswand: spiegelt das Innere, wie der doppelte Rand einer Blase
            {
                float w = -(wand * 2 + (wand - dd) * 5); R = Hole(q, qb, qh, gx + nx * w * .7f, gy + ny * w * .7f, 16); G = Hole(q, qb, qh, gx + nx * w, gy + ny * w, 8); B = Hole(q, qb, qh, gx + nx * w * 1.4f, gy + ny * w * 1.4f, 0);
                float m = dd / wand; m *= m;
                R += (Weich(q, qb, qh, gx, gy, nx, ny, bieg * .7f, breit, 16) - R) * m; G += (Weich(q, qb, qh, gx, gy, nx, ny, bieg, breit, 8) - G) * m; B += (Weich(q, qb, qh, gx, gy, nx, ny, bieg * 1.36f, breit, 0) - B) * m;
            }
            else { R = Weich(q, qb, qh, gx, gy, nx, ny, bieg * .7f, breit, 16); G = Weich(q, qb, qh, gx, gy, nx, ny, bieg, breit, 8); B = Weich(q, qb, qh, gx, gy, nx, ny, bieg * 1.36f, breit, 0); }

            // Die Farben des Desktops leuchten in der Kante kräftiger
            float grau = R * .3f + G * .59f + B * .11f, satt = 1 + .45f * v; R = grau + (R - grau) * satt; G = grau + (G - grau) * satt; B = grau + (B - grau) * satt;
            // Dickes Glas ist an der Flanke etwas dunkler
            float flanke = 1 - .22f * 4 * u * v * v; R *= flanke; G *= flanke; B *= flanke;

            // Licht: oben links und schwächer unten rechts, nach Farben aufgefächert und vom Desktop mitgefärbt
            float licht = -(nx * .5f + ny * .866f), a = licht > 0 ? licht : -licht * .75f; a = a * a; float kraft = a * (120 + grau * .5f), t = d / k;
            float quer = nx * .82f - ny * .57f, bogen = quer * quer; bogen = bogen * bogen * bogen * (150 + grau * .4f) * Math.Min(1, dick / (9 * k));
            R += kraft * Glocke(t - 1.0f, 1.1f) + bogen * Glocke(t - 4.4f, 1.1f); G += kraft * Glocke(t - 2.0f, 1.1f) + bogen * Glocke(t - 5.7f, 1.1f); B += kraft * Glocke(t - 3.2f, 1.3f) + bogen * Glocke(t - 7.1f, 1.3f);
            // feine helle Linie ganz außen
            float saum = Glocke(t - .5f, .55f) * (26 + 60 * a); R += saum; G += saum; B += saum;

            float f = ton * u * u * (3 - 2 * u); R += (tr - R) * f; G += (tg - G) * f; B += (tb - B) * f;
            float voll = d >= .5f ? 1 : d + .5f, alles = voll + (1 - voll) * s;
            // Zur Mitte hin geht das gebrochene Bild ohne Naht in echte Durchsicht über
            float weich = u > .8f ? (1 - u) * 5 : 1; if (weich < 1) { float ar = ton + (1 - ton) * weich; return Punkt(ar, R * weich + tr * ton * (1 - weich), G * weich + tg * ton * (1 - weich), B * weich + tb * ton * (1 - weich)); }
            return Punkt(alles, R * voll, G * voll, B * voll);
        }

        // Die Kante staucht das Bild: über die gestauchte Strecke mitteln, sonst grieselt feiner Text
        static float Weich(int[] q, int b, int h, float x, float y, float nx, float ny, float s, float breit, int kanal)
        {
            float a = s - breit, c = s + breit; return (Hole(q, b, h, x + nx * a, y + ny * a, kanal) + 2 * Hole(q, b, h, x + nx * s, y + ny * s, kanal) + Hole(q, b, h, x + nx * c, y + ny * c, kanal)) * .25f;
        }
        static float Glocke(float x, float b) { x /= b; x = 1 + x * x; return 1 / (x * x); }
        static int Punkt(float a, float r, float g, float b)
        {
            int A = (int)(a * 255 + .5f), R = (int)(r + .5f), G = (int)(g + .5f), B = (int)(b + .5f);
            return A << 24 | (R < 0 ? 0 : R > A ? A : R) << 16 | (G < 0 ? 0 : G > A ? A : G) << 8 | (B < 0 ? 0 : B > A ? A : B);
        }
        static int Spiegel(int i, int n) { if (i < 0) i = -1 - i; if (i >= n) i = 2 * n - 1 - i; return i < 0 ? 0 : i >= n ? n - 1 : i; }      // am Bildschirmrand
        static float Hole(int[] q, int b, int h, float x, float y, int kanal)
        {
            x -= .5f; y -= .5f; int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y); float fx = x - x0, fy = y - y0;
            int xa = Spiegel(x0, b), xb = Spiegel(x0 + 1, b), ya = Spiegel(y0, h) * b, yb = Spiegel(y0 + 1, h) * b;
            float o = (q[ya + xa] >> kanal & 255) * (1 - fx) + (q[ya + xb] >> kanal & 255) * fx, u = (q[yb + xa] >> kanal & 255) * (1 - fx) + (q[yb + xb] >> kanal & 255) * fx;
            return o + (u - o) * fy;
        }

        static int Helle(int p) { return ((p >> 16 & 255) * 77 + (p >> 8 & 255) * 150 + (p & 255) * 29) >> 8; }
        // So durchsichtig wie möglich, aber lesbar: genau so viel Tönung, wie die Schrift über diesem Hintergrund braucht. Wählt auch helle oder dunkle Schrift.
        public static float Toenung(int[] q, int qb, int qh, int x, int y, int b, int h, ref bool hell)
        {
            var zahl = new int[256]; int n = 0, wirr = 0, sx = Math.Max(1, b / 90), sy = Math.Max(1, h / 40);
            for (int j = Math.Max(0, y); j < Math.Min(qh, y + h); j += sy) for (int i = Math.Max(0, x); i < Math.Min(qb, x + b); i += sx) { int l = Helle(q[j * qb + i]); zahl[l]++; n++; if (i + 2 < qb && Math.Abs(l - Helle(q[j * qb + i + 2])) > 50) wirr++; }
            if (n == 0) return .3f;
            int summe = 0, unten = -1, oben = 255; for (int i = 0; i < 256; i++) { summe += zahl[i]; if (unten < 0 && summe > n * .08) unten = i; if (summe >= n * .92) { oben = i; break; } }
            const float dunkelZiel = .43f, hellZiel = .63f; float o = oben / 255f, u = unten / 255f;
            float dunkel = o <= dunkelZiel ? 0 : 1 - (dunkelZiel - .05f) / (o - .05f), licht = u >= hellZiel ? 0 : (hellZiel - u) / (1 - u);
            if (hell ? dunkel + .12f < licht : licht + .12f < dunkel) hell = !hell;      // nicht hin und her springen
            // Liegt Text dahinter, stören dessen Buchstaben auch bei passender Helligkeit: dann dichter, auf großen Flächen mehr als in der kleinen Pille
            float unruhe = Math.Min(1, Math.Max(0, (float)wirr / n - .015f) * 16), dicht = h * 3 > b ? .8f : .64f;
            return Math.Max(.05f, Math.Max(Math.Min(.62f, hell ? licht : dunkel), unruhe * dicht));
        }
    }

    class Prisma : WF.NativeWindow
    {
        readonly object schloss = new object(); readonly AutoResetEvent wecker = new AutoResetEvent(false);
        float[] form; int ortX = int.MinValue, ortY; bool sichtbar, neu; volatile bool ende; bool ausgenommen; IntPtr island;
        int[] letztes; int lx, ly, lb, lh;      // zuletzt gezeichnetes Bild, für die Testbilder
        public volatile bool Hell; public volatile bool Kaputt; public string Fehler; public Action Gewechselt;
        public int Bilder, Runden; public double Rechenzeit;

        public Prisma(IntPtr dahinter)
        {
            CreateHandle(new WF.CreateParams { Caption = "", Parent = dahinter, Style = unchecked((int)0x80000000), ExStyle = 0x08000000 | 0x00080000 | 0x80 | 0x20 | 0x8, Width = 10, Height = 10 });
            new Thread(Lauf) { IsBackground = true, Name = "Prisma" }.Start();
        }

        // Island und Kante aus dem gelesenen Bild heraushalten, sonst spiegelt sich das Glas in sich selbst
        public bool Nimm(IntPtr fenster, bool an)
        {
            island = fenster; uint art = an ? 0x11u : 0u;
            ausgenommen = SetWindowDisplayAffinity(Handle, art) & SetWindowDisplayAffinity(island, art) && an;
            if (an && !ausgenommen) { Fehler = "Ausnehmen geht nicht: " + Marshal.GetLastWin32Error(); Kaputt = true; }
            return ausgenommen;
        }
        public void Zeige(bool an)
        {
            lock (schloss) { if (an == sichtbar) return; sichtbar = an; neu = true; }
            ShowWindow(Handle, an ? 4 : 0); wecker.Set();
        }
        // Das Fenster sitzt fest an der Island und wird nur von hier bewegt, nie vom Zeichenfaden. So bleiben Glas und Schrift beim Ziehen zusammen.
        public void Ort(int x, int y, bool schonBewegt)
        {
            lock (schloss) { if (x == ortX && y == ortY) return; ortX = x; ortY = y; neu = true; }
            if (!schonBewegt) SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x0015); wecker.Set();
        }
        // Pille innerhalb des Fensters, breite = feste Fensterbreite
        public void Form(float x, float y, float b, float h, float r, float deckkraft, float k, int breite)
        {
            lock (schloss) { form = new[] { x, y, Math.Max(2, b), Math.Max(2, h), Math.Max(1, Math.Min(r, Math.Min(b, h) / 2)), deckkraft, k, breite }; neu = true; }
            wecker.Set();
        }
        public int[] Letztes(out int x, out int y, out int b, out int h) { lock (schloss) { x = lx; y = ly; b = lb; h = lh; return letztes == null ? null : (int[])letztes.Clone(); } }
        public void Neustart() { Kaputt = false; Fehler = null; }      // nach einem Fehler beim nächsten Umschalten neu versuchen
        public void Schluss() { ende = true; wecker.Set(); }

        void Lauf()
        {
            var quelle = new Flaeche(); var ziel = new Flaeche(); int[] q = null, alt = null, z = null; int ruhe = 0, ox = 0, oy = 0; float ton = -1; bool hell = false, erst = true; int pech = 0;
            while (!ende)
            {
                bool an; lock (schloss) an = sichtbar && form != null && !Kaputt;
                if (!an) { ton = -1; erst = true; wecker.WaitOne(); continue; }
                // Bewegt sich dahinter nichts, reicht seltener nachsehen
                wecker.WaitOne(ruhe < 30 ? 33 : ruhe < 90 ? 66 : 125);
                float[] f; bool bewegt; lock (schloss) { if (!sichtbar || form == null || ortX == int.MinValue) continue; f = (float[])form.Clone(); f[0] += ortX; f[1] += ortY; ox = ortX; oy = ortY; bewegt = neu; neu = false; }
                try
                {
                    float k = f[6], luft = Brechung.Luft * k; int weit = (int)Math.Ceiling(Brechung.Reichweite(k)); Runden++;
                    int zx = ox, zy = oy, zb = (int)f[7], zh = (int)Math.Ceiling(f[1] + f[3] + luft) - zy; if (zh < 2) continue;
                    int px = (int)Math.Floor(f[0] - luft), pb = (int)Math.Ceiling(f[0] + f[2] + luft) - px;
                    var schirm = WF.Screen.PrimaryScreen.Bounds;
                    int qx = Math.Max(schirm.Left, px - weit), qy = Math.Max(schirm.Top, (int)f[1] - weit), qb = Math.Min(schirm.Right, px + pb + weit) - qx, qh = Math.Min(schirm.Bottom, zy + zh + weit) - qy;
                    if (qb < 4 || qh < 4) continue;      // noch über dem Bildschirmrand
                    quelle.Groesse(qb, qh); IntPtr dc = GetDC(IntPtr.Zero); bool ok = BitBlt(quelle.Dc, 0, 0, qb, qh, dc, qx, qy, 0x00CC0020); ReleaseDC(IntPtr.Zero, dc);
                    if (!ok) { ruhe = 90; if (++pech > 40) throw new Exception("Bildschirm nicht lesbar"); continue; }      // etwa bei gesperrtem Bildschirm
                    pech = 0; GdiFlush(); if (q == null || q.Length != qb * qh) { q = new int[qb * qh]; alt = null; } Marshal.Copy(quelle.Bits, q, 0, q.Length);
                    bool gleich = alt != null && Gleich(q, alt);
                    if (!gleich) { if (alt == null) alt = new int[q.Length]; Buffer.BlockCopy(q, 0, alt, 0, q.Length * 4); }

                    bool war = hell; float soll = Brechung.Toenung(q, qb, qh, (int)f[0] - qx, (int)f[1] - qy, (int)f[2], (int)f[3], ref hell);
                    if (hell != Hell || erst) { Hell = hell; if (Gewechselt != null) Gewechselt(); }
                    if (ton < 0 || erst || war != hell) ton = soll; float schritt = soll - ton; bool gleitet = Math.Abs(schritt) > .008f; ton = gleitet ? ton + schritt * .22f : ton; erst = false;
                    if (gleich && !bewegt && !gleitet) { ruhe++; continue; }
                    ruhe = 0;

                    var uhr = System.Diagnostics.Stopwatch.StartNew();
                    if (z == null || z.Length != zb * zh) z = new int[zb * zh];
                    Brechung.Zeichne(q, qb, qh, qx - zx, qy - zy, z, zb, zh, f[0] - zx, f[1] - zy, f[2], f[3], f[4], k, ton, hell);
                    ziel.Groesse(zb, zh); Marshal.Copy(z, 0, ziel.Bits, z.Length);
                    var gross = new PUNKT { X = zb, Y = zh }; var null_ = new PUNKT(); var misch = new MISCH { Alpha = (byte)(Math.Max(0, Math.Min(1, f[5])) * 255), Format = 1 };
                    if (!UpdateLayeredWindowOhneOrt(Handle, IntPtr.Zero, IntPtr.Zero, ref gross, ziel.Dc, ref null_, 0, ref misch, 2) && !ende) throw new Exception("Zeichnen: " + Marshal.GetLastWin32Error());
                    Bilder++; Rechenzeit += uhr.Elapsed.TotalMilliseconds;
                    lock (schloss) { if (letztes == null || letztes.Length != z.Length) letztes = new int[z.Length]; Buffer.BlockCopy(z, 0, letztes, 0, z.Length * 4); lx = zx; ly = zy; lb = zb; lh = zh; }
                }
                catch (Exception ex) { Fehler = ex.Message; Kaputt = true; if (Gewechselt != null) Gewechselt(); }
            }
            quelle.Weg(); ziel.Weg();
        }

        static bool Gleich(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++) if (((a[i] ^ b[i]) & 0xFFFFFF) != 0) return false; return true;
        }

        // Bildspeicher, in den Windows direkt zeichnen kann
        internal class Flaeche
        {
            public IntPtr Dc, Bits; IntPtr bild, vorher; int b, h;
            public void Groesse(int nb, int nh)
            {
                if (nb == b && nh == h) return; Weg(); b = nb; h = nh; Dc = CreateCompatibleDC(IntPtr.Zero);
                var k = new KOPF { Groesse = 40, B = nb, H = -nh, Ebenen = 1, Tiefe = 32 }; bild = CreateDIBSection(Dc, ref k, 0, out Bits, IntPtr.Zero, 0);
                if (bild == IntPtr.Zero) { b = h = 0; throw new Exception("Kein Bildspeicher"); } vorher = SelectObject(Dc, bild);
            }
            public void Weg() { if (Dc == IntPtr.Zero) return; if (bild != IntPtr.Zero) { SelectObject(Dc, vorher); DeleteObject(bild); } DeleteDC(Dc); Dc = bild = IntPtr.Zero; b = h = 0; }
        }

        [StructLayout(LayoutKind.Sequential)] internal struct PUNKT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] internal struct MISCH { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct KOPF { public int Groesse, B, H; public short Ebenen, Tiefe; public int Art, Laenge, Px, Py, Farben, Wichtig; }
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dc, ref PUNKT wo, ref PUNKT gross, IntPtr q, ref PUNKT qp, int farbe, ref MISCH m, int art);
        [DllImport("user32.dll", SetLastError = true, EntryPoint = "UpdateLayeredWindow")] static extern bool UpdateLayeredWindowOhneOrt(IntPtr h, IntPtr dc, IntPtr wo, ref PUNKT gross, IntPtr q, ref PUNKT qp, int farbe, ref MISCH m, int art);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr n, int x, int y, int b, int hh, uint f);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern bool BitBlt(IntPtr z, int x, int y, int b, int h, IntPtr q, int qx, int qy, uint op);
        [DllImport("gdi32.dll")] internal static extern bool GdiFlush();
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref KOPF k, uint art, out IntPtr bits, IntPtr s, uint o);
    }
}
