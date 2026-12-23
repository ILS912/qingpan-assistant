using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace QingPan
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                ShowFatal(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                ShowFatal(e.ExceptionObject as Exception);
            };

            try
            {
                ScanEnvironment env;
                string sandbox;
                if (TryGetSandboxArgument(args, out sandbox))
                {
                    string error;
                    if (!ScanEnvironmentFactory.TryCreateSandbox(sandbox, out env, out error))
                    {
                        MessageBox.Show("无法启动沙盒测试模式：\r\n" + error, "清盘助手",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
                else
                {
                    env = ScanEnvironmentFactory.CreateDefault();
                }
                Application.Run(new MainForm(env, args));
            }
            catch (Exception ex)
            {
                ShowFatal(ex);
            }
        }

        private static bool TryGetSandboxArgument(string[] args, out string sandbox)
        {
            sandbox = null;
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i] ?? string.Empty;
                if (arg == "--sandbox" && i + 1 < args.Length)
                {
                    sandbox = args[i + 1];
                }
                else if (arg.StartsWith("--sandbox=", StringComparison.OrdinalIgnoreCase))
                {
                    sandbox = arg.Substring("--sandbox=".Length);
                }
                if (!string.IsNullOrEmpty(sandbox))
                {
                    sandbox = sandbox.Trim().Trim('"');
                    return true;
                }
            }
            return false;
        }

        private static void ShowFatal(Exception ex)
        {
            string message = ex == null ? "发生了未知错误。" : ex.Message;
            try
            {
                string detail = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n"
                    + (ex == null ? "unknown" : ex.GetType().FullName + ": " + ex.Message + "\r\n" + ex.StackTrace);
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "QingPan-fatal.log"), detail);
            }
            catch
            {
                // Diagnostics must never mask the original error.
            }
            try
            {
                MessageBox.Show("清盘助手遇到意外错误：\r\n\r\n" + message + "\r\n\r\n没有自动删除任何文件。",
                    "清盘助手", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch
            {
                // Nothing else can be done here.
            }
        }
    }
}
