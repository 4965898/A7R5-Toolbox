// Windows 自带 .NET Framework 启动入口，用户无需进入运行库目录。
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("A7R5 Toolbox")]
[assembly: AssemblyProduct("A7R5 Toolbox")]
[assembly: AssemblyVersion("0.9.0.0")]

internal static class Launcher
{
    [STAThread]
    private static void Main()
    {
        try
        {
            string app = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app");
            string exe = Path.Combine(app, "A7R5Toolbox.exe");
            if (!File.Exists(exe) || !File.Exists(Path.Combine(app,"R5Core","R5Core.exe")))
                throw new FileNotFoundException("没有找到完整的 app 文件夹。请先解压整个压缩包，再双击启动。");
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = app, UseShellExecute = false });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "A7R5 Toolbox 未能启动", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
