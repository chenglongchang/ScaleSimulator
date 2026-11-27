using System;
using System.Threading;
using System.Windows.Forms;
using ScaleSimulator.UI;

namespace ScaleSimulator
{
    internal static class Program
    {
        private static Mutex _singleInstance;

        [STAThread]
        private static void Main()
        {
            // 只允许一个实例（两个窗口同时占一个串口只会互相打架）
            bool createdNew;
            _singleInstance = new Mutex(true, "ScaleSimulator.SingleInstance", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("电子秤模拟器已经在运行了。", "电子秤模拟器",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Application.ThreadException += (s, e) => ShowFatal(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ShowFatal(e.ExceptionObject as Exception);

            try
            {
                Application.Run(new MainForm());
            }
            finally
            {
                GC.KeepAlive(_singleInstance);
                _singleInstance.ReleaseMutex();
            }
        }

        private static void ShowFatal(Exception ex)
        {
            try
            {
                MessageBox.Show(
                    "程序遇到一个内部错误：\r\n\r\n" + (ex == null ? "未知错误" : ex.Message) +
                    "\r\n\r\n窗口会继续运行，如果反复出现请重新启动。",
                    "电子秤模拟器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch
            {
                // 连弹窗都失败时安静退出，不要再抛
            }
        }
    }
}
