// Pretends to be a heavy game: a window in front and every core kept busy. Counts how much work it gets done.
using System; using System.IO; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Forms; using System.Drawing;
static class FakeGame
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte s, int f, IntPtr e);
    static long work;
    [STAThread] static void Main(string[] a)
    {
        var full = a.Length > 0 && a[0] == "full"; var s = Screen.PrimaryScreen.Bounds;
        var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, TopMost = true, BackColor = Color.Black, Bounds = full ? s : new Rectangle(s.Right - 60, s.Bottom - 120, 60, 60) };
        f.Shown += (o, e) => { keybd_event(0x12, 0, 0, IntPtr.Zero); SetForegroundWindow(f.Handle); keybd_event(0x12, 0, 2, IntPtr.Zero); f.Activate(); };
        for (var i = 0; i < Environment.ProcessorCount * 2; i++) new Thread(() => { double x = 1; while (true) { for (var n = 0; n < 200000; n++) x = Math.Sqrt(x + n); Interlocked.Increment(ref work); } }) { IsBackground = true }.Start();
        new Thread(() => { Thread.Sleep(9000); while (true) { var w = Interlocked.Read(ref work); Thread.Sleep(5000); try { File.WriteAllText(Application.ExecutablePath + ".txt", ((Interlocked.Read(ref work) - w) / 5).ToString() + " per second"); } catch { } } }) { IsBackground = true }.Start();
        Application.Run(f);
    }
}
