// Ist ein Fenster überhaupt zu sehen? „Offen“ heißt nicht „sichtbar“: Es kann unter einem anderen liegen, etwa unter dem Vollbild des
// versteckten Bildschirms. Browser zeichnen ein ganz verdecktes Fenster außerdem nicht weiter, seine Seite fehlt dann beim Lesen und im Bild.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Geisterhand
{
    static class Verdeckung
    {
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int Rahmen(IntPtr h, int was, out RECT r, int groesse);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint farbe, out byte alpha, out uint art);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint sonst);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint was);

        static bool Flaeche(IntPtr h, out RECT r)
        {
            // Der sichtbare Rahmen. GetWindowRect zählt ringsum einige unsichtbare Punkte mit.
            if (Rahmen(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0 && !Win.GetWindowRect(h, out r)) return false;
            return r.Right > r.Left && r.Bottom > r.Top;
        }

        /// <summary>Verdeckt dieses Fenster, was unter ihm liegt? Durchsichtige Überlagerungen (Grafikkarte, Bildschirmaufnahme) tun das nicht.</summary>
        static bool Deckt(IntPtr h)
        {
            if (!Win.IsWindowVisible(h) || Win.IsIconic(h)) return false;
            int weg, stil = Win.GetWindowLongW(h, -20);
            if ((stil & 0x20) != 0) return false;                                            // WS_EX_TRANSPARENT: Klicks gehen hindurch
            if (Win.DwmGetWindowAttribute(h, 14, out weg, 4) == 0 && weg != 0) return false;      // von Windows ausgeblendet (anderer Desktop, schlafende App)
            if ((stil & 0x80000) != 0)                                                       // WS_EX_LAYERED: nur, wenn es ganz deckend ist
            {
                uint farbe, art;
                byte alpha;
                if (!GetLayeredWindowAttributes(h, out farbe, out alpha, out art)) return false;
                if ((art & 1) != 0 || ((art & 2) != 0 && alpha < 255)) return false;
            }
            return true;
        }

        /// <summary>Wie viel Prozent des Fensters verdeckt sind (an einem Raster gemessen), und welches Fenster das meiste davon verdeckt. -1 = nicht zu sagen.</summary>
        public static int Verdeckt(IntPtr h, out IntPtr wovon)
        {
            wovon = IntPtr.Zero;
            RECT r;
            if (!Win.IsWindowVisible(h) || Win.IsIconic(h) || !Flaeche(h, out r)) return -1;
            const int Spalten = 24, Zeilen = 16;
            var frei = new List<POINT>();
            for (int i = 0; i < Spalten; i++)
                for (int j = 0; j < Zeilen; j++)
                {
                    var p = new POINT { X = r.Left + (int)((i + 0.5) * (r.Right - r.Left) / Spalten), Y = r.Top + (int)((j + 0.5) * (r.Bottom - r.Top) / Zeilen) };
                    if (MonitorFromPoint(p, 0) != IntPtr.Zero) frei.Add(p);      // was neben allen Bildschirmen liegt, sieht ohnehin niemand
                }
            IntPtr meist = IntPtr.Zero;
            int meistens = 0;
            bool gefunden = false;
            // Windows zählt die Fenster von oben nach unten auf: Alles bis zu diesem liegt darüber.
            Win.EnumWindows((o, l) =>
            {
                if (o == h) { gefunden = true; return false; }
                RECT d;
                if (frei.Count == 0 || GetWindow(o, 4) == h || !Deckt(o) || !Flaeche(o, out d)) return true;      // eigene Dialoge gehören zum Fenster
                int n = frei.RemoveAll(p => p.X >= d.Left && p.X < d.Right && p.Y >= d.Top && p.Y < d.Bottom);
                if (n > meistens) { meistens = n; meist = o; }
                return true;
            }, IntPtr.Zero);
            if (!gefunden) return -1;
            wovon = meist;
            return 100 - (int)Math.Ceiling(100.0 * frei.Count / (Spalten * Zeilen));
        }

        static string Name(IntPtr h)
        {
            string t = Win.Titel(h);
            return t.Length > 0 && !Sperre.Gilt(Win.Info(h)) && !Sperre.GiltBesitzer(h) ? "\"" + Uia.Kurz(t, 60) + "\"" : "einem anderen Fenster";
        }

        /// <summary>
        /// Legt ein Fenster über die anderen, ohne ihm den Fokus zu geben. Nie über das Vollbild, in dem der Nutzer gerade ist: Ein Fenster darüber
        /// kann ein Spiel ebenso stören wie ein genommener Fokus. false = deshalb nicht angehoben.
        /// </summary>
        public static bool Obenauf(IntPtr h)
        {
            if (!Program.AmSchirm && Win.Vollbild() != null)
            {
                RECT a, b;
                IntPtr fg = Win.GetForegroundWindow();
                if (fg != h && (!Flaeche(h, out a) || !Win.GetWindowRect(fg, out b) || (a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom))) return false;
            }
            const uint Leise = 0x0001 | 0x0002 | 0x0010 | 0x0200;                                // Lage, Größe, Fokus und die Besitzer bleiben
            bool immer = (Win.GetWindowLongW(h, -20) & 8) != 0;                                  // war schon „immer oben“: dann bleibt es das
            Win.SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, Leise);                                // kurz „immer oben“ …
            if (!immer) Win.SetWindowPos(h, (IntPtr)(-2), 0, 0, 0, 0, Leise);                    // … und wieder normal: So liegt es über allen gewöhnlichen
            return true;
        }

        /// <summary>Was der Nutzer von diesem Fenster sieht, als Satzende. Leer, wenn es sich nicht sagen lässt.</summary>
        public static string Stand(IntPtr h, bool angehoben)
        {
            IntPtr wovon;
            int zu = Verdeckt(h, out wovon);
            if (zu < 0) return "";
            if (zu < 50) return ", sichtbar und ohne Fokus.";
            if (wovon == IntPtr.Zero) return ", aber neben den Bildschirmen: Der Nutzer sieht es nicht. Mit fensteraktion aktion=verschieben zurückholen.";
            return ", aber " + (zu >= 99 ? "ganz" : "zu " + zu + " %") + " verdeckt von " + Name(wovon) + ": Der Nutzer sieht es " + (zu >= 99 ? "nicht." : "kaum.") +
                   (angehoben ? "" : " Er ist dort gerade im Vollbild, darüber legt Geisterhand nichts.");
        }

        /// <summary>Hinweis, dass ein Browser-Fenster ganz verdeckt ist und seine Seite deshalb fehlen kann. null = trifft nicht zu.</summary>
        public static string Ungezeichnet(IntPtr h)
        {
            IntPtr wovon;
            if (!Win.HatBrowser(h) || Verdeckt(h, out wovon) < 99) return null;
            return "Hinweis: Das Fenster ist ganz verdeckt" + (wovon != IntPtr.Zero ? " von " + Name(wovon) : "") + ". Browser zeichnen es dann nicht weiter, der Inhalt der Seite kann fehlen oder alt sein. " +
                   "fensteraktion aktion=zeigen legt es ohne Fokus obenauf.";
        }
    }
}
