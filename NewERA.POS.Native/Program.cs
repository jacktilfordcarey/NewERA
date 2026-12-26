namespace NewERA.POS.Native;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using (var screen = Graphics.FromHwnd(IntPtr.Zero))
            Theme.Initialize(Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 700), screen.DpiX / 96F);
        Application.Run(new Form1());
    }
}
