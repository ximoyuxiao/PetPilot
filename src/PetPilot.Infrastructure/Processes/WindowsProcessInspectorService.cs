using System.Diagnostics;
using System.IO;
using PetPilot.Application.Processes;

namespace PetPilot.Infrastructure.Processes;

public sealed class WindowsProcessInspectorService : IProcessInspectorService
{
    private static readonly HashSet<string> HighRiskProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "mimikatz",
        "rubeus",
        "lazagne",
        "beacon",
        "cobaltstrike",
        "metasploit",
        "msfconsole",
        "keylogger",
        "procdump",
        "procdump64",
        "netcat",
        "ncat",
        "xmrig",
        "coinminer",
        "cryptominer",
    };

    private static readonly string[] MinerKeywords =
    {
        "xmrig",
        "miner",
        "coinhive",
        "monero",
        "cryptonight",
    };

    private static readonly HashSet<string> SystemProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "svchost",
        "lsass",
        "winlogon",
        "csrss",
        "services",
        "smss",
        "explorer",
    };

    private static readonly HashSet<string> ScriptHostNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "powershell",
        "pwsh",
        "wscript",
        "cscript",
        "mshta",
        "rundll32",
        "regsvr32",
    };

    private static readonly HashSet<string> CommonHeavyProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome",
        "msedge",
        "firefox",
        "code",
        "devenv",
        "dotnet",
        "java",
        "python",
        "idea64",
    };

    public ValueTask<IReadOnlyList<ProcessUsage>> GetTopByMemoryAsync(int count = 5, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var items = new List<ProcessUsage>();
        var processes = Process.GetProcesses();

        foreach (var process in processes)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var memoryMb = process.WorkingSet64 / (1024d * 1024d);
                var name = string.IsNullOrWhiteSpace(process.ProcessName) ? "Unknown" : process.ProcessName;
                var isResponding = SafeReadResponding(process);

                items.Add(new ProcessUsage(process.Id, name, memoryMb, isResponding));
            }
            catch
            {
                // Ignore inaccessible process and continue.
            }
            finally
            {
                process.Dispose();
            }
        }

        var ordered = items
            .OrderByDescending(x => x.MemoryMb)
            .Take(Math.Max(1, count))
            .ToList();

        return ValueTask.FromResult<IReadOnlyList<ProcessUsage>>(ordered);
    }

    public ValueTask<IReadOnlyList<SuspiciousProcessFinding>> ScanSuspiciousProcessesAsync(int maxFindings = 5, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var findings = new List<SuspiciousProcessFinding>();
        var processes = Process.GetProcesses();

        foreach (var process in processes)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var processName = string.IsNullOrWhiteSpace(process.ProcessName) ? "Unknown" : process.ProcessName;
                var memoryMb = process.WorkingSet64 / (1024d * 1024d);
                var isResponding = SafeReadResponding(process);
                var executablePath = SafeReadExecutablePath(process);

                var finding = AnalyzeProcess(process.Id, processName, executablePath, memoryMb, isResponding);
                if (finding is not null)
                {
                    findings.Add(finding);
                }
            }
            catch
            {
                // Ignore inaccessible process and continue.
            }
            finally
            {
                process.Dispose();
            }
        }

        var ordered = findings
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ProcessId)
            .Take(Math.Max(1, maxFindings))
            .ToList();

        return ValueTask.FromResult<IReadOnlyList<SuspiciousProcessFinding>>(ordered);
    }

    public ValueTask<ProcessActionResult> TerminateProcessAsync(int processId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (processId <= 0)
        {
            return ValueTask.FromResult(new ProcessActionResult(false, "无效的进程 ID。"));
        }

        if (processId == Environment.ProcessId)
        {
            return ValueTask.FromResult(new ProcessActionResult(false, "不能结束 PetPilot 自身进程。"));
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            var name = process.ProcessName;

            process.Kill(entireProcessTree: true);
            var exited = process.WaitForExit(2500);

            if (!exited)
            {
                return ValueTask.FromResult(new ProcessActionResult(false, $"进程 {name}({processId}) 未在预期时间内退出。"));
            }

            return ValueTask.FromResult(new ProcessActionResult(true, $"已结束进程 {name}({processId})。"));
        }
        catch (InvalidOperationException)
        {
            return ValueTask.FromResult(new ProcessActionResult(true, $"进程 {processId} 已退出。"));
        }
        catch (Exception ex)
        {
            return ValueTask.FromResult(new ProcessActionResult(false, $"结束进程失败：{ex.Message}"));
        }
    }

    private static SuspiciousProcessFinding? AnalyzeProcess(int processId, string processName, string? executablePath, double memoryMb, bool isResponding)
    {
        var normalizedName = processName.Trim();
        var score = 0;
        var reasons = new List<string>();

        if (HighRiskProcessNames.Contains(normalizedName))
        {
            score += 85;
            reasons.Add("命中高风险工具名称");
        }

        if (ContainsAny(normalizedName, MinerKeywords))
        {
            score += 75;
            reasons.Add("疑似挖矿程序命名特征");
        }

        if (SystemProcessNames.Contains(normalizedName) && !string.IsNullOrWhiteSpace(executablePath) && !IsUnderWindowsDirectory(executablePath))
        {
            score += 80;
            reasons.Add("系统进程名但路径不在 Windows 目录");
        }

        if (ScriptHostNames.Contains(normalizedName) && IsLikelyUserPath(executablePath))
        {
            score += 55;
            reasons.Add("脚本宿主在临时或下载目录运行");
        }

        if (IsLikelyUserPath(executablePath) && score < 50)
        {
            score += 20;
            reasons.Add("可执行文件位于高风险用户目录");
        }

        if (!isResponding && memoryMb > 500)
        {
            score += 20;
            reasons.Add("进程无响应且内存占用较高");
        }

        if (memoryMb > 1400 && !CommonHeavyProcessNames.Contains(normalizedName))
        {
            score += 15;
            reasons.Add("内存占用明显偏高");
        }

        if (score < 50)
        {
            return null;
        }

        var reason = string.Join("；", reasons.Distinct(StringComparer.OrdinalIgnoreCase).Take(3));
        var severity = score >= 75 ? SuspiciousProcessSeverity.High : SuspiciousProcessSeverity.Medium;
        var suggestion = severity == SuspiciousProcessSeverity.High
            ? "建议立即核对来源并进行安全扫描，必要时结束该进程。"
            : "建议确认进程来源，若非本人安装可考虑结束并排查。";

        return new SuspiciousProcessFinding(
            processId,
            normalizedName,
            executablePath,
            severity,
            score,
            reason,
            suggestion);
    }

    private static string? SafeReadExecutablePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static bool SafeReadResponding(Process process)
    {
        try
        {
            return process.Responding;
        }
        catch
        {
            return true;
        }
    }

    private static bool IsUnderWindowsDirectory(string executablePath)
    {
        var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return IsUnderPath(executablePath, windowsDirectory);
    }

    private static bool IsLikelyUserPath(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        var tempPath = Path.GetTempPath();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = Path.Combine(userProfile, "Downloads");

        return IsUnderPath(executablePath, tempPath)
            || IsUnderPath(executablePath, Path.Combine(localAppData, "Temp"))
            || IsUnderPath(executablePath, roamingAppData)
            || IsUnderPath(executablePath, downloads);
    }

    private static bool IsUnderPath(string targetPath, string basePath)
    {
        if (string.IsNullOrWhiteSpace(targetPath) || string.IsNullOrWhiteSpace(basePath))
        {
            return false;
        }

        try
        {
            var fullTarget = Path.GetFullPath(targetPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullBase = Path.GetFullPath(basePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            return fullTarget.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool ContainsAny(string value, IEnumerable<string> keywords)
    {
        foreach (var keyword in keywords)
        {
            if (value.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
