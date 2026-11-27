// 离线渲染界面：不移动鼠标、不抢焦点，把窗体直接画到 PNG。
// 用法：render-ui <ScaleSimulator.exe> <main|settings|virtual> <out.png> [remember:0|1]
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("usage: render-ui <ScaleSimulator.exe> <main|settings|virtual> <out.png> [remember]");
            return 2;
        }

        try
        {
            return Run(args[0], args[1], args[2], args.Length > 3 && args[3] == "1");
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAILED: " + ex.GetType().FullName + " :: " + SafeMessage(ex));
            Exception inner = ex.InnerException;
            int guard = 0;
            while (inner != null && guard++ < 4)
            {
                Console.WriteLine("  inner: " + inner.GetType().FullName + " :: " + SafeMessage(inner));
                inner = inner.InnerException;
            }
            return 4;
        }
    }

    private static string SafeMessage(Exception ex)
    {
        try { return ex.Message; } catch { return "(message unavailable)"; }
    }

    private static int Run(string exePath, string which, string outPath, bool remember)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Assembly asm = Assembly.LoadFrom(exePath);
        Type settingsType = asm.GetType("ScaleSimulator.Core.AppSettings", true);
        Form form;

        if (which == "settings")
        {
            object settings = Activator.CreateInstance(settingsType, true);
            if (remember)
            {
                FieldInfo f = settingsType.GetField("Remember", BindingFlags.Public | BindingFlags.Instance);
                if (f != null) f.SetValue(settings, true);
            }

            Type formType = asm.GetType("ScaleSimulator.UI.SettingsForm", true);
            ConstructorInfo ctor = formType.GetConstructor(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { settingsType }, null);
            if (ctor == null)
            {
                Console.WriteLine("找不到 SettingsForm(AppSettings) 构造函数");
                return 3;
            }
            form = (Form)ctor.Invoke(new[] { settings });
        }
        else if (which == "main")
        {
            Type formType = asm.GetType("ScaleSimulator.UI.MainForm", true);
            form = (Form)Activator.CreateInstance(formType, true);
        }
        else if (which == "virtual")
        {
            Type formType = asm.GetType("ScaleSimulator.UI.VirtualPortForm", true);
            form = (Form)Activator.CreateInstance(formType, true);
        }
        else
        {
            Console.WriteLine("未知目标: " + which + "（只用 main / settings / virtual）");
            return 2;
        }

        using (form)
        {
            // 放到屏幕外显示：子控件才有句柄、才会被画出来，但用户看不到也抢不到焦点
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-6000, -6000);
            form.ShowInTaskbar = false;
            form.Show();
            Application.DoEvents();
            System.Threading.Thread.Sleep(400);
            Application.DoEvents();
            form.PerformLayout();
            foreach (Control c in form.Controls) c.PerformLayout();
            Application.DoEvents();

            Size size = form.Size;
            using (var bmp = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height)))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(outPath, ImageFormat.Png);
            }

            Console.WriteLine("saved " + outPath + " (" + size.Width + "x" + size.Height + ")");
            form.Close();
        }

        return 0;
    }
}
