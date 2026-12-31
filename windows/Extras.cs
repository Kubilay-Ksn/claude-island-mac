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
                foreach (var x in J.List(o, "fertig")) alle.Add(new Eintrag { Titel = J.Str(x, "titel") ?? "Aufgabe", Beginn = Beobachter.Epoche.AddMilliseconds(J.Num(x, "beginn")), Ende = Beobachter.Epoche.AddMilliseconds(J.Num(x, "ende")) });
            }
            catch { }
        }
        public void Merke(string titel, DateTime beginn, DateTime ende)
        {
            if (ende < beginn) beginn = ende; alle.Add(new Eintrag { Titel = titel ?? "Aufgabe", Beginn = beginn, Ende = ende }); Sichere();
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
            return g.Count > max ? s + "\nund " + (g.Count - max) + " weitere" : s;
        }
    }

    // Dein Claude-Limit. Die Werte kommen von Claude Code selbst (gemerkt in .claude.json), hier wird nichts geschätzt.
    class Limit
    {
        public class Fenster { public double Prozent; public DateTime Neu; }
        public Fenster Kurz, Woche; public DateTime Vom;
        readonly string datei; DateTime stand, geprueft;
        public Limit(string d) { datei = d; }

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
            var u = J.Get(c, "utilization") ?? c; Kurz = Eins(J.Get(u, "five_hour")); Woche = Eins(J.Get(u, "seven_day")); long am = J.Num(c, "fetchedAtMs"); Vom = am > 0 ? Beobachter.Epoche.AddMilliseconds(am) : stand;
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
                var s = new List<string>(); Fenster k = Kurz, w = Woche; if (Gilt(k)) s.Add("5 Std: " + Math.Round(k.Prozent) + " %, neu " + Wann(k.Neu)); if (Gilt(w)) s.Add("Woche: " + Math.Round(w.Prozent) + " %, neu " + Wann(w.Neu));
                if (s.Count == 0) return null; int alt = (int)(DateTime.UtcNow - Vom).TotalMinutes; if (alt >= 60) s.Add("Stand vor " + (alt < 2880 ? alt / 60 + " Std" : alt / 1440 + " Tagen"));
                return string.Join("  ·  ", s.ToArray());
            }
        }
        static string Wann(DateTime utc) { var l = utc.ToLocalTime(); return l.Date == DateTime.Now.Date ? l.ToString("HH:mm") : l.ToString("ddd HH:mm", new System.Globalization.CultureInfo("de-DE")); }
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

    static class Auftrag
    {
        // Offizieller Link der Claude-App: neue Claude-Code-Sitzung mit vorausgefülltem Text
        public static string Link(string text) { return "claude://code/new?q=" + Uri.EscapeDataString(text.Trim()); }
    }
}
