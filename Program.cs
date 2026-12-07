namespace PetitPlanetFrameRate;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        try
        {
            Run();
        }
        catch (Exception error)
        {
            ShowStartupError(0, error.GetBaseException().Message, "星布谷地帧率启动失败", 0x10);
        }
    }

    private static void Run()
    {
        ApplicationConfiguration.Initialize();
        Mutex instance;
        bool first;
        try
        {
            instance = new Mutex(true, @"Local\PetitPlanetFrameRate", out first);
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show("请先退出已打开的帧率工具，再启动此版本。", "星布谷地帧率", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using (instance)
        {
            if (first)
                Application.Run(new FrameRateWindow());
            else
                MessageBox.Show("帧率工具已打开。若窗口已收起，请双击任务栏右下角的托盘图标。", "星布谷地帧率", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int ShowStartupError(nint window, string text, string title, uint type);
}
