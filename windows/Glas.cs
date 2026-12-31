// Echtes Milchglas: Ein eigenes, klick-durchlässiges Fenster liegt genau hinter der Pille. Windows selbst (DWM) zeichnet darin
// live weich, was dahinter liegt. Hier wird nichts abfotografiert oder nachgemalt.
// Im Energiesparmodus, auf Akku oder ohne "Transparenzeffekte" schaltet Windows das teils ab. Dann bleibt das Fenster aus und die Pille ist
// einfach durchsichtig getönt.
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace ClaudeIsland
{
    class Glas : WF.NativeWindow
    {
        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopInterop { void CreateDesktopWindowTarget(IntPtr h, [MarshalAs(UnmanagedType.Bool)] bool oben, out IntPtr ziel); void EnsureOnThread(int id); }

        readonly Compositor c; readonly DesktopWindowTarget ziel; readonly SpriteVisual scheibe, toenung;
        readonly CompositionRoundedRectangleGeometry form; readonly CompositionColorBrush farbe; bool sichtbar;

        public Glas()
        {
            // oben, nicht in Alt+Tab, nie aktiv, Klicks gehen durch
            CreateHandle(new WF.CreateParams { Caption = "", Style = unchecked((int)0x80000000), ExStyle = 0x00200000 | 0x08000000 | 0x00080000 | 0x80 | 0x20 | 0x8, Width = 10, Height = 10 });
            SetLayeredWindowAttributes(Handle, 0, 255, 2);
            int an = 1; DwmSetWindowAttribute(Handle, 17, ref an, 4);      // DWMWA_USE_HOSTBACKDROPBRUSH
            IntPtr q, z; CreateDispatcherQueueController(new Optionen { Groesse = 12, Faden = 2, Art = 0 }, out q);
            c = new Compositor(); ((IDesktopInterop)(object)c).CreateDesktopWindowTarget(Handle, false, out z);
            ziel = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(z); Marshal.Release(z);
            scheibe = c.CreateSpriteVisual(); scheibe.Brush = c.CreateHostBackdropBrush();
            form = c.CreateRoundedRectangleGeometry(); scheibe.Clip = c.CreateGeometricClip(form);
            farbe = c.CreateColorBrush(); toenung = c.CreateSpriteVisual(); toenung.Brush = farbe; scheibe.Children.InsertAtTop(toenung);
            var wurzel = c.CreateContainerVisual(); wurzel.Children.InsertAtTop(scheibe); ziel.Root = wurzel;
        }

        // Fenster in Bildschirmpunkten
        public void Fenster(int x, int y, int b, int h) { SetWindowPos(Handle, IntPtr.Zero, x, y, b, h, 0x0014); }
        public void Zeige(bool an) { if (an == sichtbar) return; sichtbar = an; ShowWindow(Handle, an ? 4 : 0); }

        // Pille innerhalb des Fensters
        public void Form(float x, float y, float b, float h, float r, float deckkraft)
        {
            var g = new Vector2(Math.Max(1, b), Math.Max(1, h));
            scheibe.Offset = new Vector3(x, y, 0); scheibe.Size = toenung.Size = form.Size = g;
            r = Math.Min(r, Math.Min(g.X, g.Y) / 2); form.CornerRadius = new Vector2(r, r); scheibe.Opacity = deckkraft;
        }

        // Nur ein Hauch Farbe, damit die Schrift Halt hat
        public void Ton(bool hell) { farbe.Color = hell ? Windows.UI.Color.FromArgb(20, 255, 255, 255) : Windows.UI.Color.FromArgb(28, 16, 16, 20); }

        // Zeichnet Windows gerade echtes Glas?
        public static bool Moeglich()
        {
            Strom s; if (GetSystemPowerStatus(out s) && s.Sparen == 1) return false;
            try { var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1); return !(v is int) || (int)v != 0; } catch { return true; }
        }

        // Wie hell ist es rund um die Pille? Nur für die Entscheidung helle oder dunkle Schrift.
        public static double Helligkeit(int x, int y, int b, int h, int luft)
        {
            double summe = 0; int n = 0;
            var streifen = new[] { new[] { x, y + h + luft / 3, b, luft / 2, 24, 1 }, new[] { x, Math.Max(0, y - luft), b, luft / 2, 24, 1 }, new[] { x - luft, y, luft / 2, h, 1, 8 }, new[] { x + b + luft / 2, y, luft / 2, h, 1, 8 } };
            foreach (var s in streifen)
            {
                var a = Aufnahme(s[0], s[1], Math.Max(1, s[2]), Math.Max(1, s[3]), s[4], s[5]); if (a == null) continue;
                for (int i = 0; i < a.Length; i += 4) { summe += a[i] * .114 + a[i + 1] * .587 + a[i + 2] * .299; n++; }
            }
            return n == 0 ? 0 : summe / n / 255;
        }

        // Auf Akku füllt Windows das Glas manchmal schwarz, ohne es zu melden. Daran erkennbar: innen links und rechts genau die
        // Tönung auf Schwarz, direkt daneben auf gleicher Höhe ist es aber hell.
        public static bool Tot(int x, int y, int b, int h, double k, bool hell)
        {
            int br = (int)(3 * k), hh = Math.Max(2, h / 3), my = y + h / 3, soll = hell ? 20 : 2;
            foreach (int ix in new[] { x + br, x + b - 2 * br })
            {
                var a = Aufnahme(ix, my, br, hh, br, hh); if (a == null) return false;
                for (int i = 0; i < a.Length; i++) if (i % 4 != 3 && Math.Abs(a[i] - soll) > 3) return false;
            }
            double aussen = 0; int luft = (int)(8 * k);
            foreach (int ax in new[] { x - luft - br, x + b + luft }) { var a = Aufnahme(Math.Max(0, ax), my, br, hh, 1, 1); if (a == null) return false; aussen = Math.Max(aussen, (a[0] + a[1] + a[2]) / 765.0); }
            return aussen > .25;
        }

        public static byte[] Aufnahme(int x, int y, int b, int h, int zb, int zh)
        {
            IntPtr schirm = GetDC(IntPtr.Zero); if (schirm == IntPtr.Zero) return null;
            try
            {
                using (var bmp = new SD.Bitmap(zb, zh, SD.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var g = SD.Graphics.FromImage(bmp))
                    {
                        var dc = g.GetHdc(); SetStretchBltMode(dc, 4); bool ok = StretchBlt(dc, 0, 0, zb, zh, schirm, x, y, b, h, 0x00CC0020); g.ReleaseHdc(dc);
                        if (!ok) return null;
                    }
                    var d = bmp.LockBits(new SD.Rectangle(0, 0, zb, zh), SD.Imaging.ImageLockMode.ReadOnly, SD.Imaging.PixelFormat.Format32bppRgb);
                    var a = new byte[zb * zh * 4]; Marshal.Copy(d.Scan0, a, 0, a.Length); bmp.UnlockBits(d); return a;
                }
            }
            finally { ReleaseDC(IntPtr.Zero, schirm); }
        }

        [StructLayout(LayoutKind.Sequential)] struct Optionen { public int Groesse, Faden, Art; }
        [StructLayout(LayoutKind.Sequential)] struct Strom { public byte Netz, Akku, Prozent, Sparen; public int Rest, Voll; }
        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(Optionen o, out IntPtr c);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Strom s);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int k, byte a, int f);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr n, int x, int y, int b, int hh, uint f);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr z, int x, int y, int b, int h, IntPtr q, int qx, int qy, int qb, int qh, uint op);
    }
}
