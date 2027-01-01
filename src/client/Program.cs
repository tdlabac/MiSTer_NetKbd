using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("NetKbd")]
[assembly: AssemblyDescription("Network keyboard for MiSTer FPGA")]
[assembly: AssemblyVersion("0.1.0.0")]

namespace NetKbd
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (Environment.GetEnvironmentVariable(AskPass.Variable) != null)
                return AskPass.Run(args.Length > 0 ? args[0] : "Heslo:");

            Application.Run(new MainForm());
            return 0;
        }

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();
    }
}
