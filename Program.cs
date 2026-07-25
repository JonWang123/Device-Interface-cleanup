using System;
using System.Windows.Forms;

namespace UsbDeepCleanTool.WinForms
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (SelfSystemRegistryCleanupRunner.TryHandleSystemCleanupMode(args))
            {
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}