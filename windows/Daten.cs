// Liest, was Claude Code selbst auf die Platte schreibt (nur lesend):
//   ~/.claude/sessions/<pid>.json          Status: busy | waiting | idle
//   ~/.claude/projects/*/<sitzung>.jsonl   Aufgabenliste, aktueller Schritt, letzte Antwort
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ClaudeIsland
{
    public enum Zustand { Arbeitet, Wartet, Fertig, Fehler }

    public class Schritt { public string Id; public string Text; public string Status; }

    // Unveränderliche Momentaufnahme für die Anzeige
    public class Aufgabe
    {
        public string Id, HostId, Titel, Detail, WarteArt, Kurz;
        public Zustand Zustand;
        public DateTime Beginn, Ende;
        public List<Schritt> Schritte = new List<Schritt>();
        public bool HatFrage;
        public int Hintergrund;
        public bool Einmalig;                 // nur melden, danach nicht mehr anzeigen
        public bool Projekt;                  // Meldung aus einem Claude-Projekt, siehe Projekt.cs
        public bool Kskn; public string Wer, Frage;  // Auftrag aus KSKN OS und welcher Agent ihn macht
        public bool Ungelesen;                // fertig, aber der Chat wurde in Claude noch nicht geöffnet
        public int Prozent = -1;              // grobe Schätzung, -1 = unbekannt
        public int Erledigt { get { return Schritte.Count(s => s.Status == "completed"); } }
        public string Signatur()
        {
            return Id + "|" + Ungelesen + "|" + Prozent + "|" + Titel + "|" + Detail + "|" + WarteArt + "|" + Zustand + "|" + Hintergrund + "|" +
                   string.Join(";", Schritte.Select(s => s.Text + "=" + s.Status).ToArray());
        }
    }

    static class J
    {
        static readonly JavaScriptSerializer S = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
        public static Dictionary<string, object> Parse(string t)
        {
            try { lock (S) return S.DeserializeObject(t) as Dictionary<string, object>; } catch { return null; }
        }
        public static object[] Liste(string t) { try { lock (S) return S.DeserializeObject(t) as object[]; } catch { return null; } }
        public static object Get(object o, string k)
        {
            var d = o as Dictionary<string, object>; object v;
            return d != null && d.TryGetValue(k, out v) ? v : null;
        }
        public static string Str(object o, string k) { return Get(o, k) as string; }
        public static bool True(object o, string k) { var v = Get(o, k); return v is bool && (bool)v; }
        public static IEnumerable List(object o, string k) { return (Get(o, k) as object[]) ?? new object[0]; }
        public static long Num(object o, string k) { var v = Get(o, k); try { return v == null ? 0 : Convert.ToInt64(v); } catch { return 0; } }
    }

    // Folgt einer Verlaufsdatei. Alte Dateien können über 100 MB groß sein, darum nur das Ende.
    class Verlauf
    {
        const long MaxStart = 8 * 1024 * 1024;
        readonly string pfad;
        long pos = -1;
        byte[] rest = new byte[0];
        readonly List<string> offenReihenfolge = new List<string>();
        readonly Dictionary<string, string[]> offen = new Dictionary<string, string[]>();   // id -> name, text
        readonly Dictionary<string, Schritt> neueTasks = new Dictionary<string, Schritt>();
        readonly HashSet<string> hintergrund = new HashSet<string>();
        public List<Schritt> Schritte = new List<Schritt>();
        public string Aktion, LetzterText, Prompt;
        public DateTime Beginn;
        public bool Fehler, Abgebrochen;
        public int Hintergrund { get { return hintergrund.Count; } }

        public Verlauf(string p) { pfad = p; }

        public void Lies()
        {
            try
            {
                using (var f = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    bool erste = false;
                    if (pos < 0 || f.Length < pos) { pos = Math.Max(0, f.Length - MaxStart); erste = pos > 0; rest = new byte[0]; }
                    if (f.Length == pos) return;
                    f.Seek(pos, SeekOrigin.Begin);
                    var buf = new byte[f.Length - pos];
                    int n = 0, r;
                    while (n < buf.Length && (r = f.Read(buf, n, buf.Length - n)) > 0) n += r;
                    pos += n;
                    var alle = new byte[rest.Length + n];
                    Buffer.BlockCopy(rest, 0, alle, 0, rest.Length);
                    Buffer.BlockCopy(buf, 0, alle, rest.Length, n);
                    int start = 0;
                    for (int i = 0; i < alle.Length; i++)
                    {
                        if (alle[i] != 10) continue;
                        if (erste) erste = false;
                        else Zeile(Encoding.UTF8.GetString(alle, start, i - start));
                        start = i + 1;
                    }
                    rest = new byte[alle.Length - start];
                    Buffer.BlockCopy(alle, start, rest, 0, rest.Length);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Zeile(string z)
        {
            // Protokollzeilen können mehrere MB groß sein: gar nicht erst durchsuchen
            if (z.StartsWith("{\"type\":\"") && !(z.StartsWith("{\"type\":\"user\"") || z.StartsWith("{\"type\":\"assistant\"") || z.StartsWith("{\"type\":\"call-started\""))) return;
            bool a = z.Contains("\"type\":\"assistant\""), u = z.Contains("\"type\":\"user\""), c = z.StartsWith("{\"type\":\"call-started\"");
            if (!a && !u && !c) return;
            var o = J.Parse(z);
            if (o == null || J.True(o, "isSidechain")) return;
            string typ = J.Str(o, "type");
            if (typ == "call-started") { Zu(J.Str(o, "toolUseId")); return; }
            var inhalt = J.Get(J.Get(o, "message"), "content");
            if (typ == "assistant") Assistent(o, inhalt as object[]);
            else if (typ == "user") Nutzer(o, inhalt);
        }

        void Zu(string id) { if (id != null && offen.Remove(id)) offenReihenfolge.Remove(id); }

        void Assistent(object o, object[] teile)
        {
            if (teile == null) return;
            if (J.True(o, "isApiErrorMessage")) Fehler = true;
            foreach (var p in teile)
            {
                string t = J.Str(p, "type");
                if (t == "text")
                {
                    LetzterText = J.True(o, "isApiErrorMessage") ? Sprache.Fehler(J.Str(o, "error"), J.Str(p, "text")) : J.Str(p, "text");
                    if (!J.True(o, "isApiErrorMessage")) { Fehler = false; Aktion = Wort.S("Schreibt eine Antwort", "Writing an answer"); }
                }
                else if (t == "tool_use")
                {
                    Fehler = false;
                    string name = J.Str(p, "name") ?? "", id = J.Str(p, "id") ?? "";
                    var ein = J.Get(p, "input");
                    if (Plan(name, ein, id)) continue;
                    string text = Sprache.Werkzeug(name, ein);
                    if (text == null) continue;
                    Aktion = text;
                    if (!offen.ContainsKey(id)) offenReihenfolge.Add(id);
                    offen[id] = new[] { name, text };
                }
            }
        }

        void Nutzer(object o, object inhalt)
        {
            var teile = inhalt as object[];
            string text = inhalt as string;
            if (teile != null)
            {
                bool ergebnis = false;
                var sb = new StringBuilder();
                foreach (var p in teile)
                {
                    if (J.Str(p, "type") == "tool_result")
                    {
                        ergebnis = true;
                        string id = J.Str(p, "tool_use_id");
                        string[] war; if (id != null && offen.TryGetValue(id, out war) && (war[0] == "AskUserQuestion" || war[0] == "ExitPlanMode")) Aktion = Wort.S("Denkt nach", "Thinking");
                        Zu(id);
                        Schritt neu;
                        if (id != null && neueTasks.TryGetValue(id, out neu))
                        {
                            neueTasks.Remove(id);
                            var m = Regex.Match(Flach(J.Get(p, "content")), @"#(\d+)");
                            if (m.Success) neu.Id = m.Groups[1].Value;
                        }
                    }
                    else if (J.Str(p, "type") == "text") sb.Append(J.Str(p, "text")).Append(' ');
                }
                if (ergebnis)
                {
                    string bg = J.Str(J.Get(o, "toolUseResult"), "backgroundTaskId");
                    if (bg != null) hintergrund.Add(bg);
                    return;
                }
                text = sb.ToString();
            }
            text = (text ?? "").Trim();
            if (text.StartsWith("<task-notification"))
            {
                foreach (Match m in Regex.Matches(text, "<task-id>([^<]+)</task-id>")) hintergrund.Remove(m.Groups[1].Value);
                return;
            }
            if (text.StartsWith("[Request interrupted")) { Abgebrochen = true; return; }
            if (J.True(o, "isMeta") || J.True(o, "isCompactSummary") || text.StartsWith("<local-command") || text.StartsWith("<command-name")) return;
            var her = J.Get(o, "origin");
            // Aufträge aus einem Claude-Projekt kommen in <relay>/<wake> verpackt: zählen als neuer Auftrag, angezeigt wird nur der Satz des Nutzers
            bool projekt = Regex.IsMatch(text, "^<(coordinator-)?(relay|wake)\\b") || text.Contains("<coordinator-relay>");
            if (!projekt && her != null && J.Str(her, "kind") != "human") return;
            if (projekt) text = Auspacken(text);
            // Neuer Auftrag von dir: alles Alte zurücksetzen
            Schritte = new List<Schritt>(); offen.Clear(); offenReihenfolge.Clear(); neueTasks.Clear();
            Aktion = Wort.S("Denkt nach", "Thinking"); LetzterText = null; Fehler = Abgebrochen = false; Prompt = text;
            DateTime d;
            if (DateTime.TryParse(J.Str(o, "timestamp"), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out d)) Beginn = d;
        }

        static string Auspacken(string t)
        {
            var m = Regex.Matches(t, "<message\\b[^>]*from=\"human\"[^>]*>(.*?)</message>|<cited\\b[^>]*author=\"user\"[^>]*>(.*?)</cited>", RegexOptions.Singleline);
            string s = m.Count == 0 ? "" : m[m.Count - 1].Groups[1].Value + m[m.Count - 1].Groups[2].Value;
            s = Regex.Replace(System.Net.WebUtility.HtmlDecode(s), @"\s+", " ").Trim();
            return s == "" ? Wort.S("Auftrag aus dem Projekt", "Task from the project") : s;
        }

        static string Flach(object c)
        {
            if (c is string) return (string)c;
            var l = c as object[]; if (l == null) return "";
            return string.Join(" ", l.Select(x => J.Str(x, "text") ?? "").ToArray());
        }

        // Aufgabenlisten: App-Liste (update_plan), TodoWrite, TaskCreate/TaskUpdate
        bool Plan(string name, object ein, string id)
        {
            if (name.EndsWith("__update_plan"))
            {
                var neu = Liste(ein, "items");
                if (neu.Count > 0) { Schritte = neu; return true; }
                var s = Schritte.Select(x => new Schritt { Id = x.Id, Text = x.Text, Status = x.Status }).ToList();
                foreach (var n in J.List(ein, "done")) { int i = Convert.ToInt32(n) - 1; if (i >= 0 && i < s.Count) s[i].Status = "completed"; }
                if (J.True(ein, "advance"))
                {
                    var jetzt = s.FirstOrDefault(x => x.Status == "in_progress"); if (jetzt != null) jetzt.Status = "completed";
                    var dann = s.FirstOrDefault(x => x.Status == "pending"); if (dann != null) dann.Status = "in_progress";
                }
                int st = (int)J.Num(ein, "start") - 1;
                if (st >= 0 && st < s.Count)
                {
                    foreach (var x in s) if (x.Status == "in_progress") x.Status = "pending";
                    s[st].Status = "in_progress";
                }
                Schritte = s;
                return true;
            }
            if (name == "TodoWrite") { Schritte = Liste(ein, "todos"); return true; }
            if (name == "TaskCreate")
            {
                var n = new Schritt { Text = J.Str(ein, "subject") ?? Wort.S("Aufgabe", "Task"), Status = "pending" };
                Schritte = Schritte.Concat(new[] { n }).ToList(); neueTasks[id] = n;
                return true;
            }
            if (name == "TaskUpdate")
            {
                string tid = J.Str(ein, "taskId"), status = J.Str(ein, "status");
                if (status != null)
                    Schritte = Schritte.Where(x => x.Id != tid || status != "deleted")
                        .Select(x => x.Id == tid ? new Schritt { Id = x.Id, Text = x.Text, Status = status } : x).ToList();
                return true;
            }
            return false;
        }

        static List<Schritt> Liste(object ein, string k)
        {
            var l = new List<Schritt>();
            foreach (var i in J.List(ein, k))
                l.Add(new Schritt { Text = J.Str(i, "content") ?? "", Status = J.Str(i, "status") ?? "pending" });
            return l;
        }

        // Das Werkzeug, auf dessen Freigabe Claude gerade wartet
        public string[] Offen() { return offenReihenfolge.Count > 0 ? offen[offenReihenfolge[0]] : null; }
    }

    static class Sprache
    {
        static string Datei(object ein) { var p = J.Str(ein, "file_path") ?? J.Str(ein, "notebook_path") ?? ""; try { return Path.GetFileName(p); } catch { return p; } }

        public static string Werkzeug(string n, object ein)
        {
            switch (n)
            {
                case "Bash": case "PowerShell": return J.Str(ein, "description") ?? Kurz(J.Str(ein, "command"), 90) ?? Wort.S("Führt einen Befehl aus", "Running a command");
                case "Edit": case "NotebookEdit": return Wort.S("Bearbeitet ", "Editing ") + Datei(ein);
                case "Write": return Wort.S("Schreibt ", "Writing ") + Datei(ein);
                case "Read": return Wort.S("Liest ", "Reading ") + Datei(ein);
                case "Glob": case "Grep": return Wort.S("Durchsucht Dateien", "Searching files");
                case "WebSearch": return Wort.S("Sucht im Web: ", "Searching the web: ") + Kurz(J.Str(ein, "query"), 60);
                case "WebFetch": return Wort.S("Liest eine Webseite", "Reading a web page");
                case "Agent": case "Task": return Wort.S("Teilaufgabe: ", "Subtask: ") + (J.Str(ein, "description") ?? Wort.S("läuft", "running"));
                case "Skill": return Wort.S("Nutzt Skill ", "Using skill ") + J.Str(ein, "skill");
                case "ExitPlanMode": return Wort.S("Plan ansehen und freigeben", "Review and approve the plan");
                case "AskUserQuestion":
                    foreach (var q in J.List(ein, "questions")) return J.Str(q, "question") ?? Wort.S("Hat eine Frage", "Has a question");
                    return Wort.S("Hat eine Frage", "Has a question");
                case "ToolSearch": return null;
            }
            if (n.StartsWith("mcp__ccd_")) return null;
            if (n.Contains("Browser") || n.Contains("chrome")) return Wort.S("Arbeitet im Browser", "Working in the browser");
            if (n.Contains("computer-use")) return Wort.S("Bedient ein Programm", "Using an app");
            if (n.StartsWith("mcp__")) return Wort.S("Nutzt ", "Using ") + n.Substring(n.LastIndexOf("__") + 2).Replace('_', ' ');
            return Wort.S("Nutzt ", "Using ") + n;
        }

        public static string Fehler(string art, string text)
        {
            if (art == "rate_limit") return Wort.S("Dein Nutzungslimit ist erreicht.", "You have reached your usage limit.");
            if (art == "server_error") return Wort.S("Keine Verbindung zu Claude. Prüf dein Internet und schick die Nachricht nochmal.", "No connection to Claude. Check your internet and send the message again.");
            if (art == "authentication_failed") return Wort.S("Du musst dich bei Claude neu anmelden.", "You need to sign in to Claude again.");
            return text;
        }

        public static string Kurz(string t, int max)
        {
            if (string.IsNullOrEmpty(t)) return null;
            t = Regex.Replace(t, @"\s+", " ").Trim();
            return t.Length <= max ? t : t.Substring(0, max - 1).TrimEnd() + "…";
        }

        public static string OhneMarkdown(string t)
        {
            t = Regex.Replace(t, "```.*?(```|$)", " ", RegexOptions.Singleline);
            t = Regex.Replace(t, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
            var ohneTitel = Regex.Replace(t, @"(?m)^\s*#{1,6}\s.*$", ""); if (ohneTitel.Trim().Length > 0) t = ohneTitel;
            t = Regex.Replace(t, @"(?m)^\s*(#{1,6}|>|[-*+]|\d+\.)\s+", "");
            return t.Replace("**", "").Replace("`", "");
        }

        public static string Fazit(string t, out bool frage)
        {
            frage = false;
            if (string.IsNullOrEmpty(t)) return "";
            var z = OhneMarkdown(t).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("|") && !x.StartsWith("---")).ToArray();
            if (z.Length == 0) return "";
            if (z[z.Length - 1].EndsWith("?"))
            {
                frage = true;
                var saetze = Regex.Split(z[z.Length - 1], @"(?<=[.!?])\s+");
                return Kurz(saetze[saetze.Length - 1], 170);
            }
            return Kurz(z[0], 170);
        }
    }

    // Process.GetProcessById listet jedes Mal alle Prozesse auf; das hier fragt nur den einen
    static class Prozess
    {
        public static string Pfad(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return Marshal.GetLastWin32Error() == 5 ? "" : null;      // 5 = läuft, aber kein Zugriff
            try
            {
                int code; if (GetExitCodeProcess(h, out code) && code != 259) return null;
                var s = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : "";
            }
            finally { CloseHandle(h); }
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int a, bool i, int pid);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int c);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
    }

    // Was die Claude-App über ihre Chats notiert (nur lesend): richtiger Titel, zuletzt geöffnet, archiviert
    class AppChats
    {
        public class Chat { public string Titel; public DateTime Offen; public bool Archiv; internal DateTime Vom, Geprueft; internal string Datei; }
        readonly string wurzel; readonly Dictionary<string, Chat> chats = new Dictionary<string, Chat>();
        public AppChats(string w) { wurzel = w; }

        public Chat Lies(string id, double alle)
        {
            if (id == null || !Regex.IsMatch(id, "^local_[0-9a-f-]+$")) return null;
            Chat c; if (!chats.TryGetValue(id, out c)) chats[id] = c = new Chat();
            if ((DateTime.UtcNow - c.Geprueft).TotalSeconds < alle) return c;
            c.Geprueft = DateTime.UtcNow;
            try
            {
                if (c.Datei == null || !File.Exists(c.Datei)) c.Datei = Finde(id);
                if (c.Datei == null) return c;
                var vom = File.GetLastWriteTimeUtc(c.Datei); if (vom == c.Vom) return c;
                string t; using (var f = new FileStream(c.Datei, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) t = r.ReadToEnd();
                var o = J.Parse(t); if (o == null) return c;
                c.Vom = vom; c.Titel = J.Str(o, "title"); c.Archiv = J.True(o, "isArchived");
                long am = J.Num(o, "lastFocusedAt"); if (am > 0) c.Offen = Beobachter.Epoche.AddMilliseconds(am);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return c;
        }

        string Finde(string id)
        {
            foreach (var app in Directory.GetDirectories(wurzel)) { var s = Path.Combine(app, "claude-code-sessions"); if (Directory.Exists(s)) foreach (var a in Directory.GetDirectories(s)) foreach (var b in Directory.GetDirectories(a)) { var p = Path.Combine(b, id + ".json"); if (File.Exists(p)) return p; } }
            return null;
        }
    }

    public class Beobachter
    {
        class Sitzung
        {
            public string Id, HostId, Name, Status, WartetAuf; public int Pid; public long StatusAm;
            public Verlauf V; public bool WarAktiv, Weg;
        }

        readonly string wurzel; readonly bool alleArten;
        readonly Dictionary<string, Sitzung> sitzungen = new Dictionary<string, Sitzung>();
        public static readonly DateTime Epoche = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        readonly AppChats app; readonly string merkDatei; readonly Func<string, bool> imBlick; string gemerkt = "";
        readonly Dictionary<string, Aufgabe> ungelesen = new Dictionary<string, Aufgabe>();

        // sichtbar(titel): Claude ist vorne und zeigt gerade diesen Chat
        public Beobachter(string w, bool alle, string appOrdner, string merk, Func<string, bool> sichtbar)
        {
            wurzel = w; alleArten = alle; app = new AppChats(appOrdner); merkDatei = merk; imBlick = sichtbar;
            try
            {
                foreach (var x in J.Liste(File.ReadAllText(merk, Encoding.UTF8)) ?? new object[0])
                {
                    var a = new Aufgabe { Id = J.Str(x, "id"), HostId = J.Str(x, "chat"), Titel = J.Str(x, "titel"), Detail = J.Str(x, "detail"), Kurz = J.Str(x, "kurz"), HatFrage = J.True(x, "frage"), Zustand = J.True(x, "fehler") ? Zustand.Fehler : Zustand.Fertig, Beginn = Epoche.AddMilliseconds(J.Num(x, "beginn")), Ende = Epoche.AddMilliseconds(J.Num(x, "ende")), Ungelesen = true };
                    if (a.Id != null && (DateTime.UtcNow - a.Ende).TotalDays < 3) ungelesen[a.Id] = a;
                }
            }
            catch { }
        }

        public void Gelesen(string id) { lock (sitzungen) { if (id == null) ungelesen.Clear(); else ungelesen.Remove(id); Merke(); } }

        // Übersteht so auch einen Neustart der Island
        void Merke()
        {
            string t = new JavaScriptSerializer().Serialize(ungelesen.Values.Select(a => new Dictionary<string, object> { { "id", a.Id }, { "chat", a.HostId }, { "titel", a.Titel }, { "detail", a.Detail }, { "kurz", a.Kurz }, { "frage", a.HatFrage }, { "fehler", a.Zustand == Zustand.Fehler },
                { "beginn", (long)(a.Beginn - Epoche).TotalMilliseconds }, { "ende", (long)(a.Ende - Epoche).TotalMilliseconds } }).ToArray());
            if (t == gemerkt) return; gemerkt = t;
            try { File.WriteAllText(merkDatei, t, new UTF8Encoding(false)); } catch { }
        }

        void Ungelesene(List<Aufgabe> aus)
        {
            foreach (var a in ungelesen.Values.ToList())
            {
                var c = app.Lies(a.HostId, 1);
                bool wieder = aus.Any(x => x.Id == a.Id && !x.Einmalig);      // arbeitet schon am nächsten Auftrag
                if (wieder || c != null && (c.Archiv || c.Offen > a.Ende) || imBlick(a.Titel)) ungelesen.Remove(a.Id);
                else aus.Add(a);
            }
            Merke();
        }

        static bool Lebt(int pid) { return Prozess.Pfad(pid) != null; }

        string FindeVerlauf(string id)
        {
            try
            {
                return Directory.GetDirectories(Path.Combine(wurzel, "projects")).Select(d => Path.Combine(d, id + ".jsonl"))
                    .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            }
            catch { return null; }
        }

        public List<Aufgabe> Runde()
        {
            lock (sitzungen)
            {
                foreach (var s in sitzungen.Values) s.Weg = true;
                string[] dateien = new string[0];
                try { dateien = Directory.GetFiles(Path.Combine(wurzel, "sessions"), "*.json"); } catch { }
                foreach (var f in dateien)
                {
                    string t = null;
                    try { using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(fs)) t = r.ReadToEnd(); } catch { }
                    var o = t == null ? null : J.Parse(t);
                    if (o == null)
                    {   // wird gerade geschrieben: alten Stand behalten
                        int p; if (int.TryParse(Path.GetFileNameWithoutExtension(f), out p)) foreach (var s in sitzungen.Values) if (s.Pid == p) s.Weg = false;
                        continue;
                    }
                    string id = J.Str(o, "sessionId"), art = J.Str(o, "entrypoint") ?? "";
                    int pid = (int)J.Num(o, "pid");
                    if (id == null || (!alleArten && art.StartsWith("sdk")) || !Lebt(pid)) continue;
                    Sitzung z;
                    if (!sitzungen.TryGetValue(id, out z)) sitzungen[id] = z = new Sitzung { Id = id };
                    z.Weg = false; z.Pid = pid; z.HostId = J.Str(o, "hostSessionId"); z.Name = J.Str(o, "name");
                    z.Status = J.Str(o, "status"); z.WartetAuf = J.Str(o, "waitingFor"); z.StatusAm = J.Num(o, "statusUpdatedAt");
                }
                foreach (var weg in sitzungen.Where(k => k.Value.Weg).Select(k => k.Key).ToList()) sitzungen.Remove(weg);

                var aus = new List<Aufgabe>();
                foreach (var s in sitzungen.Values)
                {
                    bool aktiv = s.Status == "busy" || s.Status == "waiting" || s.Status == "shell";
                    if (!aktiv && !s.WarAktiv) continue;
                    if (s.V == null) { var p = FindeVerlauf(s.Id); if (p == null) continue; s.V = new Verlauf(p); }
                    s.V.Lies();
                    if (aktiv) s.WarAktiv = true;
                    else
                    {   // kurz warten: zwischen zwei Nachrichten springt der Status manchmal nur für einen Moment um
                        if ((DateTime.UtcNow - Epoche).TotalMilliseconds - s.StatusAm < 1200) { aus.Add(Bild(s, Zustand.Arbeitet)); continue; }
                        s.WarAktiv = false;
                        if (s.V.Abgebrochen) continue;
                        var ende = Bild(s, s.V.Fehler ? Zustand.Fehler : Zustand.Fertig); ende.Einmalig = true; aus.Add(ende);
                        var offen = Bild(s, ende.Zustand); offen.Ungelesen = true; offen.Ende = Epoche.AddMilliseconds(s.StatusAm); if (s.HostId != null) ungelesen[s.Id] = offen;
                        continue;
                    }
                    // Der Status ist oft einen Moment schneller da als der Text, um den es geht
                    bool textFehlt = s.Status == "waiting" && s.V.Offen() == null && (DateTime.UtcNow - Epoche).TotalMilliseconds - s.StatusAm < 1500;
                    aus.Add(Bild(s, s.Status == "waiting" && !textFehlt ? Zustand.Wartet : Zustand.Arbeitet));
                }
                Ungelesene(aus);
                return aus;
            }
        }

        Aufgabe Bild(Sitzung s, Zustand z)
        {
            var v = s.V;
            var a = new Aufgabe { Id = s.Id, HostId = s.HostId, Zustand = z, Schritte = v.Schritte, Hintergrund = v.Hintergrund, Ende = DateTime.UtcNow };
            bool platzhalter = string.IsNullOrEmpty(s.Name) || s.Name.StartsWith("Local session") || Regex.IsMatch(s.Name, "-[0-9a-f]{2}$");
            var chat = app.Lies(s.HostId, 5); string t = chat == null || chat.Titel == null || chat.Titel.StartsWith("Local session") ? null : chat.Titel;
            a.Titel = t ?? (platzhalter ? Sprache.Kurz(v.Prompt, 60) : s.Name) ?? s.Name ?? "Claude";
            a.Beginn = v.Beginn != default(DateTime) ? v.Beginn : Epoche.AddMilliseconds(s.StatusAm);
            if (z == Zustand.Wartet)
            {
                var o = v.Offen(); string name = o == null ? null : o[0];
                a.WarteArt = name == "AskUserQuestion" ? Wort.S("Claude hat eine Frage", "Claude has a question") : name == "ExitPlanMode" ? Wort.S("Plan ist bereit", "Plan is ready")
                    : s.WartetAuf == "permission prompt" ? Wort.S("Claude braucht deine Freigabe", "Claude needs your approval") : Wort.S("Claude wartet auf dich", "Claude is waiting for you");
                a.Detail = o == null ? Wort.S("Öffne die Sitzung, um weiterzumachen.", "Open the session to continue.") : Sprache.Kurz(o[1], 170);
            }
            else if (z == Zustand.Arbeitet) a.Detail = Sprache.Kurz(v.Aktion, 110) ?? Wort.S("Denkt nach", "Thinking");
            else { a.Detail = Sprache.Fazit(v.LetzterText, out a.HatFrage); if (z == Zustand.Fertig) a.Kurz = Fassung.Zwei(v.LetzterText); }
            if (z == Zustand.Fertig && !a.HatFrage && a.Schritte.Count > 0)
                a.Schritte = a.Schritte.Select(x => new Schritt { Text = x.Text, Status = x.Status == "in_progress" ? "completed" : x.Status }).ToList();
            return a;
        }
    }
}
