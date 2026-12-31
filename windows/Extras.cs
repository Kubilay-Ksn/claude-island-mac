// Zusätze, einzeln im Menü schaltbar: Schnellauftrag, Limit-Anzeige, Kurzfassung, Fokus, Tagesrückblick.
// Alles bleibt auf dem Rechner. Nichts davon ruft eine KI auf oder kostet Nutzung.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ClaudeIsland
{
    // Deutsch oder Englisch. Ohne eigene Wahl im Menü gilt die Sprache von Windows
    static class Wort
    {
        public static string Wahl;      // "de", "en" oder null
        public static bool Englisch { get { return (Wahl ?? System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) != "de"; } }
        public static string S(string deutsch, string englisch) { return Englisch ? englisch : deutsch; }
    }

    // Was heute fertig wurde: nur Titel, Beginn und Ende
    class Tagebuch
    {
        class Eintrag { public string Titel; public DateTime Beginn, Ende; }
        readonly string datei; readonly List<Eintrag> alle = new List<Eintrag>(); public string Gezeigt = "";
        // Der Tag beginnt um 4 Uhr, damit die Nachtschicht noch zum Vortag zählt
        static DateTime Tag(DateTime utc) { return utc.ToLocalTime().AddHours(-4).Date; }
        public static string Heute { get { return Tag(DateTime.UtcNow).ToString("yyyy-MM-dd"); } }

        public Tagebuch(string d)
        {
            datei = d;
            try
            {
                var o = J.Parse(File.ReadAllText(d, Encoding.UTF8)); if (o == null) return; Gezeigt = J.Str(o, "gezeigt") ?? "";
                foreach (var x in J.List(o, "fertig")) alle.Add(new Eintrag { Titel = J.Str(x, "titel") ?? Wort.S("Aufgabe", "Task"), Beginn = Beobachter.Epoche.AddMilliseconds(J.Num(x, "beginn")), Ende = Beobachter.Epoche.AddMilliseconds(J.Num(x, "ende")) });
            }
            catch { }
        }
        public void Merke(string titel, DateTime beginn, DateTime ende)
        {
            if (ende < beginn) beginn = ende; alle.Add(new Eintrag { Titel = titel ?? Wort.S("Aufgabe", "Task"), Beginn = beginn, Ende = ende }); Sichere();
        }
        public void Sichere()
        {
            alle.RemoveAll(e => Tag(e.Ende) < Tag(DateTime.UtcNow));      // nur der laufende Tag
            var o = new Dictionary<string, object> { { "gezeigt", Gezeigt }, { "fertig", alle.Select(e => new Dictionary<string, object> { { "titel", e.Titel }, { "beginn", (long)(e.Beginn - Beobachter.Epoche).TotalMilliseconds }, { "ende", (long)(e.Ende - Beobachter.Epoche).TotalMilliseconds } }).ToArray() } };
            try { File.WriteAllText(datei, new JavaScriptSerializer().Serialize(o), new UTF8Encoding(false)); } catch { }
        }
        public int Anzahl { get { return alle.Count(e => Tag(e.Ende) == Tag(DateTime.UtcNow)); } }
        public TimeSpan Zeit { get { return TimeSpan.FromSeconds(alle.Where(e => Tag(e.Ende) == Tag(DateTime.UtcNow)).Sum(e => (e.Ende - e.Beginn).TotalSeconds)); } }
        // Gleiche Chats zusammengefasst, längste zuerst
        public string Zeilen(int max, Func<TimeSpan, string> dauer)
        {
            var g = alle.Where(e => Tag(e.Ende) == Tag(DateTime.UtcNow)).GroupBy(e => e.Titel).Select(x => new { x.Key, Zeit = TimeSpan.FromSeconds(x.Sum(e => (e.Ende - e.Beginn).TotalSeconds)) }).OrderByDescending(x => x.Zeit).ToList();
            var s = string.Join("\n", g.Take(max).Select(x => dauer(x.Zeit) + "  " + Sprache.Kurz(x.Key, 42)).ToArray());
            return g.Count > max ? s + Wort.S("\nund ", "\nand ") + (g.Count - max) + Wort.S(" weitere", " more") : s;
        }
    }

    // Dein Claude-Limit. Die Werte kommen von Claude Code selbst, hier wird nichts geschätzt: Es wird alle zehn Minuten kurz gestartet und nur
    // nach dem Stand gefragt, ohne Auftrag an ein Modell. Dazu der Wert, den es sich in .claude.json merkt, falls der neuer ist.
    class Limit
    {
        public class Fenster { public double Prozent; public DateTime Neu; }
        public Fenster Kurz, Woche; public DateTime Vom;
        readonly string datei; DateTime stand, geprueft;
        public Limit(string d) { datei = d; }

        DateTime gefragt; public string Fehler;
        static string Programm()
        {
            var orte = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local\\bin") }; orte.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
            foreach (var o in orte) try { var p = Path.Combine(o.Trim().Trim('"'), "claude.exe"); if (Path.IsPathRooted(p) && File.Exists(p)) return p; } catch { }
            return null;
        }
        // Läuft im Hintergrund, dauert ein paar Sekunden.  true: es gibt neue Werte
        public bool Frage()
        {
            if ((DateTime.UtcNow - gefragt).TotalMinutes < 10) return false; gefragt = DateTime.UtcNow; string exe = Programm(); if (exe == null) { Fehler = "claude.exe nicht gefunden"; return false; }
            try
            {
                using (var p = new System.Diagnostics.Process())
                {
                    p.StartInfo = new System.Diagnostics.ProcessStartInfo(exe, "-p --input-format stream-json --output-format stream-json --verbose --setting-sources \"\" --no-session-persistence") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetTempPath() };
                    object antwort = null; var da = new System.Threading.ManualResetEvent(false);
                    p.OutputDataReceived += (s, e) => { if (e.Data == null) { da.Set(); return; } if (!e.Data.Contains("\"control_response\"")) return; antwort = J.Get(J.Get(J.Parse(e.Data), "response"), "response"); da.Set(); };
                    p.Start(); p.BeginOutputReadLine(); p.StandardInput.WriteLine("{\"type\":\"control_request\",\"request_id\":\"limit\",\"request\":{\"subtype\":\"get_usage\"}}"); p.StandardInput.Flush();
                    da.WaitOne(25000); try { p.StandardInput.Close(); } catch { } if (!p.WaitForExit(3000)) p.Kill();
                    var r = J.Get(antwort, "rate_limits"); if (r == null) { Fehler = antwort == null ? "keine Antwort" : "kein Limit gemeldet"; return false; }
                    Kurz = Eins(J.Get(r, "five_hour")); Woche = Eins(J.Get(r, "seven_day")); Vom = DateTime.UtcNow; Fehler = null; return true;
                }
            }
            catch (Exception ex) { Fehler = ex.Message; return false; }
        }

        // true: es gibt neue Werte
        public bool Lies()
        {
            if ((DateTime.UtcNow - geprueft).TotalSeconds < 20) return false; geprueft = DateTime.UtcNow;
            try
            {
                var am = File.GetLastWriteTimeUtc(datei); if (am == stand) return false;
                string t; using (var f = new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) t = r.ReadToEnd();
                var o = J.Parse(t); if (o == null) return false;      // wird gerade geschrieben
                stand = am; Nimm(J.Get(o, "cachedUsageUtilization")); return true;
            }
            catch { return false; }
        }
        void Nimm(object c)
        {
            long am = J.Num(c, "fetchedAtMs"); var vom = am > 0 ? Beobachter.Epoche.AddMilliseconds(am) : stand; if (c == null || vom <= Vom) return;
            var u = J.Get(c, "utilization") ?? c; Kurz = Eins(J.Get(u, "five_hour")); Woche = Eins(J.Get(u, "seven_day")); Vom = vom;
        }
        static Fenster Eins(object x)
        {
            var p = J.Get(x, "utilization"); if (p == null) return null; DateTime d; if (!DateTime.TryParse(J.Str(x, "resets_at"), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out d)) return null;
            try { return new Fenster { Prozent = Math.Max(0, Math.Min(100, Convert.ToDouble(p))), Neu = d }; } catch { return null; }
        }
        // Nach dem Zurücksetzen ist der alte Wert falsch, dann lieber keiner
        static bool Gilt(Fenster f) { return f != null && f.Neu > DateTime.UtcNow; }
        public Fenster Knapp { get { Fenster a = Kurz, b = Woche; if (!Gilt(a)) a = null; if (!Gilt(b)) b = null; return a == null ? b : b == null || a.Prozent >= b.Prozent ? a : b; } }
        public string Text
        {
            get
            {
                var s = new List<string>(); Fenster k = Kurz, w = Woche; if (Gilt(k)) s.Add(Wort.S("5 Std: ", "5 h: ") + Math.Round(k.Prozent) + Wort.S(" %, neu ", " %, resets ") + Wann(k.Neu)); if (Gilt(w)) s.Add(Wort.S("Woche: ", "Week: ") + Math.Round(w.Prozent) + Wort.S(" %, neu ", " %, resets ") + Wann(w.Neu));
                if (s.Count == 0) return null; int alt = (int)(DateTime.UtcNow - Vom).TotalMinutes; if (alt >= 60) s.Add(Wort.S("Stand vor ", "as of ") + (alt < 2880 ? alt / 60 + Wort.S(" Std", " h ago") : alt / 1440 + Wort.S(" Tagen", " days ago")));
                return string.Join("  ·  ", s.ToArray());
            }
        }
        static string Wann(DateTime utc) { var l = utc.ToLocalTime(); return l.Date == DateTime.Now.Date ? l.ToString("HH:mm") : l.ToString("ddd HH:mm", new System.Globalization.CultureInfo(Wort.S("de-DE", "en-US"))); }
    }

    static class Fassung
    {
        // Die ersten beiden Sätze aus Claudes letzter Antwort, wörtlich. Eine Frage am Ende gehört dazu.
        public static string Zwei(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            var z = Sprache.OhneMarkdown(t).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("|") && !x.StartsWith("---")).ToArray();
            var saetze = z.SelectMany(x => Regex.Split(x, @"(?<=[^\s\d.][.!?])\s+(?=[\p{Lu}\d„""])")).Where(x => x.Length > 1).ToList(); if (saetze.Count == 0) return "";
            var wahl = saetze.Take(2).ToList(); var letzter = saetze[saetze.Count - 1]; if (letzter.EndsWith("?") && !wahl.Contains(letzter)) wahl[wahl.Count - 1] = letzter;
            return Sprache.Kurz(string.Join(" ", wahl.ToArray()), 300);
        }
    }

    // Meldet neue Fassungen aus dem öffentlichen Repository und richtet sie auf Klick ein. Fragt einmal am Tag eine kleine Textdatei ab.
    // Nur für die mit installieren.ps1 eingerichtete Island, eine selbst gebaute bleibt unberührt.
    class Neuheit
    {
        public const string Nummer = "1.1.0";      // muss zu version.txt passen, der Test prüft das
        const string Ort = "Kubilay-Ksn/claude-island-mac";
        readonly string zweig; readonly bool probe; DateTime gefragt = DateTime.UtcNow.AddDays(-1).AddSeconds(40); public string Neu, Gemeldet = "", Fehler;
        public Neuheit(string testZweig) { probe = testZweig != null; zweig = testZweig ?? "heads/main"; }
        public static bool Eingerichtet { get { return string.Equals(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude Island"), StringComparison.OrdinalIgnoreCase); } }
        public bool Faellig { get { return Eingerichtet && (DateTime.UtcNow - gefragt).TotalHours >= 24; } }

        public void Frage()
        {
            gefragt = DateTime.UtcNow;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                using (var w = new System.Net.WebClient()) { var t = w.DownloadString("https://raw.githubusercontent.com/" + Ort + "/" + zweig.Substring(6) + "/version.txt").Trim(); if (!Regex.IsMatch(t, @"^\d{1,4}\.\d{1,4}\.\d{1,4}$")) return; Neu = probe || new Version(t) > new Version(Nummer) ? t : null; Fehler = null; }
            }
            catch (Exception ex) { Fehler = ex.Message; gefragt = DateTime.UtcNow.AddHours(-22); }      // offline: in zwei Stunden nochmal
        }

        // Lädt die neue Fassung, baut sie und startet die Island damit neu. Klappt etwas nicht, läuft die alte einfach weiter.
        public void Hole()
        {
            string t = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; $o=Join-Path ([IO.Path]::GetTempPath()) ('claude-island-'+[guid]::NewGuid()); New-Item -ItemType Directory $o | Out-Null; try { "
                + "Invoke-WebRequest -UseBasicParsing 'https://github.com/" + Ort + "/archive/refs/" + zweig + ".zip' -OutFile \"$o\\i.zip\"; Expand-Archive \"$o\\i.zip\" $o; & (Join-Path (Get-ChildItem $o -Directory)[0].FullName 'windows\\installieren.ps1') -OhneAntworten } finally { Remove-Item $o -Recurse -Force }";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(t))) { UseShellExecute = false, CreateNoWindow = true });
        }
    }

    static class Auftrag
    {
        // Offizieller Link der Claude-App: neue Claude-Code-Sitzung mit vorausgefülltem Text
        public static string Link(string text) { return "claude://code/new?q=" + Uri.EscapeDataString(text.Trim()); }
    }
}
