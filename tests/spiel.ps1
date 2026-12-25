# Ein „Spiel“ im Vollbild für vollbild.ps1. Es schreibt lückenlos mit, welches Fenster nach vorn kommt: Windows meldet jeden Wechsel über einen Haken,
# auch einen, der nur einen Augenblick dauert. Nachsehen in Abständen würde ihn verpassen.
# Zeilen in der Datei: "bereit", "vorn 0x… Titel" (ein anderes Fenster kam nach vorn), "verloren" (das Spiel selbst wurde inaktiv),
# "gemeldet 0x… Titel" (Windows meldet den Wechsel, das Spiel ist aber noch vorn: So ist es bei jedem neuen Fenster, das ohne Fokus aufgeht).
# Ein kurzer echter Wechsel steht trotzdem da: Windows sagt dem Spiel jedes Mal selbst, dass es inaktiv wird, das ergibt "verloren".
# Datei + ".klein" macht aus dem Vollbild ein kleines Fenster, Datei + ".ende" beendet. Endet von selbst nach zehn Minuten.
param([string]$datei)
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

public class GhSpiel : Form
{
    delegate void Haken(IntPtr h, uint was, IntPtr fenster, int teil, int kind, uint faden, uint zeit);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint von, uint bis, IntPtr modul, Haken h, uint pid, uint faden, uint art);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool an);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder t, int n);
    readonly string datei;
    readonly Haken haken;
    readonly DateTime start = DateTime.UtcNow;
    readonly Timer takt = new Timer { Interval = 50 };
    bool bereit;
    IntPtr zuletzt;

    public GhSpiel(string datei)
    {
        this.datei = datei;
        Text = "GH Spiel";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen.Bounds;
        BackColor = Color.DarkSlateBlue;
        haken = Gemeldet;
        SetWinEventHook(3, 3, IntPtr.Zero, haken, 0, 0, 0);      // EVENT_SYSTEM_FOREGROUND, alle Programme
        takt.Tick += (o, a) => Sieh();
        takt.Start();
    }

    void Schreib(string t)
    {
        using (var s = new FileStream(datei, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        { var b = Encoding.UTF8.GetBytes(t + "\n"); s.Write(b, 0, b.Length); }
    }

    void Gemeldet(IntPtr h, uint was, IntPtr f, int teil, int kind, uint faden, uint zeit)
    {
        if (!bereit || f == Handle) return;
        var t = new StringBuilder(200);
        GetWindowTextW(f, t, t.Capacity);
        if (GetForegroundWindow() == f) zuletzt = f;
        Schreib((GetForegroundWindow() == Handle ? "gemeldet" : "vorn") + " 0x" + f.ToInt64().ToString("X") + " " + t);
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (bereit) Schreib("verloren"); }

    public void NachVorn()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == Handle) return;
        uint ich = GetCurrentThreadId(), er = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, IntPtr.Zero);
        bool dran = er != 0 && er != ich && AttachThreadInput(ich, er, true);
        BringToFront();
        SetForegroundWindow(Handle);
        if (dran) AttachThreadInput(ich, er, false);
    }

    void Sieh()
    {
        if (!bereit)
        {
            if (GetForegroundWindow() == Handle) { bereit = true; Schreib("bereit"); }
            else NachVorn();
        }
        else
        {
            // Wer liegt jetzt vorn? Windows meldet einen Wechsel nicht noch einmal, wenn es ihn vorher schon gemeldet, aber nicht ausgeführt hat.
            IntPtr fg = GetForegroundWindow();
            if (fg == Handle) zuletzt = IntPtr.Zero;
            else if (fg != IntPtr.Zero && fg != zuletzt)
            {
                zuletzt = fg;
                var t = new StringBuilder(200);
                GetWindowTextW(fg, t, t.Capacity);
                Schreib("vorn 0x" + fg.ToInt64().ToString("X") + " " + t);
            }
        }
        if (File.Exists(datei + ".klein") && FormBorderStyle == FormBorderStyle.None) { FormBorderStyle = FormBorderStyle.FixedSingle; Bounds = new Rectangle(20, 20, 420, 300); }
        if (File.Exists(datei + ".ende") || (DateTime.UtcNow - start).TotalMinutes > 10) Close();
    }
}
'@
[Windows.Forms.Application]::Run((New-Object GhSpiel $datei))
