// Projekt-Threads in der Cloud hinterlassen auf dem Laptop keine Spur. Was es gibt: die Windows-Meldungen der Claude-App.
// Windows gibt sie über seine offizielle Schnittstelle (UserNotificationListener) heraus. Gelesen wird nur, was von Claude kommt.
// Meldungen zu Chats auf dem Laptop lässt die Island weg, die kennt sie schon genauer.
using System;
using System.Collections.Generic;
using System.Linq;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace ClaudeIsland
{
    public class ProjektBeobachter
    {
        readonly string absender; readonly Func<string, bool> imBlick; readonly DateTime start = DateTime.UtcNow;
        readonly HashSet<uint> erledigt = new HashSet<uint>(), gemeldet = new HashSet<uint>();
        readonly Dictionary<uint, Aufgabe> offen = new Dictionary<uint, Aufgabe>();
        List<Aufgabe> stand = new List<Aufgabe>(); DateTime naechste;
        public volatile bool An = true; public string Status = "";

        public ProjektBeobachter(string app, Func<string, bool> sichtbar) { absender = app; imBlick = sichtbar; }

        public void Gelesen(string id) { lock (offen) { foreach (var k in offen.Where(x => id == null || x.Value.Id == id || x.Value.Titel == Titel(id)).Select(x => x.Key).ToList()) { erledigt.Add(k); offen.Remove(k); } naechste = DateTime.MinValue; } }
        string Titel(string id) { var a = offen.Values.FirstOrDefault(x => x.Id == id); return a == null ? null : a.Titel; }

        // lokal(titel): diesen Chat verfolgt die Island schon selbst
        public List<Aufgabe> Runde(Func<string, bool> lokal)
        {
            lock (offen)
            {
                if (!An) { offen.Clear(); return new List<Aufgabe>(); }
                if (DateTime.UtcNow < naechste) return stand;
                naechste = DateTime.UtcNow.AddSeconds(2);
                var einmal = new List<Aufgabe>();
                var l = UserNotificationListener.Current; var darf = l.GetAccessStatus(); Status = darf.ToString();
                if (darf != UserNotificationListenerAccessStatus.Allowed) return stand = new List<Aufgabe>();
                var t = l.GetNotificationsAsync(NotificationKinds.Toast);
                for (int i = 0; i < 60 && t.Status == Windows.Foundation.AsyncStatus.Started; i++) System.Threading.Thread.Sleep(50);
                if (t.Status != Windows.Foundation.AsyncStatus.Completed) return stand;
                var da = new HashSet<uint>();
                foreach (var n in t.GetResults())
                {
                    string von = null; try { von = n.AppInfo.AppUserModelId; } catch { }
                    if (von == null || !von.StartsWith(absender, StringComparison.OrdinalIgnoreCase)) continue;
                    da.Add(n.Id); var am = n.CreationTime.UtcDateTime;
                    if (am < start || erledigt.Contains(n.Id) || offen.ContainsKey(n.Id)) continue;
                    var b = n.Notification.Visual.GetBinding("ToastGeneric"); if (b == null) continue;
                    var x = b.GetTextElements().Select(e => e.Text).Where(s => !string.IsNullOrEmpty(s)).ToArray();
                    if (x.Length == 0 || lokal(x[0])) { erledigt.Add(n.Id); continue; }
                    bool frage; string text = Sprache.Fazit(string.Join(" ", x.Skip(1).ToArray()), out frage);
                    var a = new Aufgabe { Id = "projekt-" + n.Id, Projekt = true, Titel = Sprache.Kurz(x[0], 60), Detail = text, HatFrage = frage, Zustand = Zustand.Fertig, Beginn = am, Ende = am, Ungelesen = true };
                    offen[n.Id] = a;
                    if (gemeldet.Add(n.Id)) einmal.Add(new Aufgabe { Id = a.Id, Projekt = true, Titel = a.Titel, Detail = a.Detail, HatFrage = frage, Zustand = Zustand.Fertig, Beginn = am, Ende = am, Einmalig = true });
                }
                // Gelesen: in Windows weggeklickt oder das Projekt ist gerade in Claude offen
                foreach (var k in offen.ToList())
                    if (!da.Contains(k.Key) && (DateTime.UtcNow - k.Value.Ende).TotalSeconds > 12 || imBlick(k.Value.Titel)) { erledigt.Add(k.Key); offen.Remove(k.Key); }
                stand = offen.Values.GroupBy(a => a.Titel).Select(g => g.OrderByDescending(a => a.Ende).First()).ToList();      // je Projekt nur das Neueste
                return stand.Concat(einmal).ToList();
            }
        }
    }
}
