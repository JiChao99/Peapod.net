using System.Runtime.InteropServices;
using System.Text;
using AwA.Arc;
using Peapod;
using Peapod.Core;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;
using AwAUI.WebView.Desktop;

namespace Peapod
{
    /// <summary>
    /// 进程入口。Windows 上必须用 [STAThread]：WebView2 的
    /// CreateCoreWebView2Environment 要求调用线程是 STA，而 .NET 默认把主线程
    /// 初始化成 MTA，会以 0x80010106（RPC_E_CHANGED_MODE）失败。
    /// 顶层语句生成的 Main 无法附加该特性，因此这里显式声明。
    /// </summary>
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        private static int Main(string[] args)
        {
            if (Cli.IsCommand(args))
            {
                return RunCli(args);
            }
            // 0.3 组合根：平台 / GPU 渲染（不可用自动回退软件） / 系统字体文本引擎均为默认；
            // --software、--devtools 由框架统一从启动参数识别。
            var builder = AwAppBuilder.Create()
                .UseAppId("Peapod")
                .UseSingleInstance("Peapod")
                .UseWebView()
                .UseDevToolsPanel();

            return builder.Run<PeapodApplication>(args);
        }

        private static int RunCli(string[] args)
        {
            if (OperatingSystem.IsWindows())
            {
                try
                {
                    // WinExe 默认没有控制台；从终端启动 CLI 子命令时附着到父控制台。
                    // 标准输入输出已被重定向（管道/文件）时保持原句柄，不覆盖。
                    if (AttachConsole(-1) && args[0] != "mcp")
                    {
                        if (!Console.IsOutputRedirected)
                        {
                            var conout = new FileStream("CONOUT$", FileMode.Open, FileAccess.Write);
                            Console.SetOut(new StreamWriter(conout, new UTF8Encoding(false)) { AutoFlush = true });
                        }
                        if (!Console.IsErrorRedirected)
                        {
                            var conerr = new FileStream("CONOUT$", FileMode.Open, FileAccess.Write);
                            Console.SetError(new StreamWriter(conerr, new UTF8Encoding(false)) { AutoFlush = true });
                        }
                    }
                }
                catch
                {
                }
            }
            try
            {
                if (args[0] == "mcp")
                {
                    var utf8 = new UTF8Encoding(false);
                    using var stdin = new StreamReader(Console.OpenStandardInput(), utf8);
                    using var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = false };
                    Cli.TryRun(args, stdin, stdout, Console.Error, out var code);
                    stdout.Flush();
                    return code;
                }
                Cli.TryRun(args, Console.In, Console.Out, Console.Error, out var exitCode);
                Console.Out.Flush();
                Console.Error.Flush();
                return exitCode;
            }
            catch (Exception ex)
            {
                try
                {
                    Console.Error.WriteLine("peapod: " + ex.Message);
                }
                catch
                {
                }
                return 1;
            }
        }
    }
}

namespace Peapod
{
    /// <summary>Peapod 应用入口：注册 Arc 组件库与主题，创建主窗口并接线 MCP/截图服务。</summary>
    public sealed class PeapodApplication : Application, IDisposable
    {
        private AppServices? _services;

        public override void Initialize()
        {
            ArcControls.Register();
            ArcTheme.Register();
            // 单实例判定在 RunApplication 中先于 Initialize 执行，副实例不会启动 MCP 或占用端口。
            _services = new AppServices();
        }

        public override void OnExit(int exitCode)
        {
            Dispose();
            base.OnExit(exitCode);
        }

        public void Dispose()
        {
            _services?.Dispose();
            _services = null;
        }

        public override void OnFrameworkInitializationCompleted()
        {
            var services = _services ??= new AppServices();
            var shell = new PeapodShell { Services = services };

            switch (Lifetime)
            {
                case DesktopApplicationLifetime desktop:
                    var window = new Window(new WindowOptions
                    {
                        Title = "Peapod",
                        Size = new Size(1440, 900),
                        MinWidth = 1000,
                        MinHeight = 640,
                        // 用 Arc TitleBar 自绘顶栏，和 Go + MyGo 的深色一体化标题栏保持一致。
                        Decorations = WindowDecorations.None,
                        // Windows GPU 渲染启用双源混合 LCD 子像素文字（跟随系统 ClearType / RGB-BGR 排列）。
                        TextAntialiasing = OperatingSystem.IsWindows()
                            ? TextAntialiasingMode.Auto
                            : TextAntialiasingMode.Grayscale,
                    })
                    {
                        Content = shell,
                    };
                    desktop.MainWindow = window;
                    services.Window = window;
                    PlatformCapture.Window = window;
                    break;
                case SingleViewApplicationLifetime singleView:
                    singleView.MainView = shell;
                    break;
            }
        }
    }
}
