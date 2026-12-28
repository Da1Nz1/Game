using System.Text;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

internal static class Program
{
    private static string? _testRoot;

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Any(x => x.Equals("--smoke-test", StringComparison.OrdinalIgnoreCase) ||
                          x.Equals("--smoke-test-full", StringComparison.OrdinalIgnoreCase)))
            _testRoot = Directory.CreateTempSubdirectory("DAO-smoke-").FullName;
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ReportFatal(e.ExceptionObject as Exception ?? new Exception("未知致命错误"));

        if (args.Contains("--compat-check"))
        {
            Application.Run(new PortableDialog(args.Contains("--english")));
            return;
        }
        var smokeFull = args.Any(a => a.Equals("--smoke-test-full", StringComparison.OrdinalIgnoreCase));
        var smoke = smokeFull || args.Any(a => a.Equals("--smoke-test", StringComparison.OrdinalIgnoreCase));
        try
        {
            Application.Run(new MainForm(smoke, smokeFull, dataRoot: _testRoot));
        }
        catch (Exception ex)
        {
            ReportFatal(ex);
        }
    }

    private static void ReportFatal(Exception ex)
    {
        try
        {
            var root = _testRoot ?? AppPaths.DefaultDataRoot;
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, $"crash-{DateTime.UtcNow:yyyyMMdd-HHmmss}.log");
            File.WriteAllText(path,
                $"{DateTime.UtcNow:O}\n{ex}\n", new UTF8Encoding(false));
            MessageBox.Show(
                "管理器遇到未处理的错误。已写入本机崩溃日志（不包含存档内容）：\n" + path +
                "\n\n" + ex.Message, "运行错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch
        {
            MessageBox.Show(ex.Message, "运行错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
