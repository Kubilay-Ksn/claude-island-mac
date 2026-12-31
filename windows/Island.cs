using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace ClaudeIsland
{
    enum Modus { Weg, Kompakt, Liste, Meldung, Menue, Eingabe }

    class Meldung { public string Knopf; public Action Tat; public Aufgabe A; public string Kopf, Text; public Color Farbe; public string Zeichen; public double Dauer; }

    public class Insel : Window
    {
        // Zwei Farbsätze: für klares dunkles Glas und für helles Glas
        static bool Hell, Klar;      // Klar: Prisma-Glas, dort braucht kleine Schrift mehr Kraft
        static Color W(string dunkel, string hell) { return C(Hell ? hell : dunkel); }
        static Color Schrift { get { return W("#FFFFFF", "#111113"); } }
        static Color Grau { get { return Klar ? W("#F4F4F7", "#1E1E22") : W("#DEDEE3", "#38383D"); } }
        static Color Blau { get { return W("#4FA8FF", "#0062D6"); } }
        static Color Spur { get { return W("#4DFFFFFF", "#33000000"); } }
        static Color Leise { get { return W("#38FFFFFF", "#24000000"); } }
        static readonly Color Orange = C("#FF9F0A"), Gruen = C("#30D158"), Rot = C("#FF453A");
        const double Breite = 460, HoeheKlein = 62, HoeheGross = 560, Rand = 8;

        readonly Border pille = new Border(); readonly System.Windows.Shapes.Path kerbe = new System.Windows.Shapes.Path { Fill = Brushes.Black, Visibility = Visibility.Collapsed };
        readonly Grid halter = new Grid(), flaeche = new Grid();
        readonly Border leuchte = new Border { IsHitTestVisible = false, Opacity = 0 }, schimmer = new Border { IsHitTestVisible = false, Opacity = 0 };
        readonly Beobachter beobachter; readonly KsknBeobachter kskn; readonly string ksknOrdner;
        readonly string configPfad, debug;
        readonly DispatcherTimer takt;
        readonly List<Action> sekunden = new List<Action>();
        readonly Dictionary<string, Zustand> vorher = new Dictionary<string, Zustand>();
        readonly Queue<Meldung> schlange = new Queue<Meldung>();
        List<Aufgabe> aufgaben = new List<Aufgabe>();
        Meldung meldung; DateTime meldungBis;
        Modus modus = Modus.Weg; string signatur = "";
        bool ton = true, pause, drueber, liest, zieht, gedrueckt; double lage = 0.5;
        DateTime drueberSeit, wegSeit; Point griff; double griffMitte;
        WF.NotifyIcon tray; IntPtr hwnd; int zaehler, bild;
        readonly Glas glas; readonly DispatcherTimer glasTakt; bool glasGeht, glasLaeuft, folgt, glasTot; readonly DispatcherTimer schnell; int schnellNoch, glasZaehler;
        readonly Annahme annahme; readonly ProjektBeobachter projekt; readonly HashSet<string> lokaleTitel = new HashSet<string>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, DateTime> beantwortet = new Dictionary<string, DateTime>(); DateTime gezeigtSeit;
        Meldung gezeigt; readonly DispatcherTimer mausTakt;
        readonly Prisma prisma; bool prismaGewaehlt = true, kerbeGewaehlt, menueAuf; DateTime menueBis; bool menueMehr;
        Tropfen tropfen; bool tropft, nahtlos;      // Start und Beenden, siehe Tropfen.cs
        // Zusätze, siehe Extras.cs
        bool schnellAn = true, limitAn = true, kurzAn = true, tagAn = true, klangAn = true, eingabeAuf, kuerzelBelegt; DateTime fokusBis; readonly Tagebuch tagebuch; readonly Limit limit; TextBox eingabe; IntPtr vorherVorne; volatile bool limitLiest; Neuheit neuheit; bool updatesAn = true, updateLaeuft; public bool fragtClaude;
        bool Fokus { get { return DateTime.UtcNow < fokusBis; } }
        bool Prismatisch { get { return !kerbeGewaehlt && prismaGewaehlt && prisma != null && !prisma.Kaputt; } }
        int Stil { get { return kerbeGewaehlt ? 2 : prismaGewaehlt ? 1 : 0; } }      // 0 Liquid Glass, 1 Prism Wrap Glass, 2 Notch

        static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        static Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public Insel(string wurzel, bool alle, string debugOrdner, string config, string hermes, string ksknPfad, string appOrdner, string pipe, string absender, string limitDatei, string testZweig)
        {
            beobachter = new Beobachter(wurzel, alle, appOrdner, System.IO.Path.Combine(System.IO.Path.GetDirectoryName(config), "ungelesen.json"), ChatImBlick); ksknOrdner = ksknPfad; if (hermes != null) kskn = new KsknBeobachter(hermes, ksknPfad); debug = debugOrdner; configPfad = config;
            if (absender != null) projekt = new ProjektBeobachter(absender, ChatImBlick);
            tagebuch = new Tagebuch(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(config), "heute.json"));
            limit = new Limit(limitDatei); neuheit = new Neuheit(debugOrdner == null ? null : testZweig);
            LadeConfig();
            Title = "Claude Island"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; Focusable = false;
            Width = Breite; Height = HoeheKlein; FontFamily = new FontFamily("Segoe UI"); UseLayoutRounding = true;
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

            // Fläche = Pille + Lichteffekte + Inhalt. Der Inhalt steht fest und wird nur freigelegt, so zittert keine Schrift mit.
            Lichtkante(); pille.BorderThickness = new Thickness(1); leuchte.BorderThickness = new Thickness(1.8);
            foreach (var b in new[] { pille, schimmer, leuchte }) { b.UseLayoutRounding = false; b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(0, Rand, 0, 0); }
            halter.Margin = new Thickness(0, Rand + 1, 0, 0); halter.VerticalAlignment = VerticalAlignment.Top; halter.Clip = ausschnitt;
            flaeche.Children.Add(kerbe); flaeche.Children.Add(pille); flaeche.Children.Add(schimmer); flaeche.Children.Add(halter); flaeche.Children.Add(leuchte);
            flaeche.RenderTransform = schub; flaeche.Opacity = 0; flaeche.Cursor = Cursors.Hand;
            // Sofort auf die Maus reagieren, nicht erst beim nächsten Takt
            mausTakt = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Input, (s, e) => { mausTakt.Stop(); Aktualisiere(); }, Dispatcher); mausTakt.Stop();
            flaeche.MouseEnter += (s, e) => { drueber = true; drueberSeit = DateTime.UtcNow; MausGleich(100); };
            flaeche.MouseLeave += (s, e) => { drueber = false; wegSeit = DateTime.UtcNow; MausGleich(300); };
            flaeche.PreviewMouseLeftButtonDown += (s, e) => { gedrueckt = true; zieht = false; griff = Maus(); griffMitte = Mitte; };
            flaeche.PreviewMouseMove += Ziehen;
            flaeche.PreviewMouseLeftButtonUp += (s, e) => { gedrueckt = false; if (zieht) { zieht = false; flaeche.ReleaseMouseCapture(); e.Handled = true; SpeichereConfig(); } };
            flaeche.MouseRightButtonUp += (s, e) => Menue(!menueAuf);
            Content = new Grid { Children = { flaeche } };

            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                // nie den Fokus stehlen, nicht in Alt+Tab auftauchen
                SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000 | 0x00000080);
            };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Platziere));
            BaueTray(); Platziere();
            annahme = new Annahme(pipe, () => Dispatcher.BeginInvoke(new Action(Aktualisiere)));
            try { glas = new Glas(); new WindowInteropHelper(this).Owner = glas.Handle; } catch (Exception ex) { Notiz("GLAS " + ex); }      // das Glas liegt immer direkt hinter der Pille
            try { prisma = new Prisma(glas == null ? IntPtr.Zero : glas.Handle); new WindowInteropHelper(this).Owner = prisma.Handle; } catch (Exception ex) { Notiz("PRISMA " + ex); }
            new WindowInteropHelper(this).EnsureHandle(); if (prisma != null) prisma.Gewechselt = () => Dispatcher.BeginInvoke(new Action(PrismaGewechselt)); if (kerbeGewaehlt) Stilwahl(2); else Glaswahl(prismaGewaehlt); GlasPruefen();
            HwndSource.FromHwnd(hwnd).AddHook(Kuerzel); if (debugOrdner == null) Kuerzeln();

            takt = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Normal, (s, e) => Takt(), Dispatcher);
            takt.Start();
            glasTakt = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (s, e) => GlasPruefen(), Dispatcher);
            glasTakt.Stop();
            schnell = new DispatcherTimer(TimeSpan.FromMilliseconds(90), DispatcherPriority.Background, (s, e) => { if (--schnellNoch <= 0) schnell.Stop(); GlasLebt(); }, Dispatcher); schnell.Stop();
            Microsoft.Win32.SystemEvents.PowerModeChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Stromwechsel));
        }

        // ---------- Ablauf ----------
        void Takt()
        {
            if (!liest)
            {
                liest = true;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    List<Aufgabe> neu = null; string fehler = null;
                    try { neu = beobachter.Runde(); if (kskn != null) neu.AddRange(kskn.Runde());
                        foreach (var a in neu) if (!a.Kskn && a.Titel != null) lokaleTitel.Add(a.Titel);
                        if (projekt != null) try { neu.AddRange(projekt.Runde(lokaleTitel.Contains)); } catch (Exception ex) { Notiz("PROJEKT " + ex.Message); } } catch (Exception ex) { fehler = ex.ToString(); }
                    Dispatcher.BeginInvoke(new Action(() => { liest = false; if (fehler != null) Notiz(fehler); else Neu(neu); }));
                });
            }
            if (limitAn && zaehler % 25 == 0 && !limitLiest) { bool fragen = fragtClaude && (aufgaben.Count > 0 || menueAuf); limitLiest = true; ThreadPool.QueueUserWorkItem(_ => { bool neu = limit.Lies(); if (fragen) neu |= limit.Frage(); limitLiest = false; if (neu) Dispatcher.BeginInvoke(new Action(() => { signatur += "!"; Aktualisiere(); })); }); }
            if (zaehler % 75 == 0) Rueckblick();
            if (updatesAn && zaehler % 25 == 10 && neuheit.Faellig) ThreadPool.QueueUserWorkItem(_ => { neuheit.Frage(); Dispatcher.BeginInvoke(new Action(UpdateMelden)); });
            Aktualisiere();
            if (++zaehler % 3 == 0) foreach (var a in sekunden.ToArray()) a();
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "netz"))) { Stromwechsel(); File.Delete(System.IO.Path.Combine(debug, "netz")); }
            string probe = debug == null ? null : System.IO.Path.Combine(debug, "antwort");      // "nein" oder Nummer der Option
            if (probe != null && File.Exists(probe))
            {
                string w = File.ReadAllText(probe).Trim(); var f = annahme.Alle().FirstOrDefault(); var an = f == null ? null : aufgaben.FirstOrDefault(x => x.Id == f.Sitzung); int nr;
                if (an != null) { File.Delete(probe); if (int.TryParse(w, out nr)) Antworte(an, f, true, f.Optionen[nr - 1].Text); else Antworte(an, f, false, null); }
            }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "update"))) { File.Delete(System.IO.Path.Combine(debug, "update")); neuheit.Frage(); UpdateMelden(); Aktualisieren(); }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "ziehen"))) { File.Delete(System.IO.Path.Combine(debug, "ziehen")); Ziehprobe(); }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "beenden"))) { File.Delete(System.IO.Path.Combine(debug, "beenden")); Verabschieden(); return; }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "schnell"))) { File.Delete(System.IO.Path.Combine(debug, "schnell")); Eingabe(true); eingabe.Text = "Räum den Download-Ordner auf & sag, was weg kann"; }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "enter"))) { File.Delete(System.IO.Path.Combine(debug, "enter")); Abschicken(); }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "heute"))) { File.Delete(System.IO.Path.Combine(debug, "heute")); menueAuf = false; TagZeigen(); }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "menue"))) { File.Delete(System.IO.Path.Combine(debug, "menue")); Menue(true); }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "stil"))) { var w = File.ReadAllText(System.IO.Path.Combine(debug, "stil")).Split(' '); File.Delete(System.IO.Path.Combine(debug, "stil")); lage = double.Parse(w[1], System.Globalization.CultureInfo.InvariantCulture); Stilwahl(int.Parse(w[0])); signatur = ""; if (modus != Modus.Weg) Zeige(false); }
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "mehr"))) { File.Delete(System.IO.Path.Combine(debug, "mehr")); Menue(true); menueMehr = true; }
            if (debug != null && zaehler % 15 == 0) Notiz("LIMIT " + (limit.Knapp == null ? "ohne Wert" : limit.Knapp.Prozent + " | " + limit.Text) + " " + limit.Fehler);
            if (debug != null && prisma != null && zaehler % 15 == 0) Notiz("PRISMA an " + Prismatisch + ", Runden " + prisma.Runden + ", gezeichnet " + prisma.Bilder + ", je Bild " + (prisma.Rechenzeit / Math.Max(1, prisma.Bilder)).ToString("0.0") + " ms, Fehler " + prisma.Fehler);
            if (debug != null && zaehler % 15 == 0) { Notiz("LAST Glas " + glasGeht + ", hell " + Hell + ", Fensterhöhe " + Height + ", CPU " + (int)Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds); }
            if (zaehler % 9 == 0 && IsVisible) SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0013);   // oben bleiben, ohne Fokus
        }

        void Neu(List<Aufgabe> neu)
        {
            foreach (var a in neu)
            {
                DateTime am; if (beantwortet.TryGetValue(a.Id, out am)) { if ((DateTime.UtcNow - am).TotalSeconds > 3) beantwortet.Remove(a.Id); else if (a.Zustand == Zustand.Wartet) Beantwortet(a); }
                if (tagAn && a.Einmalig && !a.Projekt && a.Zustand == Zustand.Fertig) tagebuch.Merke(a.Titel, a.Beginn, a.Ende);
                Zustand alt; bool kannte = vorher.TryGetValue(a.Id, out alt);
                if (a.Einmalig || a.Zustand == Zustand.Wartet && (!kannte || alt != Zustand.Wartet)) Melde(a, Vorne(a));
            }
            // Fertiges aus Claude bleibt als kleine Pille stehen, bis der Chat geöffnet wurde. Läuft nichts und ist alles gelesen, verschwindet die Island.
            aufgaben = neu.Where(a => !a.Einmalig).OrderBy(a => a.Zustand == Zustand.Wartet ? 0 : a.Ungelesen ? 2 : 1).ThenBy(a => a.Kskn).ThenByDescending(a => a.Beginn).ToList();
            vorher.Clear(); foreach (var a in aufgaben) vorher[a.Id] = a.Zustand;
            // In Claude selbst beantwortet oder Sitzung unbekannt: den wartenden Hook freigeben
            foreach (var f in annahme.Alle()) { Zustand z; if ((DateTime.UtcNow - f.Seit).TotalSeconds > 4 && (!vorher.TryGetValue(f.Sitzung, out z) || z != Zustand.Wartet)) { Notiz("ANFRAGE verfallen " + f.Werkzeug); annahme.Verwerfe(f); } }
            if (meldung != null && Ueberholt(meldung)) meldung = null;
            if (meldung != null && meldung.A != null && !meldung.A.Einmalig)
            {
                var j = aufgaben.First(a => a.Id == meldung.A.Id);
                if (j.Detail != meldung.Text && !string.IsNullOrEmpty(j.Detail)) { meldung.Text = j.Detail; meldung.Kopf = Kopf(j); }
            }
            Aktualisiere();
        }

        // Freigabe schon erteilt, oder die Sitzung arbeitet schon wieder
        bool Ueberholt(Meldung m)
        {
            if (m.A == null) return false;
            Zustand z; bool da = vorher.TryGetValue(m.A.Id, out z);
            if (m.A.Einmalig && !m.A.Kskn && (m.A.HostId != null || m.A.Projekt)) return !da || z == Zustand.Arbeitet || z == Zustand.Wartet;      // gelesen oder arbeitet wieder
            return m.A.Einmalig ? da : !da || z != m.A.Zustand;
        }

        bool Vorne(Aufgabe a)
        {
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "nichtvorne"))) return false;
            if (a.Projekt) return false;      // die App meldet sich nur, wenn man das Projekt gerade nicht ansieht
            return a.Kskn ? GetForegroundWindow() == KsknFenster() : ClaudeVorne();
        }

        static IntPtr KsknFenster()
        {
            IntPtr f = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                var k = new StringBuilder(64); GetClassName(h, k, 64); if (!k.ToString().StartsWith("Chrome_WidgetWin") || !IsWindowVisible(h)) return true;
                var t = new StringBuilder(200); GetWindowText(h, t, 200); if (!t.ToString().StartsWith("KSKN OS")) return true;
                f = h; return false;
            }, IntPtr.Zero);
            return f;
        }

        static string Kopf(Aufgabe a)
        {
            if (a.Projekt) return a.HatFrage ? Wort.S("Frage aus dem Projekt", "Question from the project") : Wort.S("Neues aus dem Projekt", "News from the project");
            if (a.Kskn && a.Zustand == Zustand.Fehler) return a.Wer + " hat abgebrochen";
            if (a.Id == "kskn-head" && a.Zustand == Zustand.Fertig) return "Head hat geantwortet";
            if (a.Kskn && a.Zustand == Zustand.Fertig) return a.Wer + " ist fertig nach " + Dauer(a.Ende - a.Beginn);
            if (a.Zustand == Zustand.Wartet) return a.WarteArt;
            if (a.Zustand == Zustand.Fehler) return Wort.S("Claude ist hängen geblieben", "Claude got stuck");
            return (a.HatFrage ? Wort.S("Fertig, mit einer Frage", "Done, with a question") : Wort.S("Fertig nach ", "Done after ") + Dauer(a.Ende - a.Beginn));
        }

        void Melde(Aufgabe a, bool vorne)
        {
            Notiz("MELDUNG " + a.Zustand + " | " + a.Titel + " | " + a.Detail + (vorne ? " | still, Claude ist vorne" : ""));
            if (pause || vorne || Fokus && a.Zustand != Zustand.Wartet) return;
            var f = a.Projekt ? Blau : Farbe(a.Zustand);
            schlange.Enqueue(new Meldung { A = a, Kopf = Kopf(a), Text = a.Detail, Farbe = f, Zeichen = a.Projekt ? "" : Zeichen(a.Zustand), Dauer = a.Zustand == Zustand.Fertig ? 7 : 10 });
            if (ton && !Fokus) Klang.Spiele(a.Zustand != Zustand.Fertig);
        }

        public void Hinweis(string kopf, string text) { schlange.Enqueue(new Meldung { Kopf = kopf, Text = text, Farbe = Blau, Zeichen = "", Dauer = 6 }); }

        void MausGleich(int ms) { mausTakt.Stop(); mausTakt.Interval = TimeSpan.FromMilliseconds(ms); mausTakt.Start(); }

        void Aktualisiere()
        {
            if (tropft) return;
            var jetzt = DateTime.UtcNow;
            bool offen = drueber && (jetzt - drueberSeit).TotalMilliseconds > 90 || !drueber && modus == Modus.Liste && (jetzt - wegSeit).TotalMilliseconds < 280;
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "hover"))) offen = true;
            if (meldung != null && drueber) meldungBis = jetzt.AddSeconds(2.5);
            if (meldung != null && jetzt > meldungBis) meldung = null;
            // Das Menü schließt sich, wenn die Maus eine Weile weg ist. Meldungen warten so lange.
            if (menueAuf && drueber) menueBis = jetzt.AddSeconds(1.5);
            if (menueAuf && jetzt > menueBis) menueAuf = false;
            while (meldung == null && !menueAuf && !eingabeAuf && schlange.Count > 0)
            {
                var m = schlange.Dequeue();
                if (Ueberholt(m)) continue;
                meldung = m; meldungBis = jetzt.AddSeconds(m.Dauer);
            }
            Modus ziel = eingabeAuf ? Modus.Eingabe : menueAuf ? Modus.Menue : meldung != null ? Modus.Meldung : aufgaben.Count == 0 ? Modus.Weg : offen ? Modus.Liste : Vollbild() ? Modus.Weg : Modus.Kompakt;
            string sig = ziel + "#" + string.Join(",", annahme.Alle().Select(f => f.Nr.ToString()).ToArray()) + "#" + (ziel == Modus.Eingabe ? "" : ziel == Modus.Menue ? "" + Stil + ton + pause + schnellAn + limitAn + kurzAn + tagAn + menueMehr + updatesAn + (projekt != null && projekt.An) + klangAn + mitClaude + Tropfenklang.Wahl + Wort.Englisch + neuheit.Neu + updateLaeuft + kuerzelBelegt + Fokusrest() : ziel == Modus.Meldung ? meldung.Kopf + meldung.Text : ziel == Modus.Weg ? "" + Leerlauf : string.Join("\n", aufgaben.Select(a => a.Signatur()).ToArray()));
            if (sig == signatur) return;
            bool wechsel = ziel != modus; signatur = sig; gezeigtSeit = jetzt; modus = ziel;
            Zeige(wechsel);
        }

        // Die Notch gehört zum Bildschirm: Läuft nichts, bleibt sie klein und leer stehen, außer im Vollbild
        bool Leerlauf { get { return kerbeGewaehlt && !Vollbild(); } }

        void Zeige(bool wechsel)
        {
            sekunden.Clear();
            bool neu = modus == Modus.Meldung && meldung != gezeigt; gezeigt = modus == Modus.Meldung ? meldung : null; wechsel |= neu;
            bool leer = modus == Modus.Weg; if (leer && !Leerlauf) { LichtAus(); Ziel(34, 34, 17, -46, 0, .95); Bildschirmfoto(); return; }
            if (!IsVisible) { Hell = Heller(300, 34); b.Setze(34); h.Setze(34); r.Setze(17); y.Setze(-34); deckung = 0; halter.Children.Clear(); if (nahtlos) { nahtlos = false; b.Setze(Tropfenlauf.PilleBreite); h.Setze(Tropfenlauf.PilleHoehe); y.Setze(0); deckung = 1; spur.Clear(); } }
            if (leer) { LichtAus(); halter.Children.Clear(); if (!IsVisible) Show(); GlasStil(); Ziel(118, 20, 10, 0, 1, .9); Bildschirmfoto(); return; }
            FrameworkElement inhalt = modus == Modus.Kompakt ? Kompakt() : modus == Modus.Eingabe ? EingabeBild() : modus == Modus.Menue ? MenueBild() : modus == Modus.Liste ? Liste() : MeldungsBild(meldung, neu);
            inhalt.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = Math.Ceiling(inhalt.DesiredSize.Width), hh = Math.Ceiling(inhalt.DesiredSize.Height);
            inhalt.Width = w; inhalt.Height = hh; inhalt.HorizontalAlignment = HorizontalAlignment.Center; inhalt.VerticalAlignment = VerticalAlignment.Top;
            Tausche(inhalt, wechsel);
            if (hh + Rand + 40 > HoeheKlein) Height = HoeheGross;
            if (!IsVisible) { Show(); Nachsehen(); }
            if (!glasTakt.IsEnabled) glasTakt.Start();
            GlasStil();
            bool auf = hh + 2 > h.Ziel; var z = modus == Modus.Meldung && meldung.A != null && !meldung.A.Projekt ? meldung.A.Zustand : Zustand.Arbeitet;
            Ziel(w + 2, hh + 2, modus == Modus.Kompakt ? (hh + 2) / 2 : 26, 0, 1, z == Zustand.Fertig ? .62 : auf ? .74 : .86);
            if (neu) Effekt(z); else if (modus != Modus.Meldung) { LichtAus(); if (modus == Modus.Kompakt && aufgaben[0].Zustand == Zustand.Wartet) Dauerlicht(Orange); }
            Bildschirmfoto();
        }

        // Alter Inhalt blendet aus, während der neue aufgeht
        void Tausche(FrameworkElement neu, bool weich)
        {
            var alt = halter.Children.Cast<FrameworkElement>().ToList();
            if (!weich || !Bewegt) { halter.Children.Clear(); halter.Children.Add(neu); return; }
            foreach (var a in alt.Take(alt.Count - 1)) halter.Children.Remove(a);      // Reste einer unterbrochenen Überblendung
            if (alt.Count > 0)
            {
                var a = alt[alt.Count - 1]; a.IsHitTestVisible = false;
                var weg = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)); weg.Completed += (s, e) => halter.Children.Remove(a); a.BeginAnimation(OpacityProperty, weg);
            }
            halter.Children.Add(neu);
            var g = new ScaleTransform(.95, .95); neu.RenderTransform = g; neu.RenderTransformOrigin = new Point(.5, 0);
            Verlauf(neu, 1, 0, 0, .06, 0, .3, 1);
            var gross = new DoubleAnimation(1, TimeSpan.FromMilliseconds(420)) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } };
            g.BeginAnimation(ScaleTransform.ScaleXProperty, gross); g.BeginAnimation(ScaleTransform.ScaleYProperty, gross);
        }

        // ---------- Bewegung: eine Feder für alles ----------
        // Größe, Rundung und Lage laufen in einem Takt mit dem Bildschirm und behalten bei Unterbrechung ihren Schwung.
        class Feder
        {
            public double Wert, Ziel, Tempo;
            public void Setze(double v) { Wert = Ziel = v; Tempo = 0; }
            public void Schritt(double dt, double kraft, double daempf) { Tempo += (kraft * (Ziel - Wert) - 2 * daempf * Math.Sqrt(kraft) * Tempo) * dt; Wert += Tempo * dt; }
            public bool Ruht { get { return Math.Abs(Ziel - Wert) < .12 && Math.Abs(Tempo) < 2.5; } }
        }
        readonly Feder b = new Feder(), h = new Feder(), r = new Feder(), y = new Feder();
        readonly TranslateTransform schub = new TranslateTransform(); readonly RectangleGeometry ausschnitt = new RectangleGeometry();
        readonly Queue<double[]> spur = new Queue<double[]>(); public static int Verzug = 2; int nachlauf;
        double deckung, deckungZiel, daempfung = .8; TimeSpan letztesBild; readonly List<DateTime> stupser = new List<DateTime>();
        int bilder; double luecke, dauer;
        static bool Bewegt { get { return SystemParameters.ClientAreaAnimation; } }

        void Ziel(double w, double hh, double rr, double yy, double o, double daempf)
        {
            b.Ziel = w; h.Ziel = hh; r.Ziel = rr; y.Ziel = yy; deckungZiel = o; daempfung = daempf;
            if (!Bewegt) { b.Setze(w); h.Setze(hh); r.Setze(rr); y.Setze(yy); deckung = o; }
            Los();
        }
        void Los() { if (folgt) return; folgt = true; letztesBild = TimeSpan.Zero; bilder = nachlauf = 0; luecke = dauer = 0; halter.Clip = ausschnitt; CompositionTarget.Rendering += Bild; }

        void Bild(object o, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime; if (t == letztesBild) return;
            double dt = letztesBild == TimeSpan.Zero ? 1 / 60.0 : (t - letztesBild).TotalSeconds; letztesBild = t;
            if (bilder++ > 0) { luecke = Math.Max(luecke, dt); dauer += dt; }
            dt = Math.Min(dt, .05);
            for (int i = stupser.Count - 1; i >= 0; i--) if (DateTime.UtcNow >= stupser[i]) { stupser.RemoveAt(i); b.Tempo += 330; h.Tempo += 120; }
            for (int i = 0; i < 8; i++)
            {
                double d = dt / 8; b.Schritt(d, 300, daempfung); h.Schritt(d, 300, Math.Max(.72, daempfung)); r.Schritt(d, 300, 1); y.Schritt(d, 260, .85);
            }
            deckung += (deckungZiel - deckung) * (1 - Math.Exp(-dt * (deckungZiel == 0 ? 11 : 16)));
            bool ruhig = b.Ruht && h.Ruht && r.Ruht && y.Ruht && Math.Abs(deckung - deckungZiel) < .01 && stupser.Count == 0;
            if (ruhig) { b.Setze(b.Ziel); h.Setze(h.Ziel); r.Setze(r.Ziel); y.Setze(y.Ziel); deckung = deckungZiel; }
            Male();
            if (deckungZiel == 0 && deckung < .02) { ruhig = true; if (modus == Modus.Weg && IsVisible) { spur.Clear(); Verstecke(); } }
            if (!ruhig || zieht) { nachlauf = 0; return; }
            if (nachlauf++ <= Verzug) return;      // bis auch das Glas angekommen ist
            folgt = false; CompositionTarget.Rendering -= Bild;
            halter.Clip = null;      // in Ruhe passt alles hinein; ohne Ausschnitt zeichnet sich der Ring viel billiger
            if (modus == Modus.Kompakt || modus == Modus.Weg) Height = HoeheKlein;
            if (dauer > .1) Notiz("BEWEGT " + bilder + " Bilder in " + (int)(dauer * 1000) + " ms = " + (int)(bilder / dauer) + "/s, längste Lücke " + (int)(luecke * 1000) + " ms");
        }

        void Male()
        {
            double w = Math.Max(20, b.Wert), hh = Math.Max(20, h.Wert), rr = Math.Max(1, Math.Min(r.Wert, Math.Min(w, hh) / 2)); var ecken = new CornerRadius(rr);
            foreach (var p in new[] { pille, schimmer, leuchte }) { p.Width = w; p.Height = hh; p.CornerRadius = ecken; }
            ausschnitt.Rect = new Rect((Breite - w) / 2 + 1, 0, w - 2, hh - 2); ausschnitt.RadiusX = ausschnitt.RadiusY = Math.Max(0, rr - 1);
            schub.X = PilleLinks(w) - (Breite - w) / 2; schub.Y = y.Wert; flaeche.Opacity = Math.Max(0, Math.Min(1, deckung)); if (kerbeGewaehlt) { MaleKerbe(w, hh, rr); return; }
            if (glas == null && !Prismatisch) return;
            double k = Skala(); if (Prismatisch) { MalePrisma(k, w, hh, rr); return; }
            glas.Fenster((int)Math.Round(Left * k), (int)Math.Round(Top * k), (int)(Breite * k), (int)(HoeheGross * k));
            // Windows zeigt das Glas sofort, die Schrift-Ebene braucht ein paar Bilder länger: das Glas wartet auf sie
            spur.Enqueue(new[] { PilleLinks(w) * k, (Rand + y.Wert) * k, w * k, hh * k, rr * k, flaeche.Opacity });
            float[] f = null; while (spur.Count > Verzug) f = spur.Dequeue().Select(v => (float)v).ToArray();
            if (f != null) glas.Form(f[0], f[1], f[2], f[3], f[4], f[5]);
        }

        // Notch: schwarz, ohne Spalt am oberen Rand, mit weichen Übergängen. In der Ecke wächst sie auch in den Seitenrand hinein.
        void MaleKerbe(double w, double hh, double rr)
        {
            schub.Y = y.Wert - Rand; double x = (Breite - w) / 2, oben = -schub.Y, unten = Rand + hh, hoch = unten - oben, linksFrei = PilleLinks(w), rechtsFrei = Breite - w - linksFrei;
            if (hoch < 3) { kerbe.Data = null; return; }
            bool links = FensterLinks <= 0 && linksFrei < .5, rechts = FensterLinks >= SystemParameters.PrimaryScreenWidth - Breite && rechtsFrei < .5; double weit = Math.Min(13, hoch * .45); rr = Math.Min(rr, hoch - weit);
            kerbe.Data = Kerbenform(x, x + w, oben, unten, rr, links ? 0 : Math.Min(weit, linksFrei), rechts ? 0 : Math.Min(weit, rechtsFrei), links, rechts, weit);
            var ecken = new CornerRadius(0, 0, rechts ? 0 : rr, links ? 0 : rr); foreach (var p in new[] { schimmer, leuchte }) p.CornerRadius = ecken; leuchte.BorderThickness = new Thickness(links ? 0 : 1.8, 0, rechts ? 0 : 1.8, 1.8);
        }
        // l, r: Breite der Bögen am oberen Rand.  links, rechts: hängt dort am Seitenrand, dann läuft der Bogen unten am Seitenrand aus
        static Geometry Kerbenform(double x0, double x1, double oben, double unten, double rund, double l, double r, bool links, bool rechts, double weit)
        {
            const double c = .58; var g = new StreamGeometry(); using (var z = g.Open())
            {
                z.BeginFigure(new Point(x0 - l, oben), true, true);
                if (l > 0) z.BezierTo(new Point(x0 - l * (1 - c), oben), new Point(x0, oben + l * (1 - c)), new Point(x0, oben + l), false, true);
                if (links) { z.LineTo(new Point(x0, unten + weit), false, true); z.BezierTo(new Point(x0, unten + weit * (1 - c)), new Point(x0 + weit * (1 - c), unten), new Point(x0 + weit, unten), false, true); }
                else { z.LineTo(new Point(x0, unten - rund), false, true); z.BezierTo(new Point(x0, unten - rund * (1 - c)), new Point(x0 + rund * (1 - c), unten), new Point(x0 + rund, unten), false, true); }
                if (rechts) { z.LineTo(new Point(x1 - weit, unten), false, true); z.BezierTo(new Point(x1 - weit * (1 - c), unten), new Point(x1, unten + weit * (1 - c)), new Point(x1, unten + weit), false, true); }
                else { z.LineTo(new Point(x1 - rund, unten), false, true); z.BezierTo(new Point(x1 - rund * (1 - c), unten), new Point(x1, unten - rund * (1 - c)), new Point(x1, unten - rund), false, true); }
                z.LineTo(new Point(x1, oben + r), false, true); if (r > 0) z.BezierTo(new Point(x1, oben + r * (1 - c)), new Point(x1 + r * (1 - c), oben), new Point(x1 + r, oben), false, true);
            }
            g.Freeze(); return g;
        }

        void MalePrisma(double k, double w, double hh, double rr)
        {
            prisma.Ort((int)Math.Round(Left * k), (int)Math.Round(Top * k), false); spur.Enqueue(new[] { PilleLinks(w) * k, (Rand + y.Wert) * k, w * k, hh * k, rr * k, flaeche.Opacity });
            double[] f = null; while (spur.Count > Verzug) f = spur.Dequeue();
            if (f != null) prisma.Form((float)f[0], (float)f[1], (float)f[2], (float)f[3], (float)f[4], (float)f[5], (float)k, (int)(Breite * k));
        }

        void Verstecke() { halter.Children.Clear(); Hide(); glasTakt.Stop(); if (glas != null) glas.Zeige(false); if (prisma != null) prisma.Zeige(false); }

        // ---------- Start und Beenden ----------
        public void Aufgehen(string kopf, string text)
        {
            Action danach = () => { tropft = false; if (tropfen != null) Notiz("TROPFEN Start " + tropfen.Bilder + " Bilder in " + tropfen.Dauer.ToString("0.00") + " s " + tropfen.Fehler); Hinweis(kopf, text); Aktualisiere(); };
            double k = Skala(), mx = (Left + PilleLinks(Tropfenlauf.PilleBreite) + Tropfenlauf.PilleBreite / 2) * k, my = (Top + (kerbeGewaehlt ? 0 : Rand) + Tropfenlauf.PilleHoehe / 2) * k; if (!Bewegt || !Tropfe()) { danach(); return; }
            tropfen.Spiele(t => t > Tropfenlauf.Startdauer ? null : Tropfenlauf.Sammeln(t, mx, my, k), (float)k, false, Tropft, kerbeGewaehlt, () => Dispatcher.BeginInvoke(new Action(() => { nahtlos = tropfen.Fehler == null; danach(); })), 130);
        }
        void Verabschieden()
        {
            tray.Visible = false; if (tropft || !Bewegt || !Tropfe()) { Application.Current.Shutdown(); return; }
            double k = Skala(), w = Tropfenlauf.PilleBreite, hh = Tropfenlauf.PilleHoehe, rr = hh / 2, oben = Top + (kerbeGewaehlt ? 0 : Rand); if (IsVisible) { w = b.Wert; hh = h.Wert; rr = r.Wert; oben += y.Wert; }
            double mx = (Left + PilleLinks(w) + w / 2) * k;
            double boden = WF.Screen.PrimaryScreen.Bounds.Bottom; tropfen.Bilder = 0; signatur = "";
            tropfen.Spiele(t => Tropfenlauf.Fallen(t, mx, (oben + hh / 2) * k, w * k, hh * k, rr * k, boden, k), (float)k, true, Tropft, kerbeGewaehlt, () => Dispatcher.BeginInvoke(new Action(() => { Notiz("TROPFEN Ende " + tropfen.Bilder + " Bilder in " + tropfen.Dauer.ToString("0.00") + " s " + tropfen.Fehler); Application.Current.Shutdown(); })), 0);
            var weg = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) }; weg.Tick += (s, e) => { weg.Stop(); modus = Modus.Weg; Verstecke(); }; weg.Start();
        }
        bool Tropft { get { return ton && klangAn && !Fokus; } }
        // Mit Claude auf und zu. Öffnen macht der Wächter (Extras.cs), schließen die Island selbst, wenn Claude da war und seit 8 Sekunden ganz weg ist.
        // Arbeitet noch ein Hermes-Team, bleibt sie bis zu dessen Ende
        public static string Kennung; bool mitClaude = true, claudeGesehen, schautMit; DateTime claudeWeg;
        internal void Mitlaufen(Mitlauf m)
        {
            if (mitClaude) Mitlauf.Wecke(Kennung);
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += (s, e) =>
            {
                if (!mitClaude || schautMit) { if (!mitClaude) claudeGesehen = false; return; } schautMit = true;
                ThreadPool.QueueUserWorkItem(_ => { bool da = true; try { m.Schau(); da = m.Laeuft; } catch { } Dispatcher.BeginInvoke(new Action(() =>
                {
                    schautMit = false; if (da) { claudeGesehen = true; claudeWeg = DateTime.MinValue; return; }
                    if (!claudeGesehen || !mitClaude) return; if (claudeWeg == DateTime.MinValue) claudeWeg = DateTime.UtcNow;
                    if ((DateTime.UtcNow - claudeWeg).TotalSeconds > 8 && !menueAuf && !eingabeAuf && !tropft && !updateLaeuft && meldung == null && schlange.Count == 0 && !aufgaben.Any(x => !x.Ungelesen && (x.Zustand == Zustand.Arbeitet || x.Zustand == Zustand.Wartet))) { Notiz("CLAUDE ist zu"); t.Stop(); Verabschieden(); }
                })); });
            }; t.Start();
        }
        static void Klangprobe() { string wahl = Tropfenklang.Wahl; ThreadPool.QueueUserWorkItem(_ => { try { using (var p = new SoundPlayer(new MemoryStream(Tropfenklang.Wav(false, wahl)))) p.PlaySync(); } catch { } }); }
        bool Tropfe() { try { if (tropfen == null) tropfen = new Tropfen(); tropft = true; return true; } catch (Exception ex) { Notiz("TROPFEN " + ex.Message); tropfen = null; return false; } }

        // ---------- Effekte ----------
        // Fertig: Licht läuft einmal um den Rand, der Haken zeichnet sich.  Braucht dich: zwei Stupser, der Rand pulsiert weiter.
        void Effekt(Zustand z)
        {
            LichtAus(); if (z == Zustand.Arbeitet) return;
            var f = Farbe(z); if (!Bewegt) { if (z != Zustand.Fertig) Dauerlicht(f); return; }
            var klar = Color.FromArgb(0, f.R, f.G, f.B);
            schimmer.Background = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(150, f.R, f.G, f.B), 0), new GradientStop(Color.FromArgb(50, f.R, f.G, f.B), .5), new GradientStop(klar, 1) }) { Center = new Point(.09, .4), GradientOrigin = new Point(.09, .4), RadiusX = .85, RadiusY = 1.6 };
            if (z == Zustand.Fertig)
            {
                var hell = Color.FromRgb((byte)((f.R + 510) / 3), (byte)((f.G + 510) / 3), (byte)((f.B + 510) / 3)); var dreh = new RotateTransform(-60, .5, .5);
                leuchte.BorderBrush = new LinearGradientBrush(new GradientStopCollection { new GradientStop(klar, 0), new GradientStop(klar, .45), new GradientStop(f, .75), new GradientStop(hell, 1) }, new Point(0, .5), new Point(1, .5)) { RelativeTransform = dreh };
                dreh.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-60, 400, TimeSpan.FromSeconds(1.9)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
                Verlauf(leuchte, 1, 0, 0, .25, 1, 1.35, 1, 2.1, 0); Verlauf(schimmer, 1, 0, 0, .3, 1, 1.5, 0);
                return;
            }
            leuchte.BorderBrush = B(f);
            var puls = new DoubleAnimation(1, .22, TimeSpan.FromSeconds(.75)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(puls, 30);
            leuchte.BeginAnimation(OpacityProperty, puls);
            Verlauf(schimmer, 2, 0, 0, .18, 1, .9, 0);
            var jetzt = DateTime.UtcNow; stupser.Clear(); stupser.Add(jetzt.AddMilliseconds(480)); if (z == Zustand.Wartet) stupser.Add(jetzt.AddMilliseconds(690)); Los();
        }

        // Zeit, Wert, Zeit, Wert …
        static void Verlauf(UIElement e, double mal, params double[] p) { e.BeginAnimation(OpacityProperty, Folge(mal, p)); }
        static DoubleAnimationUsingKeyFrames Folge(double mal, params double[] p)
        {
            var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = new RepeatBehavior(mal) };
            for (int i = 0; i < p.Length; i += 2) a.KeyFrames.Add(new EasingDoubleKeyFrame(p[i + 1], KeyTime.FromTimeSpan(TimeSpan.FromSeconds(p[i])), new SineEase { EasingMode = EasingMode.EaseInOut }));
            return a;
        }

        void Dauerlicht(Color f) { leuchte.BorderBrush = B(f); leuchte.BeginAnimation(OpacityProperty, new DoubleAnimation(.8, TimeSpan.FromMilliseconds(300))); }
        void LichtAus()
        {
            stupser.Clear();
            foreach (var l in new[] { leuchte, schimmer }) l.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)));
        }

        // Symbol der Meldung: springt auf, der Haken zeichnet sich, das Ausrufezeichen wackelt, dazu eine Welle nach außen
        static FrameworkElement MeldungsZeichen(Color f, string zeichen, double d, bool neu)
        {
            var g = new Grid { Width = d, Height = d, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            var p = (Grid)Punkt(f, zeichen, d); if (!neu || zeichen == "" || !Bewegt) { g.Children.Add(p); return g; }
            bool fertig = zeichen == "✓"; var mitte = new Point(.5, .5);
            var welle = new Ellipse { Stroke = B(f), StrokeThickness = 1.6, Opacity = 0, IsHitTestVisible = false, RenderTransformOrigin = mitte }; var wg = new ScaleTransform(1, 1); welle.RenderTransform = wg; g.Children.Add(welle); g.Children.Add(p);
            var wd = new DoubleAnimation(1, 1.85, TimeSpan.FromSeconds(.85)) { BeginTime = TimeSpan.FromSeconds(.22), RepeatBehavior = new RepeatBehavior(fertig ? 1 : 3), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            wg.BeginAnimation(ScaleTransform.ScaleXProperty, wd); wg.BeginAnimation(ScaleTransform.ScaleYProperty, wd);
            welle.BeginAnimation(OpacityProperty, new DoubleAnimation(.85, 0, TimeSpan.FromSeconds(.85)) { BeginTime = TimeSpan.FromSeconds(.22), RepeatBehavior = new RepeatBehavior(fertig ? 1 : 3) });
            var gr = new ScaleTransform(.3, .3); var dr = new RotateTransform(0); p.RenderTransformOrigin = mitte; p.RenderTransform = new TransformGroup { Children = { gr, dr } };
            var auf = new DoubleAnimation(.3, 1, TimeSpan.FromSeconds(.5)) { BeginTime = TimeSpan.FromSeconds(.06), EasingFunction = new BackEase { Amplitude = .7, EasingMode = EasingMode.EaseOut } };
            gr.BeginAnimation(ScaleTransform.ScaleXProperty, auf); gr.BeginAnimation(ScaleTransform.ScaleYProperty, auf);
            if (fertig)
            {
                var strich = (System.Windows.Shapes.Path)p.Children[1]; double lang = .64 * d / strich.StrokeThickness;     // Länge des Hakens in Strichbreiten
                strich.StrokeDashArray = new DoubleCollection { lang, lang * 3 }; strich.StrokeDashOffset = lang; strich.Opacity = 0;
                strich.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(60)) { BeginTime = TimeSpan.FromSeconds(.3) });
                strich.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(lang, 0, TimeSpan.FromSeconds(.38)) { BeginTime = TimeSpan.FromSeconds(.3), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            else dr.BeginAnimation(RotateTransform.AngleProperty, Folge(3, 0, 0, .45, 0, .53, -15, .63, 13, .73, -9, .83, 6, .93, 0, 2.9, 0));
            return g;
        }

        // ---------- Glas ----------
        void Lichtkante()
        {
            // oben links hell, unten rechts ein schwächeres Gegenlicht; auf hellem Grund dazu ein feiner Schatten
            var f = Hell ? new[] { "#66FFFFFF", "#1A000000", "#1F000000", "#2E000000" } : new[] { "#70FFFFFF", "#1FFFFFFF", "#0FFFFFFF", "#47FFFFFF" };
            var v = new GradientStopCollection(); for (int i = 0; i < 4; i++) v.Add(new GradientStop(C(f[i]), new[] { 0, .35, .65, 1 }[i]));
            pille.BorderBrush = new LinearGradientBrush(v, new Point(0, 0), new Point(1, 1));
        }

        void GlasStil()
        {
            kerbe.Visibility = kerbeGewaehlt ? Visibility.Visible : Visibility.Collapsed; if (!kerbeGewaehlt) leuchte.BorderThickness = new Thickness(1.8);
            if (kerbeGewaehlt)
            {
                Hell = false; Klar = false; halter.Effect = null; pille.BorderBrush = null; pille.Background = null; if (glas != null) glas.Zeige(false); if (prisma != null) prisma.Zeige(false); return;
            }
            if (Prismatisch)
            {
                // Kante und Tönung zeichnet das Prisma. Die Pille bleibt nur da, damit Klicks ankommen.
                pille.BorderBrush = null; pille.Background = B(Color.FromArgb(2, 0, 0, 0)); if (glas != null) glas.Zeige(false); prisma.Zeige(IsVisible); Schriftschatten(); return;
            }
            if (prisma != null) prisma.Zeige(false); halter.Effect = null; Klar = false;
            Lichtkante();
            if (glas != null) { glas.Ton(Hell); glas.Zeige(glasGeht && IsVisible); }
            // Mit echtem Glas fast unsichtbar (nur damit Klicks ankommen), sonst einfach durchsichtig getönt
            pille.Background = B(glasGeht ? Color.FromArgb(2, 0, 0, 0) : Hell ? Color.FromArgb(205, 255, 255, 255) : Color.FromArgb(125, 14, 14, 18));
        }

        // Klares Glas: ein feiner Schein um die Buchstaben hält sie auch vor unruhigem Hintergrund lesbar
        void Schriftschatten()
        {
            Klar = true; var f = Hell ? Colors.White : Colors.Black; var e = halter.Effect as System.Windows.Media.Effects.DropShadowEffect; if (e != null && e.Color == f) return;
            e = new System.Windows.Media.Effects.DropShadowEffect { Color = f, ShadowDepth = 0, BlurRadius = 5, Opacity = 1, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance }; e.Freeze(); halter.Effect = e;
        }

        void Stilwahl(int stil)
        {
            kerbeGewaehlt = stil == 2; signatur = ""; if (stil == 2) { if (prisma != null) prisma.Nimm(hwnd, false); Notiz("GLASWAHL Notch"); spur.Clear(); } else Glaswahl(stil == 1);
            Platziere(); if (stil == 2) { GlasStil(); if (modus != Modus.Weg && IsVisible) Zeige(false); } Aktualisiere();
        }
        void Glaswahl(bool neu)
        {
            prismaGewaehlt = neu; bool klappt = prisma != null && (neu ? prisma.Nimm(hwnd, true) : !prisma.Nimm(hwnd, false)); Notiz("GLASWAHL " + (neu ? "Prisma " + klappt + " " + (prisma == null ? "" : prisma.Fehler) : "Liquid"));
            spur.Clear(); if (!IsVisible) return;
            if (!Prismatisch) Hell = Heller(b.Wert, h.Wert);
            GlasStil(); if (modus != Modus.Weg) Zeige(false); Los();
        }
        // Das Prisma misst selbst, ob helle oder dunkle Schrift besser lesbar ist
        void PrismaGewechselt()
        {
            if (!prismaGewaehlt || kerbeGewaehlt) return;
            if (prisma.Kaputt) { Notiz("PRISMA aus: " + prisma.Fehler); Glaswahl(false); GlasPruefen(); return; }      // zurück zum Milchglas, die Wahl bleibt gespeichert
            if (Hell == prisma.Hell || !IsVisible) return;
            Hell = prisma.Hell; GlasStil(); if (modus != Modus.Weg) Zeige(false);
        }

        bool Heller(double b, double h)
        {
            if (kerbeGewaehlt) return false; if (Prismatisch) return prisma.Hell;
            double k = Skala(); bool war = Hell;
            try { return Glas.Helligkeit((int)((Left + PilleLinks(b)) * k), (int)((Top + Rand) * k), (int)(b * k), (int)(h * k), (int)(Rand * k)) > (war ? .46 : .56); } catch { return war; }
        }

        // Zeichnet Windows wirklich Glas? Nach dem Erscheinen und nach jedem Kabelwechsel gleich ein paarmal hinsehen.
        // Ein auf Akku gestartetes Programm bekommt von Windows kein Glas, auch später nicht. Eins, das mit Kabel gestartet ist, behält es.
        // Fehlt das Glas und steckt das Kabel wieder, startet sich die Island deshalb einmal still neu.
        void Stromwechsel()
        {
            bool netz = WF.SystemInformation.PowerStatus.PowerLineStatus == WF.PowerLineStatus.Online || debug != null && File.Exists(System.IO.Path.Combine(debug, "netz"));
            Notiz("STROM Kabel " + netz + ", Glas fehlt " + glasTot);
            if (glasTot && netz) NeuStarten(); else { GlasPruefen(); Nachsehen(); }
        }
        void NeuStarten()
        {
            if (meldung != null || schlange.Count > 0) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; t.Tick += (s, e) => { t.Stop(); NeuStarten(); }; t.Start(); return; }      // keine Meldung abschneiden
            try
            {
                var a = Environment.GetCommandLineArgs().Skip(1).ToList(); int i = a.IndexOf("--warte"); if (i >= 0) a.RemoveRange(i, 2); a.Remove("--still");
                a.Add("--still"); a.Add("--warte"); a.Add(Process.GetCurrentProcess().Id.ToString());
                Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, string.Join(" ", a.Select(x => "\"" + x + "\"").ToArray())) { UseShellExecute = false });
                Notiz("NEUSTART"); tray.Visible = false; Application.Current.Shutdown();
            }
            catch (Exception ex) { Notiz("NEUSTART " + ex.Message); }
        }
        void Nachsehen() { schnellNoch = 14; schnell.Start(); }
        void GlasLebt()
        {
            if (kerbeGewaehlt || Prismatisch || !glasGeht || !IsVisible || deckung < .97) return;
            double k = Skala(), w = b.Wert, hh = h.Wert; int x = (int)((Left + PilleLinks(w)) * k), oben = (int)((Top + Rand + y.Wert) * k); bool hell = Hell;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool tot = false; try { tot = Glas.Tot(x, oben, (int)(w * k), (int)(hh * k), k, hell); } catch { }
                if (tot) Dispatcher.BeginInvoke(new Action(() => { if (glasTot) return; glasTot = true; GlasPruefen(); }));
            });
        }

        void GlasPruefen()
        {
            bool geht = glas != null && !glasTot && Glas.Moeglich(); if (!folgt && ++glasZaehler % 5 == 0) GlasLebt();
            if (geht != glasGeht) { glasGeht = geht; Notiz("GLAS " + geht); GlasStil(); }
            if (kerbeGewaehlt || Prismatisch || glasLaeuft || !IsVisible || folgt) return;
            double b = this.b.Wert, h = this.h.Wert; bool neu = Hell; glasLaeuft = true;
            double k = Skala(); int x = (int)((Left + PilleLinks(b)) * k), y = (int)((Top + Rand) * k); bool war = Hell;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { neu = Glas.Helligkeit(x, y, (int)(b * k), (int)(h * k), (int)(Rand * k)) > (war ? .46 : .56); } catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    glasLaeuft = false; if (kerbeGewaehlt || Prismatisch || neu == Hell) return;
                    Hell = neu; GlasStil(); if (modus != Modus.Weg && IsVisible) Zeige(false);
                }));
            });
        }

        // ---------- Bausteine ----------
        static Color Farbe(Zustand z) { return z == Zustand.Wartet ? Orange : z == Zustand.Fertig ? Gruen : z == Zustand.Fehler ? Rot : Blau; }
        // Farbige Schrift braucht mehr Kontrast als farbige Symbole
        static Color TextFarbe(Zustand z) { return z == Zustand.Wartet ? W("#FFC466", "#8A4300") : z == Zustand.Fertig ? W("#7BF09A", "#0A5F27") : z == Zustand.Fehler ? W("#FFA39C", "#A81008") : Blau; }
        static Color TextFarbe(Aufgabe a) { return a.Projekt ? Blau : TextFarbe(a.Zustand); }
        static string Zeichen(Zustand z) { return z == Zustand.Wartet ? "!" : z == Zustand.Fertig ? "✓" : z == Zustand.Fehler ? "×" : ""; }

        static TextBlock T(string t, double g, Color f, bool fett, double max, int zeilen)
        {
            var b = new TextBlock { Text = t, FontSize = g, Foreground = B(f), FontWeight = fett ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            if (max > 0) b.MaxWidth = max;
            if (zeilen > 1) { b.TextWrapping = TextWrapping.Wrap; b.LineHeight = Math.Round(g * 1.4); b.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; b.MaxHeight = b.LineHeight * zeilen; }
            return b;
        }

        static string Dauer(TimeSpan t)
        {
            if (t.TotalSeconds < 60) return Math.Max(1, (int)t.TotalSeconds) + Wort.S(" Sek", " sec");
            if (t.TotalMinutes < 60) return (int)t.TotalMinutes + Wort.S(" Min", " min");
            return (int)t.TotalHours + Wort.S(" Std ", " h ") + t.Minutes + Wort.S(" Min", " min");
        }

        TextBlock Uhr(Aufgabe a, double g)
        {
            var b = T("", g, Grau, false, 0, 1);
            Action u = () => b.Text = a.Ungelesen ? Wort.S("vor " + Dauer(DateTime.UtcNow - a.Ende), Dauer(DateTime.UtcNow - a.Ende) + " ago") : Dauer(DateTime.UtcNow - a.Beginn);
            u(); sekunden.Add(u); return b;
        }

        // Ring: füllt sich mit den erledigten Schritten; ohne Aufgabenliste dreht er sich
        FrameworkElement Ring(Aufgabe a, double d)
        {
            var g = new Grid { Width = d, Height = d, VerticalAlignment = VerticalAlignment.Center };
            var f = Farbe(a.Zustand);
            if (a.Projekt) { g.Children.Add(Punkt(Blau, "", d)); return g; }
            if (a.Zustand != Zustand.Arbeitet) { g.Children.Add(Punkt(f, Zeichen(a.Zustand), d)); if (a.Zustand == Zustand.Wartet) Puls(g, 0.45); return g; }
            double dick = Math.Max(2.5, d / 8);
            g.Children.Add(new Ellipse { Stroke = B(Spur), StrokeThickness = dick });
            bool plan = a.Schritte.Count > 0 || a.Prozent >= 0;
            double anteil = plan ? Math.Max(0.05, Math.Min(0.999, a.Prozent >= 0 ? a.Prozent / 100.0 : (double)a.Erledigt / a.Schritte.Count)) : 0.28;
            var bogen = new System.Windows.Shapes.Path { Data = Bogen(d, dick, anteil), Stroke = B(f), StrokeThickness = dick, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            g.Children.Add(bogen);
            if (plan) { var p = new Ellipse { Width = d * .3, Height = d * .3, Fill = B(f) }; g.Children.Add(p); Puls(p, 0.25); }
            else if (SystemParameters.ClientAreaAnimation)
            {
                var dreh = new RotateTransform(0, d / 2, d / 2); bogen.RenderTransform = dreh;
                var an = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = Seit(1.4) }; Timeline.SetDesiredFrameRate(an, 20);
                dreh.BeginAnimation(RotateTransform.AngleProperty, an);
            }
            return g;
        }

        public static bool Ruhig;
        static TimeSpan Seit(double takt) { return TimeSpan.FromSeconds(-(DateTime.UtcNow.TimeOfDay.TotalSeconds % takt)); }
        static void Puls(UIElement e, double bis)
        {
            if (Ruhig || !SystemParameters.ClientAreaAnimation) return;
            var an = new DoubleAnimation(1, bis, TimeSpan.FromSeconds(0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = Seit(1.8), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(an, 8); e.BeginAnimation(OpacityProperty, an);
        }

        static Geometry Bogen(double d, double dick, double anteil)
        {
            double r = (d - dick) / 2, m = d / 2, w = anteil * 2 * Math.PI;
            var fig = new PathFigure { StartPoint = new Point(m, m - r) };
            fig.Segments.Add(new ArcSegment(new Point(m + r * Math.Sin(w), m - r * Math.Cos(w)), new Size(r, r), 0, anteil > 0.5, SweepDirection.Clockwise, true));
            var geo = new PathGeometry(); geo.Figures.Add(fig); return geo;
        }

        static FrameworkElement Punkt(Color f, string zeichen, double d)
        {
            var g = new Grid { Width = d, Height = d, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Ellipse { Fill = B(f) });
            var p = new System.Windows.Shapes.Path { Stroke = Brushes.Black, StrokeThickness = d * .115, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            string s = zeichen == "✓" ? "M.29,.52 L.44,.67 L.71,.35" : zeichen == "×" ? "M.34,.34 L.66,.66 M.66,.34 L.34,.66" : zeichen == "!" ? "M.5,.26 L.5,.54 M.5,.73 L.5,.735" : "M.5,.5 L.5,.505";
            var geo = Geometry.Parse(s).Clone(); geo.Transform = new ScaleTransform(d, d); p.Data = geo; g.Children.Add(p);
            return g;
        }

        // ---------- Kleine Pille ----------
        FrameworkElement Kompakt()
        {
            var a = aufgaben[0];
            var z = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 13, 0) };
            z.Children.Add(Ring(a, 18));
            string text; Color farbe = Schrift;
            var jetzt = a.Schritte.FirstOrDefault(s => s.Status == "in_progress");
            if (a.Zustand == Zustand.Wartet) { text = a.WarteArt; farbe = TextFarbe(a.Zustand); }
            else if (a.Ungelesen) { text = (a.Projekt ? Wort.S("Neu: ", "New: ") : a.Zustand == Zustand.Fehler ? Wort.S("Hängt: ", "Stuck: ") : Wort.S("Fertig: ", "Done: ")) + a.Titel; farbe = TextFarbe(a); }
            else if (a.Kskn) text = a.Id == "kskn-head" ? a.Titel : a.Wer + ": " + a.Titel;
            else text = jetzt != null ? jetzt.Text : a.Detail;
            var t = T(text, 12.5, farbe, true, 220, 1); t.Margin = new Thickness(9, 0, 0, 1); z.Children.Add(t);
            if (a.Zustand == Zustand.Arbeitet)
            {
                FrameworkElement r = a.Prozent >= 0 ? T("ca. " + a.Prozent + " %", 12, Grau, false, 0, 1) : a.Schritte.Count > 0 ? T(a.Erledigt + "/" + a.Schritte.Count, 12, Grau, false, 0, 1) : Uhr(a, 12);
                r.Margin = new Thickness(10, 0, 0, 1); z.Children.Add(r);
            }
            if (aufgaben.Count > 1)
            {
                bool gruen = !a.Ungelesen && aufgaben.Any(x => x.Ungelesen);
                var mehr = new Border { Background = B(gruen ? Color.FromArgb(110, Gruen.R, Gruen.G, Gruen.B) : Leise), CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 0, 6, 1), Height = 17, Margin = new Thickness(9, 0, -4, 0), VerticalAlignment = VerticalAlignment.Center, Child = T("+" + (aufgaben.Count - 1), 11, Schrift, true, 0, 1) };
                z.Children.Add(mehr);
            }
            var voll = limitAn ? Limitring(15) : null; if (voll != null) { voll.Margin = new Thickness(10, 0, -3, 0); z.Children.Add(voll); }
            return new Grid { Height = 32, Children = { z } };
        }

        // ---------- Aufgeklappt ----------
        FrameworkElement Liste()
        {
            var s = new StackPanel { Width = 396, Margin = new Thickness(8) };
            int n = 0;
            foreach (var a in aufgaben.Take(5)) s.Children.Add(Zeile(a, n++ == 0 || a.Schritte.Count > 0 && aufgaben.Count <= 2));
            if (aufgaben.Count > 5) { var t = T(Wort.S("und ", "and ") + (aufgaben.Count - 5) + Wort.S(" weitere", " more"), 12, Grau, false, 0, 1); t.Margin = new Thickness(50, 2, 0, 8); s.Children.Add(t); }
            var ring = limitAn ? Limitring(15) : null;
            if (ring != null)
            {
                var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(17, 4, 12, 7) }; var t = T("Limit " + limit.Text, 11.5, Grau, false, 340, 1); t.Margin = new Thickness(17, 0, 0, 1); l.Children.Add(ring); l.Children.Add(t); s.Children.Add(l);
            }
            return new Grid { Children = { s } };
        }

        FrameworkElement Zeile(Aufgabe a, bool gross)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ring = Ring(a, 24); ring.HorizontalAlignment = HorizontalAlignment.Left; ring.VerticalAlignment = VerticalAlignment.Top; ring.Margin = new Thickness(0, 6, 0, 0); g.Children.Add(ring);
            var m = new StackPanel(); Grid.SetColumn(m, 1); g.Children.Add(m);
            var titel = T(a.Titel, 13.5, Schrift, true, 0, 1); m.Children.Add(titel);
            bool laeuft = a.Zustand == Zustand.Arbeitet; string unten = laeuft ? a.Detail : Kopf(a);
            if (a.Zustand == Zustand.Fertig && a.Hintergrund > 0) unten = Wort.S("Fertig, im Hintergrund läuft noch etwas", "Done, something is still running in the background");
            var u = T(unten, 12, laeuft ? Grau : TextFarbe(a), !laeuft, 0, 1); u.HorizontalAlignment = HorizontalAlignment.Left; u.Margin = new Thickness(0, 1, 0, 0); m.Children.Add(u);
            var antwort = Antworten(a); if (antwort != null) { antwort.Margin = new Thickness(0, 5, -52, 2); m.Children.Add(antwort); }
            else if (!laeuft && !string.IsNullOrEmpty(a.Detail)) { bool zwei = kurzAn && a.Zustand == Zustand.Fertig && !string.IsNullOrEmpty(a.Kurz); var d = T(zwei ? a.Kurz : a.Detail, 12, Grau, false, 0, zwei ? 6 : 2); d.HorizontalAlignment = HorizontalAlignment.Left; m.Children.Add(d); }
            var uhr = Uhr(a, 12); uhr.VerticalAlignment = VerticalAlignment.Top; uhr.Margin = new Thickness(12, 2, 0, 0); Grid.SetColumn(uhr, 2); g.Children.Add(uhr);

            if (a.Prozent >= 0)
            {
                var spur = new Grid { Height = 4, Margin = new Thickness(0, 9, 0, 2) };
                spur.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(2, a.Prozent), GridUnitType.Star) }); spur.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - a.Prozent, GridUnitType.Star) });
                var grund = new Border { CornerRadius = new CornerRadius(2), Background = B(Spur) }; Grid.SetColumnSpan(grund, 2); spur.Children.Add(grund);
                spur.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = B(Blau) }); m.Children.Add(spur);
            }
            if (a.Schritte.Count > 0)
            {
                var balken = new Grid { Height = 4, Margin = new Thickness(0, 9, 0, 2) };
                for (int i = 0; i < a.Schritte.Count; i++)
                {
                    balken.ColumnDefinitions.Add(new ColumnDefinition());
                    string st = a.Schritte[i].Status;
                    var teil = new Border { CornerRadius = new CornerRadius(2), Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0), Background = B(st == "completed" ? Farbe(a.Zustand == Zustand.Fertig ? Zustand.Fertig : Zustand.Arbeitet) : st == "in_progress" ? W("#B5DAFF", "#4D9BF5") : Spur) };
                    if (st == "in_progress" && a.Zustand == Zustand.Arbeitet) Puls(teil, 0.4);
                    Grid.SetColumn(teil, i); balken.Children.Add(teil);
                }
                Grid.SetColumnSpan(balken, 2); Grid.SetColumn(balken, 1);
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(balken, 1); g.Children.Add(balken);
                if (gross && a.Zustand != Zustand.Fertig)
                {
                    var l = Schrittliste(a); Grid.SetRow(l, 2); Grid.SetColumn(l, 1); Grid.SetColumnSpan(l, 2); g.Children.Add(l);
                }
            }
            return Klickbar(g, new Thickness(12, 9, 12, 10), 18, () => Oeffne(a));
        }

        static FrameworkElement Schrittliste(Aufgabe a)
        {
            var s = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
            // Bei langen Listen das Stück rund um den aktuellen Schritt zeigen
            int jetzt = Math.Max(0, a.Schritte.FindIndex(x => x.Status == "in_progress")), von = Math.Max(0, Math.Min(jetzt - 2, a.Schritte.Count - 7));
            foreach (var x in a.Schritte.Skip(von).Take(7))
            {
                bool fertig = x.Status == "completed", dran = x.Status == "in_progress";
                var z = new DockPanel { Margin = new Thickness(0, 2.5, 0, 2.5) };
                FrameworkElement p = fertig ? Haken() : new Ellipse { Width = 7, Height = 7, Fill = dran ? B(Blau) : null, Stroke = dran ? null : B(Grau), StrokeThickness = 1.2, Margin = new Thickness(3, 0, 3, 0) };
                p.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(p, Dock.Left); z.Children.Add(p);
                var t = T(x.Text, 12, dran ? Schrift : Grau, dran, 0, 1); t.Margin = new Thickness(9, 0, 0, 0); z.Children.Add(t);
                s.Children.Add(z);
            }
            return s;
        }

        static FrameworkElement Haken() { return new System.Windows.Shapes.Path { Width = 13, Height = 13, Data = Geometry.Parse("M2.5,7 L5.5,10 L11,3.8"), Stroke = B(Blau), StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }; }

        // ---------- Meldung ----------
        FrameworkElement MeldungsBild(Meldung m, bool neu)
        {
            var g = new Grid { Width = 396, Margin = new Thickness(18, 15, 16, 16) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(MeldungsZeichen(m.Farbe, m.Zeichen, 34, neu));
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(s, 1); g.Children.Add(s);
            s.Children.Add(T(m.Kopf, 14, m.A == null ? Schrift : TextFarbe(m.A), true, 0, 1));
            if (m.A != null) { var t = T(m.A.Titel, 12.5, Schrift, true, 0, 1); t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(0, 1, 0, 0); s.Children.Add(t); }
            var antwort = m.A == null ? null : Antworten(m.A);
            if (antwort == null && !string.IsNullOrEmpty(m.Text)) { var t = T(m.Text, 12, Grau, false, 0, m.A == null ? 7 : 3); t.Margin = new Thickness(0, 2, 0, 0); s.Children.Add(t); }
            if (m.Tat != null)
            {
                var tat = Knopf(T(m.Knopf, 12.5, Schrift, true, 0, 1), new Thickness(14, 6, 14, 7), new Thickness(14, 0, 0, 0), () => { meldung = null; m.Tat(); Aktualisiere(); }); tat.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(tat, 2); g.Children.Add(tat);
            }
            if (m.A == null) return new Grid { Children = { g } };
            var knopf = Klickbar(T(Wort.S("Öffnen", "Open"), 12.5, Schrift, true, 0, 1), new Thickness(14, 6, 14, 7), 15, () => Oeffne(m.A));
            knopf.Background = B(Leise); knopf.Tag = Leise; knopf.VerticalAlignment = VerticalAlignment.Center; knopf.Margin = new Thickness(14, 0, 0, 0); Grid.SetColumn(knopf, 2); g.Children.Add(knopf);
            if (antwort != null)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                antwort.Margin = new Thickness(0, 9, 0, 0); Grid.SetRow(antwort, 1); Grid.SetColumnSpan(antwort, 3); g.Children.Add(antwort);
            }
            var ganz = new Grid { Background = Brushes.Transparent, Children = { g } };
            ganz.MouseLeftButtonUp += (o, e) => { if (!e.Handled) Oeffne(m.A); };
            return ganz;
        }

        // ---------- Menü ----------
        void Menue(bool auf) { menueAuf = auf; menueMehr = false; menueBis = DateTime.UtcNow.AddSeconds(12); if (!auf) { drueber = false; wegSeit = DateTime.MinValue; } Aktualisiere(); }

        FrameworkElement MehrBild()
        {
            var s = new StackPanel { Width = 380, Margin = new Thickness(16, 13, 16, 15) }; var innen = new Thickness(14, 7, 14, 8); var abstand = new Thickness(0, 7, 0, 0);
            var kopf = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-7, 0, 0, 5) };
            kopf.Children.Add(Klickbar(new System.Windows.Shapes.Path { Width = 10, Height = 10, Data = Geometry.Parse("M7,1 L3,5 L7,9"), Stroke = B(Schrift), StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }, new Thickness(7), 12, () => { menueMehr = false; Aktualisiere(); }));
            var t = T(Wort.S("Mehr", "More"), 14, Schrift, true, 0, 1); t.Margin = new Thickness(5, 0, 0, 0); kopf.Children.Add(t); s.Children.Add(kopf);
            var sprache = new Grid { Margin = new Thickness(0, 0, 0, 5) }; for (int i = 0; i < 3; i++) sprache.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 1 ? new GridLength(8) : new GridLength(1, GridUnitType.Star) });
            foreach (bool en in new[] { false, true })
            {
                bool wahl = en; var k = Knopf(T(en ? "English" : "Deutsch", 12.5, Schrift, true, 0, 1), innen, new Thickness(0), () => { Wort.Wahl = wahl ? "en" : "de"; SpeichereConfig(); Aktualisiere(); }); ((TextBlock)k.Child).HorizontalAlignment = HorizontalAlignment.Center;
                k.BorderThickness = new Thickness(1.6); k.BorderBrush = B(en == Wort.Englisch ? Blau : Colors.Transparent); Grid.SetColumn(k, en ? 2 : 0); sprache.Children.Add(k);
            }
            s.Children.Add(sprache);
            s.Children.Add(Schalter(Wort.S("Tropfen-Sound", "Droplet sound"), ton ? Wort.S("Beim Starten und Beenden der Island", "When the Island starts and quits") : Wort.S("Gerade still, weil der Ton aus ist", "Silent right now because sound is off"), klangAn, () => { klangAn = !klangAn; if (Tropft) Klangprobe(); }));
            if (Kennung != null) s.Children.Add(Schalter(Wort.S("Mit Claude starten", "Start with Claude"), Wort.S("Geht mit Claude auf und zu, App oder Terminal", "Opens and closes with Claude, app or terminal"), mitClaude, () => { mitClaude = !mitClaude; SpeichereConfig(); if (mitClaude) Mitlauf.Wecke(Kennung); }));
            if (klangAn)
            {
                var klaenge = new Grid { Margin = new Thickness(0, 2, 0, 5) }; for (int i = 0; i < 5; i++) klaenge.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(8) : new GridLength(1, GridUnitType.Star) });
                var worte = new[] { Wort.S("Tief", "Deep"), Wort.S("Hell", "Bright"), Wort.S("Wasser", "Water") };
                for (int i = 0; i < 3; i++)
                {
                    string name = Tropfenklang.Namen[i]; var k = Knopf(T(worte[i], 12.5, Schrift, true, 0, 1), innen, new Thickness(0), () => { Tropfenklang.Wahl = name; SpeichereConfig(); Aktualisiere(); if (Tropft) Klangprobe(); }); ((TextBlock)k.Child).HorizontalAlignment = HorizontalAlignment.Center;
                    k.BorderThickness = new Thickness(1.6); k.BorderBrush = B(name == Tropfenklang.Wahl ? Blau : Colors.Transparent); Grid.SetColumn(k, i * 2); klaenge.Children.Add(k);
                }
                s.Children.Add(klaenge);
            }
            if (projekt != null) s.Children.Add(Schalter(Wort.S("Projekt-Meldungen", "Project messages"), Wort.S("Neues aus Claude-Projekten in der Cloud zeigen", "Show news from Claude projects in the cloud"), projekt.An, () => projekt.An = !projekt.An));
            if (Neuheit.Eingerichtet) s.Children.Add(Schalter(Wort.S("Nach Updates sehen", "Check for updates"), Wort.S("Einmal am Tag, du entscheidest per Klick. Jetzt: ", "Once a day, you decide with a click. Now: ") + Neuheit.Nummer, updatesAn, () => updatesAn = !updatesAn));
            s.Children.Add(Knopf(T(Wort.S("Fertiges ausblenden", "Clear finished tasks"), 12.5, Schrift, true, 0, 1), innen, abstand, () => { Abhaken(null); Menue(false); }));
            s.Children.Add(Knopf(T(Wort.S("In die Mitte setzen", "Move to the center"), 12.5, Schrift, true, 0, 1), innen, abstand, () => { lage = 0.5; Platziere(); SpeichereConfig(); }));
            s.Children.Add(Knopf(T(Wort.S("Claude Island beenden", "Quit Claude Island"), 12.5, TextFarbe(Zustand.Fehler), true, 0, 1), innen, abstand, Verabschieden));
            return new Grid { Children = { s } };
        }

        FrameworkElement MenueBild()
        {
            if (menueMehr) return MehrBild();
            var s = new StackPanel { Width = 380, Margin = new Thickness(16, 13, 16, 15) };
            var kopf = new DockPanel(); var zu = Klickbar(new System.Windows.Shapes.Path { Width = 10, Height = 10, Data = Geometry.Parse("M1,1 L9,9 M9,1 L1,9"), Stroke = B(Schrift), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }, new Thickness(7), 12, () => Menue(false));
            DockPanel.SetDock(zu, Dock.Right); kopf.Children.Add(zu); kopf.Children.Add(T(Wort.S("Stil der Island", "Island style"), 14, Schrift, true, 0, 1)); s.Children.Add(kopf);
            var wahl = new Grid { Margin = new Thickness(0, 9, 0, 0) }; for (int i = 0; i < 5; i++) wahl.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(8) : new GridLength(1, GridUnitType.Star) });
            var karten = new[] { Glaskarte("Liquid Glass", Wort.S("Milchig, weich", "Frosted, soft"), 0), Glaskarte("Prism Wrap", Wort.S("Klar, bricht Licht", "Clear, bends light"), 1), Glaskarte("Notch", Wort.S("Schwarz, am Rand", "Black, on the edge"), 2) }; for (int i = 0; i < 3; i++) { Grid.SetColumn(karten[i], i * 2); wahl.Children.Add(karten[i]); } s.Children.Add(wahl);
            string wert = limit.Text, rest = Fokusrest(); int n = tagebuch.Anzahl;
            var l = new StackPanel { Margin = new Thickness(0, 7, 0, 0) }; s.Children.Add(l);
            l.Children.Add(Schalter(Wort.S("Schnellauftrag", "Quick task"), kuerzelBelegt ? Wort.S("Strg + Alt + I ist von einem anderen Programm belegt", "Ctrl + Alt + I is taken by another program") : Wort.S("Strg + Alt + I drücken, Satz tippen, Enter", "Press Ctrl + Alt + I, type, hit Enter"), schnellAn, () => { schnellAn = !schnellAn; Kuerzeln(); }));
            l.Children.Add(Schalter(Wort.S("Limit-Anzeige", "Usage limit"), !limitAn ? Wort.S("Ring zeigt, wie viel vom Claude-Limit weg ist", "A ring shows how much of your limit is used") : wert ?? Wort.S("Claude hat noch keine Werte hinterlegt", "No values from Claude yet"), limitAn, () => limitAn = !limitAn));
            l.Children.Add(Schalter(Wort.S("Kurzfassung", "Summary"), Wort.S("Zwei Sätze zu jeder fertigen Aufgabe", "Two sentences for every finished task"), kurzAn, () => kurzAn = !kurzAn));
            l.Children.Add(Schalter(Wort.S("Fokus", "Focus"), rest ?? Wort.S("Eine Stunde Ruhe, nur Rückfragen kommen durch", "One quiet hour, only questions get through"), Fokus, () => fokusBis = Fokus ? DateTime.MinValue : DateTime.UtcNow.AddHours(1)));
            l.Children.Add(Schalter(Wort.S("Tagesrückblick", "Daily review"), !tagAn || n == 0 ? Wort.S("Abends um 20 Uhr, was Claude geschafft hat", "At 8 pm, what Claude got done today") : Wort.S("Heute ", "Today ") + Aufgaben(n) + ", " + Dauer(tagebuch.Zeit), tagAn, () => tagAn = !tagAn));
            var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0) }; var rand = new Thickness(0, 0, 8, 0); var innen = new Thickness(14, 5, 14, 6);
            r.Children.Add(Knopf(T(ton ? Wort.S("Ton: an", "Sound: on") : Wort.S("Ton: aus", "Sound: off"), 12.5, Schrift, true, 0, 1), innen, rand, () => { ton = !ton; if (ton) Klang.Spiele(false); SpeichereConfig(); Aktualisiere(); }));
            r.Children.Add(Knopf(T(pause ? Wort.S("Meldungen: aus", "Alerts: off") : Wort.S("Meldungen: an", "Alerts: on"), 12.5, Schrift, true, 0, 1), innen, rand, () => { pause = !pause; Aktualisiere(); }));
            if (tagAn && n > 0) r.Children.Add(Knopf(T(Wort.S("Heute", "Today"), 12.5, Schrift, true, 0, 1), innen, rand, () => { menueAuf = false; TagZeigen(); }));
            if (neuheit.Neu != null && !updateLaeuft) { var u = Knopf(T(Wort.S("Update auf ", "Update to ") + neuheit.Neu, 12.5, Schrift, true, 0, 1), new Thickness(14, 6, 14, 7), new Thickness(0, 9, 0, 0), Aktualisieren); ((TextBlock)u.Child).HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(u); }
            r.Children.Add(Knopf(T(Wort.S("Mehr …", "More …"), 12.5, Schrift, true, 0, 1), innen, new Thickness(0), () => { menueMehr = true; menueBis = DateTime.UtcNow.AddSeconds(12); Aktualisiere(); }));
            s.Children.Add(r); return new Grid { Children = { s } };
        }

        FrameworkElement Schalter(string name, string text, bool an, Action klick)
        {
            var z = new DockPanel(); var knauf = new Ellipse { Width = 16, Height = 16, Fill = Brushes.White, HorizontalAlignment = an ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(2) };
            var bahn = new Border { Width = 34, Height = 20, CornerRadius = new CornerRadius(10), Background = B(an ? Gruen : Spur), Child = knauf, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }; DockPanel.SetDock(bahn, Dock.Right); z.Children.Add(bahn);
            var t = new StackPanel(); t.Children.Add(T(name, 12.5, Schrift, true, 0, 1)); t.Children.Add(T(text, 11.5, Grau, false, 0, 1)); z.Children.Add(t);
            var k = Klickbar(z, new Thickness(9, 5, 9, 6), 12, () => { klick(); SpeichereConfig(); Aktualisiere(); }); k.Margin = new Thickness(-9, 0, -9, 0); return k;
        }

        // ---------- Zusätze ----------
        string Fokusrest() { return Fokus ? Wort.S("Noch ", "") + Math.Ceiling((fokusBis - DateTime.UtcNow).TotalMinutes) + Wort.S(" Min, nur Rückfragen kommen durch", " min left, only questions get through") : null; }
        static string Aufgaben(int n) { return n == 1 ? Wort.S("1 Aufgabe", "1 task") : n + Wort.S(" Aufgaben", " tasks"); }

        // Kleiner Ring: das knappere der beiden Fenster. Ohne Werte von Claude kein Ring.
        FrameworkElement Limitring(double d)
        {
            var f = limit.Knapp; if (f == null) return null; var c = f.Prozent >= 90 ? Rot : f.Prozent >= 70 ? Orange : Gruen; var g = new Grid { Width = d, Height = d, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Ellipse { Stroke = B(Spur), StrokeThickness = 2.6 });
            if (f.Prozent > 0) g.Children.Add(new System.Windows.Shapes.Path { Data = Bogen(d, 2.6, Math.Max(.03, Math.Min(.999, f.Prozent / 100))), Stroke = B(c), StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            return g;
        }

        void UpdateMelden()
        {
            Notiz("UPDATE " + (neuheit.Neu ?? "keins") + " " + neuheit.Fehler); if (neuheit.Neu == null || neuheit.Gemeldet == neuheit.Neu) return; neuheit.Gemeldet = neuheit.Neu; SpeichereConfig();
            schlange.Enqueue(new Meldung { Kopf = Wort.S("Neue Version ", "New version ") + neuheit.Neu, Text = Wort.S("Dauert etwa eine halbe Minute, danach startet die Island neu.", "Takes about half a minute, then the Island restarts."), Farbe = Blau, Zeichen = "", Dauer = 12, Knopf = Wort.S("Aktualisieren", "Update"), Tat = Aktualisieren });
        }
        void Aktualisieren()
        {
            if (updateLaeuft) return; updateLaeuft = true; menueAuf = false; Hinweis(Wort.S("Update wird geladen", "Downloading update"), Wort.S("Die Island startet gleich von selbst neu.", "The Island will restart by itself."));
            try { neuheit.Hole(); } catch (Exception ex) { Notiz("UPDATE " + ex.Message); }
            var t = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) }; t.Tick += (s, e) => { t.Stop(); updateLaeuft = false; Hinweis(Wort.S("Das Update hat nicht geklappt", "The update did not work"), Wort.S("Deine bisherige Version läuft weiter. Versuch es später nochmal über das Menü.", "Your current version keeps running. Try again later from the menu.")); }; t.Start();
        }

        void Rueckblick()
        {
            if (!tagAn || pause || Fokus || tagebuch.Anzahl == 0 || tagebuch.Gezeigt == Tagebuch.Heute) return; int st = DateTime.Now.Hour; if (st < 20 && st >= 4) return;
            tagebuch.Gezeigt = Tagebuch.Heute; tagebuch.Sichere(); TagZeigen();
        }
        void TagZeigen()
        {
            schlange.Enqueue(new Meldung { Kopf = Wort.S("Heute: ", "Today: ") + Aufgaben(tagebuch.Anzahl) + " in " + Dauer(tagebuch.Zeit), Text = tagebuch.Zeilen(5, Dauer), Farbe = Gruen, Zeichen = "✓", Dauer = 15 }); Aktualisiere();
        }

        void Kuerzeln()
        {
            UnregisterHotKey(hwnd, 1); kuerzelBelegt = schnellAn && !RegisterHotKey(hwnd, 1, 0x4003, 0x49);      // Strg + Alt + I, ohne Wiederholung
            if (kuerzelBelegt) Notiz("KÜRZEL belegt");
        }
        IntPtr Kuerzel(IntPtr h, int was, IntPtr w, IntPtr l, ref bool erledigt)
        {
            if (was == 0x0312 && w.ToInt32() == 1) { erledigt = true; Eingabe(!eingabeAuf); } return IntPtr.Zero;
        }

        // Nur solange du tippst, darf die Island den Fokus haben. Danach bekommt ihn das vorige Fenster zurück.
        void Eingabe(bool auf)
        {
            if (auf == eingabeAuf) return;
            if (auf)
            {
                vorherVorne = GetForegroundWindow(); menueAuf = false; BaueEingabe(); eingabeAuf = true; Aktualisiere();
                SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) & ~0x08000000); SetForegroundWindow(hwnd); Activate(); Dispatcher.BeginInvoke(new Action(() => eingabe.Focus()), DispatcherPriority.Input); return;
            }
            bool vorne = GetForegroundWindow() == hwnd; eingabeAuf = false; SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000);
            if (vorne && vorherVorne != IntPtr.Zero) SetForegroundWindow(vorherVorne); drueber = false; wegSeit = DateTime.MinValue; Aktualisiere();
        }
        void BaueEingabe()
        {
            if (eingabe != null) return;
            eingabe = new TextBox { MaxLength = 600, TextWrapping = TextWrapping.Wrap, MaxLines = 5, FontSize = 14, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), FocusVisualStyle = null, Cursor = Cursors.IBeam };
            eingabe.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Eingabe(false); } else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; Abschicken(); } };
            eingabe.TextChanged += (s, e) => { if (eingabeAuf) Dispatcher.BeginInvoke(new Action(Nachwachsen), DispatcherPriority.Loaded); };
            Deactivated += (s, e) => { if (eingabeAuf) Eingabe(false); };      // woanders hingeklickt: zu, der Text bleibt stehen
        }
        FrameworkElement EingabeBild()
        {
            var alt = eingabe.Parent as Panel; if (alt != null) alt.Children.Remove(eingabe);
            eingabe.Foreground = eingabe.CaretBrush = B(Schrift); eingabe.SelectionBrush = B(Blau);
            var g = new StackPanel { Width = 388, Margin = new Thickness(18, 13, 18, 14) }; g.Children.Add(T(Wort.S("Was soll Claude tun?", "What should Claude do?"), 11.5, Grau, true, 0, 1)); eingabe.Margin = new Thickness(-2, 5, 0, 7); g.Children.Add(eingabe);
            g.Children.Add(T(Wort.S("Enter öffnet Claude mit deinem Satz, Esc bricht ab", "Enter opens Claude with your text, Esc cancels"), 11.5, Grau, false, 0, 1)); if (IsActive) Dispatcher.BeginInvoke(new Action(() => eingabe.Focus()), DispatcherPriority.Input);
            var ganz = new Grid { Children = { g } }; ganz.MouseLeftButtonUp += (s, e) => eingabe.Focus(); return ganz;
        }
        double eingabeHoehe;
        void Nachwachsen()
        {
            double neu = eingabe.ActualHeight; eingabe.Measure(new Size(388, double.PositiveInfinity)); neu = eingabe.DesiredSize.Height; if (!eingabeAuf || Math.Abs(neu - eingabeHoehe) < 2) return; eingabeHoehe = neu; if (modus == Modus.Eingabe) Zeige(false);
        }
        void Abschicken()
        {
            string t = eingabe.Text.Trim(); if (t == "") { Eingabe(false); return; }
            vorherVorne = IntPtr.Zero; string link = Auftrag.Link(t); eingabe.Text = ""; eingabeHoehe = 0;
            if (debug != null) Notiz("AUFTRAG " + link);
            else try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); } catch (Exception ex) { Notiz(ex.Message); eingabe.Text = t; Hinweis(Wort.S("Claude lässt sich nicht öffnen", "Claude could not be opened"), Wort.S("Ist die Claude-App installiert? Dein Satz steht beim nächsten Mal noch da.", "Is the Claude app installed? Your text will still be there next time.")); }
            Eingabe(false);
        }

        FrameworkElement Glaskarte(string name, string text, int stil)
        {
            bool an = Stil == stil; var s = new StackPanel();
            var probe = new Border { Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 0, 8) };
            if (stil == 2)
            {
                var bild = new Grid { Height = 26, ClipToBounds = true }; bild.Children.Add(new Border { BorderBrush = B(W("#99FFFFFF", "#59000000")), BorderThickness = new Thickness(1.4, 1.4, 1.4, 0), CornerRadius = new CornerRadius(5, 5, 0, 0) });
                bild.Children.Add(new System.Windows.Shapes.Path { Data = Kerbenform(13, 55, 0, 12, 6, 5, 5, false, false, 5), Fill = Brushes.Black, Stroke = B(W("#66FFFFFF", "#33000000")), StrokeThickness = .8, HorizontalAlignment = HorizontalAlignment.Center, Width = 68 }); probe.CornerRadius = new CornerRadius(0); probe.Child = bild;
            }
            else if (stil == 1)
            {
                var v = new GradientStopCollection(); var f = new[] { "#FFFFFF", "#6FE3FF", "#5B6CFF", "#FF5BD1", "#FFB14A", "#FFF27A", "#FFFFFF" }; for (int i = 0; i < f.Length; i++) v.Add(new GradientStop(C(f[i]), i / (f.Length - 1.0)));
                probe.BorderThickness = new Thickness(2.2); probe.BorderBrush = new LinearGradientBrush(v, new Point(0, 0), new Point(1, 1)); probe.Background = Brushes.Transparent;
            }
            else { probe.BorderThickness = new Thickness(1); probe.BorderBrush = B(W("#99FFFFFF", "#40000000")); probe.Background = B(W("#59FFFFFF", "#30000000")); }
            s.Children.Add(probe);
            s.Children.Add(T(name, 12.5, Schrift, true, 0, 1));
            s.Children.Add(T(text, 11.5, Grau, false, 0, 1));
            var k = Knopf(s, new Thickness(10, 11, 8, 10), new Thickness(0), () => { if (Stil == stil) return; if (prisma != null) prisma.Neustart(); Stilwahl(stil); GlasPruefen(); SpeichereConfig(); });
            k.BorderThickness = new Thickness(1.6); k.BorderBrush = B(an ? Blau : Colors.Transparent); return k;
        }

        // ---------- Antworten ----------
        // Knöpfe für die offene Rückfrage dieser Sitzung, sonst null
        FrameworkElement Antworten(Aufgabe a)
        {
            var f = a.Zustand == Zustand.Wartet ? annahme.Fuer(a.Id) : null; if (f == null) return null;
            var s = new StackPanel(); bool frage = f.Optionen.Count > 0;
            var t = T(f.Text, frage ? 12.5 : 11.5, Schrift, false, 0, 6); t.HorizontalAlignment = HorizontalAlignment.Left;
            if (frage) s.Children.Add(t);
            else { t.FontFamily = new FontFamily("Consolas"); s.Children.Add(new Border { Child = t, Background = B(Leise), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 5, 9, 6) }); }
            if (frage)
            {
                int n = 0;
                foreach (var o in f.Optionen.Take(4))
                {
                    var w = o; var z = new DockPanel();
                    var nr = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = B(Leise), VerticalAlignment = VerticalAlignment.Center, Child = new Grid { Children = { T((++n).ToString(), 11.5, Schrift, true, 0, 1) } } };
                    ((FrameworkElement)((Grid)nr.Child).Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
                    DockPanel.SetDock(nr, Dock.Left); z.Children.Add(nr);
                    var st = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; st.Children.Add(T(w.Text, 12.5, Schrift, true, 0, 1));
                    if (!string.IsNullOrEmpty(w.Erklaerung)) st.Children.Add(T(w.Erklaerung, 11.5, Grau, false, 0, 1)); z.Children.Add(st);
                    s.Children.Add(Knopf(z, new Thickness(8, 5, 10, 6), new Thickness(0, 6, 0, 0), () => Antworte(a, f, true, w.Text)));
                }
                return s;
            }
            if (!f.Ja) { var h = T(Wort.S("Zu lang für die Island. Sieh es dir vor einem Ja in Claude an.", "Too long for the Island. Check it in Claude before you say yes."), 11.5, Grau, false, 0, 2); h.Margin = new Thickness(0, 5, 0, 0); s.Children.Add(h); }
            var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
            if (f.Ja) r.Children.Add(Knopf(T(Wort.S("Ja", "Yes"), 12.5, Schrift, true, 0, 1), new Thickness(22, 5, 22, 6), new Thickness(0, 0, 8, 0), () => Antworte(a, f, true, null)));
            r.Children.Add(Knopf(T(Wort.S("Nein", "No"), 12.5, Schrift, true, 0, 1), new Thickness(18, 5, 18, 6), new Thickness(0, 0, 8, 0), () => Antworte(a, f, false, null)));
            if (!f.Ja) r.Children.Add(Knopf(T(Wort.S("In Claude ansehen", "View in Claude"), 12.5, Schrift, true, 0, 1), new Thickness(14, 5, 14, 6), new Thickness(0), () => Oeffne(a)));
            s.Children.Add(r); return s;
        }

        static Border Knopf(UIElement kind, Thickness innen, Thickness aussen, Action klick)
        {
            var k = Klickbar(kind, innen, 13, klick); k.Tag = Leise; k.Background = B(Leise); k.Margin = aussen; return k;
        }

        void Antworte(Aufgabe a, Anfrage f, bool ja, string wahl)
        {
            // Klappt die Island genau unter einem Klick auf, zählt der noch nicht als Antwort
            if ((DateTime.UtcNow - gezeigtSeit).TotalMilliseconds < 600) return;
            bool ok = annahme.Antworte(f, ja, wahl); Notiz("ANTWORT " + (ja ? "ja " : "nein ") + wahl + " | geschickt " + ok);
            if (!ok) { Aktualisiere(); return; }
            beantwortet[a.Id] = DateTime.UtcNow; foreach (var x in aufgaben) if (x.Id == a.Id) { Beantwortet(x); vorher[x.Id] = x.Zustand; }
            meldung = null; Aktualisiere();
        }
        static void Beantwortet(Aufgabe a) { a.Zustand = Zustand.Arbeitet; a.Detail = Wort.S("Antwort geschickt", "Answer sent"); }

        static Border Klickbar(UIElement kind, Thickness innen, double r, Action klick)
        {
            var b = new Border { Child = kind, Padding = innen, CornerRadius = new CornerRadius(r), Background = Brushes.Transparent, Tag = Colors.Transparent };
            b.MouseEnter += (s, e) => b.Background = B((Color)b.Tag == Colors.Transparent ? W("#1FFFFFFF", "#12000000") : W("#5CFFFFFF", "#3D000000"));
            b.MouseLeave += (s, e) => b.Background = B((Color)b.Tag);
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; klick(); };
            return b;
        }

        void Oeffne(Aufgabe a)
        {
            Notiz("ÖFFNEN " + a.HostId);
            if (a.Ungelesen || a.Einmalig && !a.Kskn) Abhaken(a.Id);
            if (a.Projekt) ClaudeNachVorne();
            else if (a.Kskn) OeffneKskn();
            else if (a.HostId != null && System.Text.RegularExpressions.Regex.IsMatch(a.HostId, "^local_[0-9a-f-]+$"))
                try { Process.Start(new ProcessStartInfo("claude://claude.ai/epitaxy/" + a.HostId) { UseShellExecute = true }); } catch (Exception ex) { Notiz(ex.Message); }
            meldung = null; drueber = false; wegSeit = DateTime.MinValue; Aktualisiere();
        }

        // null = alles
        void Abhaken(string id)
        {
            ThreadPool.QueueUserWorkItem(_ => { beobachter.Gelesen(id); if (projekt != null) projekt.Gelesen(id); });
            aufgaben = aufgaben.Where(x => !x.Ungelesen || id != null && x.Id != id).ToList(); Aktualisiere();
        }

        void ClaudeNachVorne()
        {
            IntPtr f = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                var t = new StringBuilder(400); GetWindowText(h, t, 400); uint pid; if (!IsWindowVisible(h) || !t.ToString().EndsWith("Claude")) return true;
                GetWindowThreadProcessId(h, out pid); if (!(Prozess.Pfad((int)pid) ?? "").EndsWith("\\claude.exe", StringComparison.OrdinalIgnoreCase)) return true;
                f = h; return false;
            }, IntPtr.Zero);
            if (f != IntPtr.Zero) { if (IsIconic(f)) ShowWindow(f, 9); SetForegroundWindow(f); return; }
            try { Process.Start(new ProcessStartInfo("claude://claude.ai/") { UseShellExecute = true }); } catch (Exception ex) { Notiz(ex.Message); }
        }

        void OeffneKskn()
        {
            var h = KsknFenster();
            if (h != IntPtr.Zero) { if (IsIconic(h)) ShowWindow(h, 9); SetForegroundWindow(h); return; }
            try { Process.Start(new ProcessStartInfo("wscript.exe", "\"" + System.IO.Path.Combine(ksknOrdner, "KSKN OS.vbs") + "\"") { UseShellExecute = false }); } catch (Exception ex) { Notiz(ex.Message); }
        }

        // ---------- Position ----------
        static Point Maus() { var p = WF.Cursor.Position; return new Point(p.X, p.Y); }
        static double Skala() { return WF.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth; }
        void Ziehen(object s, MouseEventArgs e)
        {
            if (!gedrueckt || eingabeAuf) return;
            if (e.LeftButton != MouseButtonState.Pressed) { gedrueckt = false; return; }
            double dx = (Maus().X - griff.X) / Skala();
            if (!zieht && Math.Abs(dx) > 6) { zieht = true; flaeche.CaptureMouse(); Los(); }
            if (!zieht) return;
            double max = SystemParameters.PrimaryScreenWidth;
            double mitte = Grenze(griffMitte + dx);
            if (Math.Abs(mitte - max / 2) < 14) mitte = max / 2;   // rastet in der Mitte ein
            lage = mitte / max; Schiebe(FensterLinks);
        }
        // Schrift und Glas sind eigene Fenster: beim Ziehen in einem Zug versetzen, sonst läuft eines dem anderen davon
        void Schiebe(double links)
        {
            double k = Skala(); int x = (int)Math.Round(links * k), oben = (int)Math.Round(Top * k); const uint art = 0x0015;      // nur der Ort
            IntPtr d = BeginDeferWindowPos(3); if (d != IntPtr.Zero) d = DeferWindowPos(d, hwnd, IntPtr.Zero, x, oben, 0, 0, art);
            if (d != IntPtr.Zero && glas != null) d = DeferWindowPos(d, glas.Handle, IntPtr.Zero, x, oben, 0, 0, art); if (d != IntPtr.Zero && prisma != null) d = DeferWindowPos(d, prisma.Handle, IntPtr.Zero, x, oben, 0, 0, art);
            if (d == IntPtr.Zero || !EndDeferWindowPos(d)) { Left = links; return; }
            if (prisma != null) prisma.Ort(x, oben, true);
        }
        // Das Fenster bleibt immer ganz auf dem Bildschirm. Am Rand rückt darum die Pille im Fenster zur Seite, damit auch Aufgeklapptes ganz zu sehen ist.
        double Grenze(double m) { double max = SystemParameters.PrimaryScreenWidth, luft = kerbeGewaehlt ? 0 : 110; return Math.Max(luft, Math.Min(max - luft, m)); }
        double Mitte { get { return Grenze(lage * SystemParameters.PrimaryScreenWidth); } }
        double FensterLinks { get { return Math.Max(0, Math.Min(SystemParameters.PrimaryScreenWidth - Breite, Mitte - Breite / 2)); } }
        // Linke Kante einer w breiten Pille im Fenster. Die Notch rastet nahe der Ecke am Seitenrand ein.
        double PilleLinks(double w)
        {
            double x = Mitte - FensterLinks - w / 2; if (!kerbeGewaehlt) return Math.Max(Rand, Math.Min(Breite - Rand - w, x));
            double frei = Breite - w; x = Math.Max(0, Math.Min(frei, x)); if (Breite >= SystemParameters.PrimaryScreenWidth) return x;
            if (FensterLinks <= 0) return Zieht(x); return FensterLinks >= SystemParameters.PrimaryScreenWidth - Breite ? frei - Zieht(frei - x) : x;
        }
        static double Zieht(double luft) { return luft >= 36 ? luft : Math.Max(0, (luft - 18) * 2); }
        void Platziere()
        {
            Left = FensterLinks; Top = 0;
            Los();
        }

        // ---------- Umgebung ----------
        static bool ClaudeVorne()
        {
            uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return (Prozess.Pfad((int)pid) ?? "").EndsWith("\\claude.exe", StringComparison.OrdinalIgnoreCase);
        }
        // Der Fenstertitel der Claude-App lautet "<Chat> — Claude"
        bool ChatImBlick(string titel)
        {
            if (debug != null && File.Exists(System.IO.Path.Combine(debug, "nichtvorne")) || string.IsNullOrEmpty(titel) || !ClaudeVorne()) return false;
            var t = new StringBuilder(400); GetWindowText(GetForegroundWindow(), t, 400);
            return t.ToString().StartsWith(titel + " ", StringComparison.OrdinalIgnoreCase);
        }
        static bool Vollbild()
        {
            var h = GetForegroundWindow(); if (h == IntPtr.Zero) return false;
            var k = new StringBuilder(64); GetClassName(h, k, 64); var n = k.ToString();
            if (n == "Progman" || n == "WorkerW" || n == "Shell_TrayWnd" || n == "XamlExplorerHostIslandWindow" || n == "MultitaskingViewFrame" || n == "ForegroundStaging") return false;
            RECT r; if (!GetWindowRect(h, out r)) return false;
            var b = WF.Screen.PrimaryScreen.Bounds;
            return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom && (GetWindowLong(h, -16) & 0x00C00000) != 0x00C00000;
        }

        void BaueTray()
        {
            SD.Icon ico; try { ico = SD.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); } catch { ico = SD.SystemIcons.Application; }
            tray = new WF.NotifyIcon { Icon = ico, Text = "Claude Island", Visible = true };
            tray.MouseClick += (s, e) => Menue(!menueAuf);      // links wie rechts dasselbe eigene Menü
            Closed += (s, e) => tray.Dispose();
        }

        void LadeConfig()
        {
            try { var o = J.Parse(File.ReadAllText(configPfad)); if (o == null) return; if (o.ContainsKey("ton")) ton = J.True(o, "ton"); if (o.ContainsKey("prisma")) prismaGewaehlt = J.True(o, "prisma"); kerbeGewaehlt = J.True(o, "notch");
                if (o.ContainsKey("schnell")) schnellAn = J.True(o, "schnell"); if (o.ContainsKey("limit")) limitAn = J.True(o, "limit"); if (o.ContainsKey("kurz")) kurzAn = J.True(o, "kurz"); if (o.ContainsKey("rueckblick")) tagAn = J.True(o, "rueckblick"); if (o.ContainsKey("updates")) updatesAn = J.True(o, "updates"); if (o.ContainsKey("tropfen")) klangAn = J.True(o, "tropfen"); if (o.ContainsKey("mitclaude")) mitClaude = J.True(o, "mitclaude"); string klang = J.Str(o, "klang"); if (Tropfenklang.Namen.Contains(klang)) Tropfenklang.Wahl = klang; string wahl = J.Str(o, "sprache"); if (wahl == "de" || wahl == "en") Wort.Wahl = wahl; neuheit.Gemeldet = J.Str(o, "gemeldet") ?? ""; long f = J.Num(o, "fokusBis"); if (f > 0) fokusBis = Beobachter.Epoche.AddMilliseconds(f);
                 if (projekt != null && o.ContainsKey("projekte")) projekt.An = J.True(o, "projekte"); if (o.ContainsKey("lage")) lage = Math.Max(0, Math.Min(1, Convert.ToDouble(o["lage"]))); } catch { }
        }
        void SpeichereConfig()
        {
            try { File.WriteAllText(configPfad, "{\"ton\":" + (ton ? "true" : "false") + ",\"prisma\":" + (prismaGewaehlt ? "true" : "false") + ",\"notch\":" + (kerbeGewaehlt ? "true" : "false") + string.Concat(new[] { "schnell", "limit", "kurz", "rueckblick", "updates", "tropfen", "mitclaude" }.Zip(new[] { schnellAn, limitAn, kurzAn, tagAn, updatesAn, klangAn, mitClaude }, (n, an) => ",\"" + n + "\":" + (an ? "true" : "false")).ToArray()) + ",\"klang\":\"" + Tropfenklang.Wahl + "\"" + (Wort.Wahl == null ? "" : ",\"sprache\":\"" + Wort.Wahl + "\"") + (neuheit.Gemeldet == "" ? "" : ",\"gemeldet\":\"" + neuheit.Gemeldet + "\"") + (Fokus ? ",\"fokusBis\":" + (long)(fokusBis - Beobachter.Epoche).TotalMilliseconds : "") + (projekt == null ? "" : ",\"projekte\":" + (projekt.An ? "true" : "false")) + ",\"lage\":" + lage.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "}"); } catch { }
        }

        // ---------- Nur für Tests ----------
        // Zieht die Island schnell hin und her und misst dabei von außen, wie weit Glas und Schrift auseinanderliegen
        void Ziehprobe()
        {
            double start = Left; int n = 0, weit = 0; bool ende = false; IntPtr g = Prismatisch ? prisma.Handle : glas.Handle; double getrennt = 0, laengste = 0; var uhr = System.Diagnostics.Stopwatch.StartNew();
            Func<int> abstand = () => { RECT a, c; GetWindowRect(hwnd, out a); GetWindowRect(g, out c); return Math.Abs(a.L - c.L); };
            // Windows versetzt die Fenster nacheinander. Zu sehen wäre das nur, wenn die Lücke lange genug für ein Bild offen steht, darum zählt die Dauer
            var faden = new Thread(() => { double seit = -1; while (!ende) { double jetzt = uhr.Elapsed.TotalMilliseconds; if (abstand() == 0) { if (seit >= 0) { getrennt += jetzt - seit; laengste = Math.Max(laengste, jetzt - seit); } seit = -1; } else if (seit < 0) seit = jetzt; Thread.SpinWait(200); } }) { IsBackground = true }; faden.Start();
            zieht = true; Los(); var t = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(8) };
            t.Tick += (s, e) =>
            {
                weit = Math.Max(weit, abstand()); Schiebe(start + Math.Sin(n * .35) * 180); weit = Math.Max(weit, abstand()); if (++n < 120) return;
                t.Stop(); ende = true; faden.Join(500); zieht = false; Schiebe(start);
                Notiz("ZIEHEN größter Abstand " + weit + " Punkte, Lücke je Zug " + (getrennt / n).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms, längste " + laengste.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms");
            }; t.Start();
        }
        void Notiz(string t) { if (debug != null) try { File.AppendAllText(System.IO.Path.Combine(debug, "log.txt"), DateTime.Now.ToString("HH:mm:ss.f") + " " + t + "\r\n"); } catch { } }
        void Bildschirmfoto()
        {
            if (debug == null) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; var m = modus;
            t.Tick += (s, e) =>
            {
                t.Stop(); if (m != modus) return;
                Notiz("MODUS " + m + " Pille " + pille.ActualWidth + "x" + pille.ActualHeight + " Fenster " + ActualHeight);
                if (m == Modus.Weg) return;
                double k = Skala(); int fb = (int)(Breite * k), fh = (int)((pille.ActualHeight + 2 * Rand + 6) * k); var px = Glas.Aufnahme((int)(Left * k), 0, fb, fh, fb, fh);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(fb, fh, 96, 96, PixelFormats.Bgr32, null, px, fb * 4)));
                if (Prismatisch) { enc.Frames.Clear(); enc.Frames.Add(MitIsland(px, fb, fh, k)); }
                using (var f = File.Create(System.IO.Path.Combine(debug, (++bild).ToString("00") + "-" + m + ".png"))) enc.Save(f);
            };
            t.Start();
        }

        // Im Prisma-Stil fehlt die Island in Bildschirmfotos. Für die Testbilder werden Kante und Schrift darum dazugelegt.
        BitmapFrame MitIsland(byte[] px, int fb, int fh, double k)
        {
            int x, yy, w, hh; var z = prisma.Letztes(out x, out yy, out w, out hh); var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawImage(BitmapSource.Create(fb, fh, 96, 96, PixelFormats.Bgr32, null, px, fb * 4), new Rect(0, 0, fb, fh));
                if (z != null) d.DrawImage(BitmapSource.Create(w, hh, 96, 96, PixelFormats.Pbgra32, null, z, w * 4), new Rect(x - (int)(Left * k), yy, w, hh));
                var t = new RenderTargetBitmap(fb, fh, 96 * k, 96 * k, PixelFormats.Pbgra32); t.Render((Visual)Content); d.DrawImage(t, new Rect(0, 0, fb, fh));
            }
            var b = new RenderTargetBitmap(fb, fh, 96, 96, PixelFormats.Pbgra32); b.Render(v); return BitmapFrame.Create(b);
        }

        [DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int n);
        [DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr d, IntPtr h, IntPtr n, int x, int y, int b, int hh, uint f);
        [DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr d);
        delegate bool FensterRuf(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(FensterRuf f, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint m, uint taste);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr n, int x, int y, int w, int hh, uint f);
    }

    static class Klang
    {
        static readonly SoundPlayer Fertig = Bau(new[] { 659.3, 987.8 }, 0.11), Braucht = Bau(new[] { 880.0, 1174.7, 880.0 }, 0.13);
        public static void Spiele(bool braucht) { try { (braucht ? Braucht : Fertig).Play(); } catch { } }
        static SoundPlayer Bau(double[] toene, double abstand)
        {
            const int R = 44100; int n = (int)(R * (toene.Length * abstand + 0.6)); var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(R); w.Write(R * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                double v = 0, t = (double)i / R;
                for (int k = 0; k < toene.Length; k++) { double x = t - k * abstand; if (x > 0) v += Math.Min(1, x * 200) * Math.Exp(-x * 9) * (Math.Sin(2 * Math.PI * toene[k] * x) + .25 * Math.Sin(4 * Math.PI * toene[k] * x)); }
                w.Write((short)(Math.Max(-1, Math.Min(1, v * .22)) * 32000));
            }
            ms.Position = 0; var p = new SoundPlayer(ms); p.Load(); return p;
        }
    }

    static class Programm
    {
        // Dort liegt "<App>\\claude-code-sessions" der Claude-App, je nach Version an anderer Stelle
        static string AppOrdner()
        {
            string neu = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude-Data");
            return Directory.Exists(neu) ? neu : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }

        [STAThread]
        static void Main(string[] args)
        {
            Func<string, string> wert = k => { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; };
            if (args.Contains("--hook")) { Annahme.Hook(Annahme.Pipe(wert("--pipe") ?? "haupt")); return; }
            string eigen = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            string test = wert("--wurzel"), debug = wert("--debug"), hermes = wert("--hermes") ?? (test != null ? null : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hermes"));
            string kskn = wert("--kskn") ?? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(eigen) ?? eigen, "kskn-os");
            int alt; if (int.TryParse(wert("--warte"), out alt)) try { Process.GetProcessById(alt).WaitForExit(8000); } catch { }
            string kennung = "ClaudeIsland-" + (test ?? debug ?? "haupt").Replace('\\', '/'), einstellungen = System.IO.Path.Combine(debug ?? eigen, "einstellungen.json"), wurzel = test ?? Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            // Beim Anmelden wartet erst nur der Wächter auf Claude, außer der Schalter ist aus
            if (args.Contains("--waechter") || args.Contains("--anmeldung") && Mitlauf.An(einstellungen)) { Mitlauf.Wache(kennung, wurzel, test != null, einstellungen, args); return; }
            bool neu; using (var mutex = new Mutex(true, kennung, out neu))
            {
                if (!neu) return;
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Insel.Ruhig = args.Contains("--ruhig"); if (wert("--verzug") != null) Insel.Verzug = int.Parse(wert("--verzug"));
                var insel = new Insel(wurzel, args.Contains("--alle"), debug, einstellungen, hermes, kskn,
                    wert("--app") ?? (test != null ? System.IO.Path.Combine(test, "app") : AppOrdner()), Annahme.Pipe(wert("--pipe") ?? "haupt"), wert("--absender") ?? (test != null ? null : "Claude_pzs8sxrjxfjjc!"),
                    test != null ? System.IO.Path.Combine(test, ".claude.json") : System.IO.Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude.json"), wert("--zweig"));
                insel.fragtClaude = test == null;
                if (test == null || args.Contains("--mitclaude")) { Insel.Kennung = kennung; insel.Mitlaufen(new Mitlauf(wurzel, test != null)); }
                if (test == null && !args.Contains("--still") || args.Contains("--tropfen")) insel.Aufgehen(Wort.S("Claude Island läuft", "Claude Island is running"), Wort.S("Ich melde mich, wenn Claude fertig ist oder dich braucht.", "I will tell you when Claude is done or needs you."));
                string ende = wert("--ende"); if (ende != null) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(ende)) }; t.Tick += (s, e) => app.Shutdown(); t.Start(); }
                app.Run(); GC.KeepAlive(mutex);
            }
        }
    }
}
