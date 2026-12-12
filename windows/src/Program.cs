using System;
using System.Threading;
using System.Windows.Forms;

namespace LanDrop
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "LanDrop.SingleInstance.v1", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("「局域网快传」已经在运行了，请查看任务栏。", "局域网快传",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}