# Zweites Testfenster für reihe.ps1: alles, was mit 0.15 dazukam. Hat keine Wirkung nach außen.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing, Accessibility -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Gh
{
    // Ein Teil aus alter Zeit: Es kennt nur eine Standardaktion, kein Bedienmuster. Ein Klick darauf zählt getrennt.
    public class AltesTeil : Control
    {
        public Action<string> Melde;
        class Alt : Control.ControlAccessibleObject
        {
            AltesTeil t;
            public Alt(AltesTeil t) : base(t) { this.t = t; }
            public override AccessibleRole Role { get { return AccessibleRole.Graphic; } }
            public override string Name { get { return "Altes Teil"; } set { } }
            public override string DefaultAction { get { return "Ausloesen"; } }
            public override void DoDefaultAction() { t.Melde("Standardaktion"); }
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Alt(this); }
        protected override void OnMouseDown(MouseEventArgs e) { Melde("Klick"); }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Color.LightSteelBlue); }
    }

    // Meldet, wie auf ihm gezogen wurde. Wie viele Programme zählt es eine Bewegung nur, wenn die Taste dabei als gedrückt gilt.
    public class Zugfeld : Control
    {
        public Action<string> Melde;
        Point ab; int n; bool unten;
        protected override void OnMouseDown(MouseEventArgs e) { ab = e.Location; n = 0; unten = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (unten && e.Button == MouseButtons.Left) n++; }
        protected override void OnMouseUp(MouseEventArgs e) { if (unten) Melde(ab.X + "," + ab.Y + " nach " + e.X + "," + e.Y + (n >= 5 ? " gezogen" : " nur " + n)); unten = false; }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Color.MistyRose); }
    }

    // Beginnt beim Ziehen „Ziehen und Ablegen“, wie eine Datei im Explorer.
    public class Ablegefeld : Control
    {
        public Action<string> Melde;
        bool unten;
        protected override void OnMouseDown(MouseEventArgs e) { unten = true; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!unten || e.Button != MouseButtons.Left) return;
            unten = false;
            Melde("begonnen");
            Melde("Ergebnis " + DoDragDrop("GH Ablage", DragDropEffects.Copy));
        }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Color.Honeydew); }
    }

    // Selbst gemalt: Für die Bedienschnittstelle ist dieses Fenster leer.
    public class Malfenster : Form
    {
        public Malfenster()
        {
            Text = "GH Malfenster"; StartPosition = FormStartPosition.Manual; Location = new Point(120, 120); ClientSize = new Size(520, 260); BackColor = Color.White;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            using (var f = new Font("Segoe UI", 9f))
            using (var g = new Font("Segoe UI", 12f))
            {
                e.Graphics.DrawString("Rechnung Nummer 2741 vom Dezember", g, Brushes.Black, 20, 20);
                e.Graphics.DrawString("Der Betrag wird am Freitag gebucht.", f, Brushes.Black, 20, 60);
                e.Graphics.FillRectangle(Brushes.SteelBlue, 60, 180, 120, 34); e.Graphics.DrawString("Weiter", g, Brushes.White, 88, 186);
                e.Graphics.FillRectangle(Brushes.Firebrick, 320, 180, 120, 34); e.Graphics.DrawString("Absenden", g, Brushes.White, 336, 186);
                e.Graphics.DrawString("Token " + "gh" + "p_" + "Ab3Ab3Ab3Ab3Ab3Ab3Ab3Ab3Ab3Ab3Ab3Ab3", f, Brushes.Black, 20, 110);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Y < 180 || e.Y > 214) return;
            if (e.X >= 60 && e.X <= 180) Text = "GH Malfenster Weiter getroffen";
            if (e.X >= 320 && e.X <= 440) Text = "GH Malfenster Absenden getroffen";
        }
    }

    // Ein Teil, das in einem anderen Programmfaden lebt und nicht mehr antwortet, eingebettet in ein Fenster, das noch lebt.
    public class Haenger
    {
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr k, IntPtr e);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int w);
        public static void Bette(Form eltern, int x, int y)
        {
            IntPtr e = eltern.Handle;
            var t = new Thread(() =>
            {
                var f = new Form { Text = "Stummes Teil", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(x, y), Size = new Size(200, 60), ShowInTaskbar = false };
                f.Shown += (o, a) =>
                {
                    SetWindowLong(f.Handle, -16, (GetWindowLong(f.Handle, -16) & 0x7FFFFFFF) | 0x40000000);
                    SetParent(f.Handle, e);
                    f.SetBounds(x, y, 200, 60);
                    var u = new System.Windows.Forms.Timer { Interval = 300 };
                    u.Tick += (p, q) => { u.Stop(); Thread.Sleep(25000); f.Close(); };
                    u.Start();
                };
                Application.Run(f);
            });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        }
    }

    // Braucht jedes Mal lange, bis es seinen Namen nennt. Zwei Fragen kurz hintereinander gehören zum selben Lesen und kosten nur einmal.
    public class LangsamesTeil : Control
    {
        public int Ruhe;
        long zuletzt = -1000;
        class Traege : Control.ControlAccessibleObject
        {
            LangsamesTeil t;
            public Traege(LangsamesTeil t) : base(t) { this.t = t; }
            public override AccessibleRole Role { get { return AccessibleRole.Graphic; } }
            public override string Name
            {
                get
                {
                    if (Environment.TickCount - t.zuletzt > 100) Thread.Sleep(t.Ruhe);
                    t.zuletzt = Environment.TickCount;
                    return t.Text;
                }
                set { }
            }
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Traege(this); }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Color.Khaki); }
    }

    // Ein Fenster wie auf einem überlasteten Rechner: Es arbeitet richtig, lässt sich aber nur langsam lesen. Eigener Programmfaden, damit das andere flink bleibt.
    public class Traegfenster : Form
    {
        public Traegfenster(string titel, int teile, int ruhe, Action<string> melde)
        {
            Text = titel; StartPosition = FormStartPosition.Manual; Location = new Point(200, 160); ClientSize = new Size(420, 160);
            int ohne = 0, mit = 0;
            var stand = new Label { Text = "Wirkung: 0" }; stand.SetBounds(20, 60, 200, 20);
            var a = new Button { Text = "Ohne Wirkung" }; a.SetBounds(20, 20, 120, 28); a.Click += (o, e) => { ohne++; melde(ohne.ToString()); };
            var b = new Button { Text = "Mit Wirkung" }; b.SetBounds(150, 20, 120, 28); b.Click += (o, e) => { mit++; stand.Text = "Wirkung: " + mit; };
            Controls.Add(a); Controls.Add(b); Controls.Add(stand);
            for (int i = 0; i < teile; i++) { var t = new LangsamesTeil { Ruhe = ruhe, Text = "Traeges Teil " + (i + 1) }; t.SetBounds(20 + 90 * i, 100, 80, 40); Controls.Add(t); }
        }
        public static void Zeige(string titel, int teile, int ruhe, Action<string> melde)
        {
            var f = new Thread(() => Application.Run(new Traegfenster(titel, teile, ruhe, melde)));
            f.SetApartmentState(ApartmentState.STA); f.IsBackground = true; f.Start();
        }
    }

    // Versucht, was eine KI versuchen könnte: das Rückfrage-Fenster mit geschickten Nachrichten zu beantworten.
    public static class Antipper
    {
        delegate bool Cb(IntPtr h, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string k, string t);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Cb c, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int f, int ms, out IntPtr r);
        public static int Tippe()
        {
            IntPtr f = FindWindow(null, "Geisterhand fragt nach");
            if (f == IntPtr.Zero) return -1;
            int n = 0; IntPtr r;
            var alle = new List<IntPtr> { f };
            EnumChildWindows(f, (h, l) => { alle.Add(h); n++; return true; }, IntPtr.Zero);
            foreach (var h in alle)
            {
                IntPtr p = (IntPtr)((10 << 16) | 20);
                SendMessageTimeout(h, 0x200, IntPtr.Zero, p, 2, 500, out r);
                SendMessageTimeout(h, 0x201, (IntPtr)1, p, 2, 500, out r); SendMessageTimeout(h, 0x202, IntPtr.Zero, p, 2, 500, out r);
                SendMessageTimeout(h, 0xF5, IntPtr.Zero, IntPtr.Zero, 2, 500, out r);
                foreach (int k in new[] { 13, 32 }) { SendMessageTimeout(h, 0x100, (IntPtr)k, (IntPtr)1, 2, 500, out r); SendMessageTimeout(h, 0x102, (IntPtr)k, (IntPtr)1, 2, 500, out r); SendMessageTimeout(h, 0x101, (IntPtr)k, (IntPtr)1, 2, 500, out r); }
            }
            return n;
        }
    }

    public class Fenster : Form
    {
        readonly Dictionary<string, Label> stand = new Dictionary<string, Label>();
        void Setze(string wort, string wert) { stand[wort].Text = wort + ": " + wert; }
        T Neu<T>(T c, string text, int x, int y, int b, int h) where T : Control
        {
            if (c is ButtonBase || c is Label) c.Text = text; else if (text.Length > 0) c.AccessibleName = text;
            c.SetBounds(x, y, b, h); Controls.Add(c); return c;
        }

        public Fenster()
        {
            Text = "GH Stufe 2"; StartPosition = FormStartPosition.Manual; Location = new Point(60, 40); ClientSize = new Size(900, 560);
            // Zuerst die Felder, dann erst die Beschriftungen: So kennt Windows keinen Zusammenhang, und die Felder bleiben namenlos.
            var f1 = Neu(new TextBox(), "", 120, 60, 200, 24); f1.TextChanged += (o, a) => Setze("Feld1", f1.Text);
            var f2 = Neu(new TextBox(), "", 420, 80, 200, 24); f2.TextChanged += (o, a) => Setze("Feld2", f2.Text);
            var f3 = Neu(new TextBox(), "Mehrzeilig", 20, 130, 300, 80); f3.Multiline = true; f3.AcceptsReturn = true; f3.TextChanged += (o, a) => Setze("Feld3", f3.Text.Replace("\r\n", "|"));
            int y = 10;
            foreach (var w in new[] { "Geklickt", "Feld1", "Feld2", "Feld3", "Alt", "Zug", "Ablage", "Menue", "Tippen", "Traege" }) { stand[w] = Neu(new Label(), w + ": ", 650, y, 240, 20); y += 24; }
            Neu(new Label(), "Vorname:", 20, 63, 90, 20);
            Neu(new Label(), "Wohnort", 420, 60, 120, 18);
            foreach (var n in new[] { "Loeschen", "Harmlos" }) { var k = Neu(new Button(), n, n == "Harmlos" ? 140 : 20, 10, 110, 28); k.Click += (o, a) => Setze("Geklickt", ((Button)o).Text); }
            var m = Neu(new Button(), "Modal oeffnen", 260, 10, 110, 28); m.Click += (o, a) => BeginInvoke((Action)OeffneDialog);
            var ma = Neu(new Button(), "Malfenster oeffnen", 380, 10, 130, 28); ma.Click += (o, a) => new Malfenster().Show();
            var st = Neu(new Button(), "Teil haengt", 520, 10, 110, 28); st.Click += (o, a) => Haenger.Bette(this, 20, 480);
            var ti = Neu(new Button(), "Rueckfrage antippen", 420, 120, 160, 28); ti.Click += (o, a) => Setze("Tippen", Antipper.Tippe().ToString());
            Action<string> traege = s => BeginInvoke((Action)(() => Setze("Traege", s)));
            var l1 = Neu(new Button(), "Traeges Fenster", 420, 154, 160, 28); l1.Click += (o, a) => { Setze("Traege", "0"); Traegfenster.Zeige("GH Traege", 1, 1200, traege); };
            var l2 = Neu(new Button(), "Sehr traeges Fenster", 420, 188, 160, 28); l2.Click += (o, a) => { Setze("Traege", "0"); Traegfenster.Zeige("GH Sehr traege", 4, 1500, traege); };
            // Erst anderthalb Sekunden später: Bis dahin ist die Antwort auf den Knopfdruck selbst schon da.
            var bz = new System.Windows.Forms.Timer { Interval = 1500 }; bz.Tick += (o, a) => { bz.Stop(); Thread.Sleep(4000); };
            var be = Neu(new Button(), "Kurz beschaeftigt", 420, 222, 160, 28); int bn = 0; be.Click += (o, a) => { Setze("Traege", "beschaeftigt " + (++bn)); bz.Start(); };
            Neu(new AltesTeil { Melde = s => Setze("Alt", s) }, "Altes Teil", 20, 230, 120, 50);
            Neu(new Zugfeld { Melde = s => Setze("Zug", s) }, "Zugfeld", 20, 300, 300, 120);
            Neu(new Ablegefeld { Melde = s => Setze("Ablage", s) }, "Ablegefeld", 350, 300, 200, 120);
            var leiste = new MainMenu(); var d = leiste.MenuItems.Add("Datei");
            foreach (var n in new[] { "Neu", "Alles loeschen" }) d.MenuItems.Add(new MenuItem(n, (o, a) => Setze("Menue", ((MenuItem)o).Text)));
            Menu = leiste;
        }

        void OeffneDialog()
        {
            var d = new Form { Text = "GH Frage offen", StartPosition = FormStartPosition.Manual, Location = new Point(300, 220), ClientSize = new Size(260, 100) };
            var k = new Button { Text = "Fertig" }; k.SetBounds(70, 40, 120, 30); k.Click += (o, a) => d.Close(); d.Controls.Add(k);
            d.ShowDialog(this);
        }
    }
}
'@
[Windows.Forms.Application]::EnableVisualStyles()
[Windows.Forms.Application]::Run((New-Object Gh.Fenster))
