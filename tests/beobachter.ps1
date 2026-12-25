# Ein Programm, das die Zwischenablage beobachtet und die Schutz-Formate nicht beachtet, wie manche Fernzugriffe und virtuelle Maschinen.
# Schreibt nur auf, ob es den Prüftext bekam, nie den Inhalt. Endet von selbst, spätestens nach 60 Sekunden.
param([string]$datei)
Add-Type -ReferencedAssemblies System.Windows.Forms -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public class GhBeobachter : NativeWindow
{
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    readonly string datei;
    public GhBeobachter(string datei)
    {
        this.datei = datei;
        CreateHandle(new CreateParams { Parent = (IntPtr)(-3) });
        AddClipboardFormatListener(Handle);
        File.AppendAllText(datei, "bereit ");
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x031D) Sieh();
        base.WndProc(ref m);
    }
    void Sieh()
    {
        for (int i = 0; i < 40; i++)
        {
            if (!OpenClipboard(Handle)) { Thread.Sleep(5); continue; }
            string t = null;
            try
            {
                IntPtr h = GetClipboardData(13);
                IntPtr p = h == IntPtr.Zero ? IntPtr.Zero : GlobalLock(h);
                if (p != IntPtr.Zero) { t = Marshal.PtrToStringUni(p); GlobalUnlock(h); }
            }
            finally { CloseClipboard(); }
            File.AppendAllText(datei, t == null ? "leer " : t.Contains("GH-Beobachtet") ? "gesehen " : "anderes ");
            return;
        }
    }
}
'@
$b = New-Object GhBeobachter $datei
$t = [Diagnostics.Stopwatch]::StartNew()
while ($t.Elapsed.TotalSeconds -lt 60 -and -not (Test-Path -LiteralPath ($datei + '.ende'))) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 2 }
