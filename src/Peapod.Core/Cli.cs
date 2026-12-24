using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Peapod.Core;

/// <summary>非 GUI 命令行入口：version / help / skill / mcp（对应 Go 版 cli.go）。</summary>
public static class Cli
{
    public const string AppVersion = "0.20.1";

    public const string Help = """
        Peapod - repeat less, know more.

        Usage:
          Peapod                 Open the Peapod window.
          Peapod mcp             Run the stdio MCP bridge for AI agents.
          Peapod skill           Print Peapod's agent skill (SKILL.md).
          Peapod skill --install Install the skill into ~/.claude/skills and ~/.agents/skills.
          Peapod --version       Print the version.
        """;

    private static readonly Lazy<string> SkillLazy = new(LoadSkill);

    public static string SkillText => SkillLazy.Value;

    public static bool IsCommand(string[] args) =>
        args.Length > 0 && args[0] is "mcp" or "skill" or "version" or "--version" or "-v" or "help" or "--help" or "-h";

    public static bool TryRun(
        string[] args,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr,
        out int exitCode,
        Func<Task>? startApp = null,
        string? discoveryPath = null)
    {
        exitCode = 0;
        if (args.Length == 0)
        {
            return false;
        }
        switch (args[0])
        {
            case "mcp":
                exitCode = RunMcp(stdin, stdout, stderr, startApp, discoveryPath);
                return true;
            case "skill":
                exitCode = RunSkill(args.AsSpan(1).ToArray(), stdout, stderr);
                return true;
            case "version":
            case "--version":
            case "-v":
                stdout.WriteLine(AppVersion);
                return true;
            case "help":
            case "--help":
            case "-h":
                stdout.Write(Help);
                return true;
            default:
                return false;
        }
    }

    private static int RunMcp(TextReader stdin, TextWriter stdout, TextWriter stderr, Func<Task>? startApp, string? discoveryPath)
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PEAPOD_MCP_DISABLE")))
        {
            stderr.WriteLine("peapod mcp: peapod MCP is disabled (PEAPOD_MCP_DISABLE is set)");
            return 1;
        }
        try
        {
            var path = discoveryPath ?? McpDiscoveryFile.DefaultPath();
            using var shim = new McpShim(stdin, stdout, stderr, path, startApp ?? StartAppProcess);
            return shim.Run();
        }
        catch (Exception ex)
        {
            stderr.WriteLine("peapod mcp: " + ex.Message);
            return 1;
        }
    }

    private static Task StartAppProcess()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            throw new InvalidOperationException("cannot resolve the Peapod executable path");
        }
        var workDir = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory;
        if (OperatingSystem.IsWindows())
        {
            StartDetachedWindows(exe, workDir);
        }
        else
        {
            // Unix：重定向到 /dev/null 并让子进程脱离当前 stdio 管道，避免 shim 退出后
            // MCP 客户端仍因为子进程持有管道而等待 EOF。
            var psi = new ProcessStartInfo
            {
                FileName = "/bin/sh",
                UseShellExecute = false,
                WorkingDirectory = workDir,
            };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add("cd \"$1\" && exec \"$2\" </dev/null >/dev/null 2>&1 &");
            psi.ArgumentList.Add("sh");
            psi.ArgumentList.Add(workDir);
            psi.ArgumentList.Add(exe);
            using var shell = Process.Start(psi)
                ?? throw new InvalidOperationException("could not start the Peapod process");
            shell.WaitForExit(5000);
        }
        return Task.CompletedTask;
    }

    private static void StartDetachedWindows(string exe, string workDir)
    {
        const uint createNewProcessGroup = 0x00000200;
        const uint detachedProcess = 0x00000008;
        var si = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>() };
        var cmd = new StringBuilder("\"" + exe + "\"");
        if (!CreateProcessW(
                exe,
                cmd,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                createNewProcessGroup | detachedProcess,
                IntPtr.Zero,
                workDir,
                ref si,
                out var pi))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "could not start Peapod");
        }
        if (pi.hProcess != IntPtr.Zero)
        {
            CloseHandle(pi.hProcess);
        }
        if (pi.hThread != IntPtr.Zero)
        {
            CloseHandle(pi.hThread);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public IntPtr lpReserved;
        public IntPtr lpDesktop;
        public IntPtr lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(
        string? lpApplicationName,
        StringBuilder lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        bool bInheritHandles,
        uint dwCreationFlags,
        IntPtr lpEnvironment,
        string? lpCurrentDirectory,
        ref StartupInfo lpStartupInfo,
        out ProcessInformation lpProcessInformation);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);

    private static int RunSkill(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var install = false;
        foreach (var arg in args)
        {
            switch (arg)
            {
                case "--install":
                case "install":
                    install = true;
                    break;
                default:
                    stderr.WriteLine($"peapod skill: unknown argument \"{arg}\"");
                    return 2;
            }
        }
        if (!install)
        {
            try
            {
                stdout.Write(SkillText);
                return 0;
            }
            catch (Exception ex)
            {
                stderr.WriteLine("peapod skill: write output: " + ex.Message);
                return 1;
            }
        }
        try
        {
            var dirs = SkillInstallDirs();
            var (installed, skipped, error) = InstallSkill(dirs);
            if (error is not null)
            {
                stderr.WriteLine("peapod skill --install: " + error);
                return 1;
            }
            foreach (var path in installed)
            {
                stdout.WriteLine("installed " + path);
            }
            foreach (var path in skipped)
            {
                stderr.WriteLine("kept existing non-Peapod skill at " + path);
            }
            return 0;
        }
        catch (Exception ex)
        {
            stderr.WriteLine("peapod skill --install: " + ex.Message);
            return 1;
        }
    }

    public static List<string> SkillInstallDirs(string? home = null)
    {
        if (string.IsNullOrEmpty(home))
        {
            home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
        if (string.IsNullOrEmpty(home))
        {
            throw new InvalidOperationException("cannot resolve the user home directory");
        }
        return
        [
            Path.Combine(home, ".claude", "skills", "peapod"),
            Path.Combine(home, ".agents", "skills", "peapod"),
        ];
    }

    /// <summary>把 SKILL.md 写到每个目标目录；仅当已有文件声明的 name 是 peapod 时才覆盖。</summary>
    public static (List<string> Installed, List<string> Skipped, string? Error) InstallSkill(IEnumerable<string> dirs)
    {
        var installed = new List<string>();
        var skipped = new List<string>();
        var bytes = Encoding.UTF8.GetBytes(SkillText);
        foreach (var dir in dirs)
        {
            var path = Path.Combine(dir, "SKILL.md");
            if (File.Exists(path))
            {
                try
                {
                    if (!SkillIsPeapod(File.ReadAllText(path)))
                    {
                        skipped.Add(path);
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    return (installed, skipped, ex.Message);
                }
            }
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(path, bytes);
                installed.Add(path);
            }
            catch (Exception ex)
            {
                return (installed, skipped, ex.Message);
            }
        }
        return (installed, skipped, null);
    }

    /// <summary>解析 YAML front matter 的顶层 name 字段，避免描述文本误匹配。</summary>
    public static bool SkillIsPeapod(string data)
    {
        var text = data.Replace("\r\n", "\n");
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            return false;
        }
        var rest = text["---\n".Length..];
        var end = rest.IndexOf("\n---", StringComparison.Ordinal);
        if (end < 0)
        {
            return false;
        }
        var lines = rest[..end].Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0 || line[0] is ' ' or '\t' or '#' or '-')
            {
                continue;
            }
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }
            var key = line[..colon].Trim();
            if (!string.Equals(key, "name", StringComparison.Ordinal))
            {
                continue;
            }
            var value = line[(colon + 1)..].Trim();
            // 去掉行内注释（引号之外）。
            value = StripYamlComment(value).Trim();
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }
            if (string.Equals(value.Trim(), "peapod", StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static string StripYamlComment(string value)
    {
        var quote = '\0';
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (quote != '\0')
            {
                if (ch == quote)
                {
                    quote = '\0';
                }
                continue;
            }
            if (ch is '"' or '\'')
            {
                quote = ch;
                continue;
            }
            if (ch == '#' && (i == 0 || char.IsWhiteSpace(value[i - 1])))
            {
                return value[..i];
            }
        }
        return value;
    }

    private static string LoadSkill()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("Peapod.Core.Skill.md")
            ?? throw new InvalidOperationException("embedded skill resource is missing");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
