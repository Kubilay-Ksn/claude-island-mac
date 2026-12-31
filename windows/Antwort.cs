// Direkt in der Island antworten. Claude Code ruft bei jeder Rückfrage den eingetragenen PermissionRequest-Hook auf:
//   "Claude Island.exe" --hook     liest die Anfrage von stdin, reicht sie über eine lokale Pipe an die laufende Island
//                                  und gibt deren Antwort an Claude zurück. Ohne Island oder ohne Antwort: keine Ausgabe,
//                                  dann gilt wie immer nur der Dialog in Claude.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ClaudeIsland
{
    public class Wahl { public string Text, Erklaerung; }

    public class Anfrage
    {
        public int Nr; public string Sitzung, Werkzeug, Text;
        public List<Wahl> Optionen = new List<Wahl>();      // leer: Ja/Nein
        public bool Ja = true;                              // false: zu lang zum Prüfen, Ja nur in Claude selbst
        public DateTime Seit = DateTime.UtcNow;
        internal Dictionary<string, object> Ein; internal string Frage; internal NamedPipeServerStream Leitung;

        // null = in der Island nicht sinnvoll zu beantworten (Pläne, Mehrfachauswahl, mehrere Fragen)
        internal static Anfrage Aus(Dictionary<string, object> o)
        {
            var a = new Anfrage { Sitzung = J.Str(o, "session_id"), Werkzeug = J.Str(o, "tool_name") ?? "", Ein = J.Get(o, "tool_input") as Dictionary<string, object> };
            if (a.Sitzung == null || a.Ein == null || a.Werkzeug == "ExitPlanMode") return null;
            if (a.Werkzeug == "AskUserQuestion")
            {
                var f = J.List(a.Ein, "questions").Cast<object>().ToArray();
                if (f.Length != 1 || J.True(f[0], "multiSelect")) return null;
                a.Frage = a.Text = J.Str(f[0], "question");
                foreach (var w in J.List(f[0], "options")) if (J.Str(w, "label") != null) a.Optionen.Add(new Wahl { Text = J.Str(w, "label"), Erklaerung = J.Str(w, "description") });
                return a.Frage == null || a.Optionen.Count == 0 ? null : a;
            }
            // Bei Freigaben immer zeigen, was wirklich passiert, nicht nur Claudes eigene Beschreibung
            switch (a.Werkzeug)
            {
                case "Bash": case "PowerShell": a.Text = J.Str(a.Ein, "command"); break;
                case "Edit": case "Write": a.Text = (a.Werkzeug == "Edit" ? Wort.S("Datei ändern: ", "Edit file: ") : Wort.S("Datei schreiben: ", "Write file: ")) + J.Str(a.Ein, "file_path"); break;
                case "WebFetch": a.Text = Wort.S("Webseite lesen: ", "Read web page: ") + J.Str(a.Ein, "url"); break;
            }
            if (string.IsNullOrEmpty(a.Text)) a.Text = a.Werkzeug + " " + new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(a.Ein);
            a.Text = a.Text.Trim();
            a.Ja = a.Text.Length <= 260 && a.Text.Split('\n').Length <= 5;
            return a;
        }

        internal string Antwort(bool ja, string wahl)
        {
            var d = new Dictionary<string, object>(); d["behavior"] = ja ? "allow" : "deny";
            if (!ja) d["message"] = "Der Nutzer hat das in der Claude Island abgelehnt.";
            else if (Frage != null)
            {
                var neu = new Dictionary<string, object>(Ein); neu["answers"] = new Dictionary<string, object> { { Frage, wahl } }; d["updatedInput"] = neu;
            }
            var h = new Dictionary<string, object> { { "hookEventName", "PermissionRequest" }, { "decision", d } };
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object> { { "hookSpecificOutput", h } });
        }
    }

    public class Annahme
    {
        readonly string name; readonly Action geaendert; readonly List<Anfrage> offen = new List<Anfrage>(); int nr;

        public Annahme(string pipe, Action a) { name = pipe; geaendert = a; new Thread(Lausche) { IsBackground = true }.Start(); }
        public static string Pipe(string zusatz) { return "ClaudeIsland-" + WindowsIdentity.GetCurrent().User.Value + "-" + zusatz; }

        public Anfrage Fuer(string sitzung) { lock (offen) return offen.FirstOrDefault(a => a.Sitzung == sitzung); }
        public Anfrage[] Alle() { lock (offen) return offen.ToArray(); }

        void Lausche()
        {
            var recht = new PipeSecurity();      // nur Programme von diesem Windows-Konto
            recht.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (true)
            {
                try
                {
                    var p = new NamedPipeServerStream(name, PipeDirection.InOut, 32, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, recht);
                    p.WaitForConnection(); new Thread(() => Bediene(p)) { IsBackground = true }.Start();
                }
                catch { Thread.Sleep(1000); }
            }
        }

        void Bediene(NamedPipeServerStream p)
        {
            Anfrage a = null;
            try
            {
                var r = new StreamReader(p, Encoding.ASCII); string z = r.ReadLine();
                var o = z == null ? null : J.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(z)));
                a = o == null ? null : Anfrage.Aus(o);
                if (a == null) return;
                a.Leitung = p; lock (offen) { a.Nr = ++nr; offen.Add(a); }
                geaendert();
                r.ReadLine();      // kommt erst zurück, wenn der Hook weg ist oder wir geantwortet haben
            }
            catch { }
            finally { try { p.Dispose(); } catch { } if (a != null) Entferne(a); }
        }

        bool Entferne(Anfrage a) { bool war; lock (offen) war = offen.Remove(a); if (war) geaendert(); return war; }

        public bool Antworte(Anfrage a, bool ja, string wahl)
        {
            lock (offen) if (!offen.Remove(a)) return false;
            try { var b = Encoding.ASCII.GetBytes(Convert.ToBase64String(Encoding.UTF8.GetBytes(a.Antwort(ja, wahl))) + "\n"); a.Leitung.Write(b, 0, b.Length); a.Leitung.Flush(); return true; }
            catch { return false; }
        }

        // Schon in Claude beantwortet: Hook ohne Entscheidung beenden
        public void Verwerfe(Anfrage a) { lock (offen) offen.Remove(a); try { a.Leitung.Dispose(); } catch { } }

        // ---------- Gegenstück: läuft kurz als eigener Prozess, gestartet von Claude Code ----------
        public static void Hook(string pipe)
        {
            try
            {
                var m = new MemoryStream(); using (var ein = Console.OpenStandardInput()) ein.CopyTo(m);
                using (var p = new NamedPipeClientStream(".", pipe, PipeDirection.InOut))
                {
                    p.Connect(400);
                    var b = Encoding.ASCII.GetBytes(Convert.ToBase64String(m.ToArray()) + "\n"); p.Write(b, 0, b.Length); p.Flush();
                    string z = new StreamReader(p, Encoding.ASCII).ReadLine(); if (string.IsNullOrEmpty(z)) return;
                    var aus = Convert.FromBase64String(z); using (var s = Console.OpenStandardOutput()) s.Write(aus, 0, aus.Length);
                }
            }
            catch { }      // Island läuft nicht: Claude fragt ganz normal selbst
        }
    }
}
