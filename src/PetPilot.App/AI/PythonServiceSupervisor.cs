using System.Diagnostics;
using System.IO;
using System.Net.Http;
using PetPilot.App.Settings;

namespace PetPilot.App.AI;

public sealed class PythonServiceSupervisor : IAsyncDisposable
{
    private readonly AiChatSettings _settings;
    private readonly HttpClient _httpClient;
    private Process? _ownedProcess;

    public PythonServiceSupervisor(AiChatSettings settings)
    {
        _settings = settings.Normalize();
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(2),
        };
    }

    public async ValueTask EnsureRunningAsync(CancellationToken cancellationToken = default)
    {
        if (await IsHealthyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var serviceRoot = ResolvePythonServiceRoot();
        if (serviceRoot is null)
        {
            return;
        }

        var pythonExe = Path.Combine(serviceRoot, ".venv", "Scripts", "python.exe");
        var servePy = Path.Combine(serviceRoot, "serve.py");
        if (!File.Exists(pythonExe) || !File.Exists(servePy))
        {
            return;
        }

        var endpoint = BuildEndpoint();
        var psi = new ProcessStartInfo
        {
            FileName = pythonExe,
            WorkingDirectory = serviceRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            Arguments = BuildArguments(servePy, endpoint.host, endpoint.port, _settings.PythonServiceConfigPath),
        };
        psi.Environment["PETPILOT_CHAT_HISTORY_DB_PATH"] = _settings.ChatHistoryDbPath;
        psi.Environment["PETPILOT_SERVER_HISTORY_DB_PATH"] = _settings.ChatHistoryDbPath;

        _ownedProcess = Process.Start(psi);
        await WaitUntilHealthyAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        _httpClient.Dispose();

        try
        {
            if (_ownedProcess is not null && !_ownedProcess.HasExited)
            {
                _ownedProcess.Kill(entireProcessTree: true);
                _ownedProcess.WaitForExit(1500);
            }
        }
        catch
        {
            // Best effort shutdown only.
        }
        finally
        {
            _ownedProcess?.Dispose();
            _ownedProcess = null;
        }

        return ValueTask.CompletedTask;
    }

    private async Task<bool> IsHealthyAsync(CancellationToken cancellationToken)
    {
        var healthUrl = BuildHealthUrl();
        try
        {
            using var response = await _httpClient.GetAsync(healthUrl, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private async Task WaitUntilHealthyAsync(CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        while ((DateTime.UtcNow - started) < TimeSpan.FromSeconds(20))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await IsHealthyAsync(cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            await Task.Delay(500, cancellationToken).ConfigureAwait(false);
        }
    }

    private (string host, int port) BuildEndpoint()
    {
        var normalized = _settings.PythonServiceUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return ("127.0.0.1", 8765);
        }

        return (string.IsNullOrWhiteSpace(uri.Host) ? "127.0.0.1" : uri.Host, uri.Port > 0 ? uri.Port : 8765);
    }

    private string BuildHealthUrl()
    {
        var baseUrl = _settings.PythonServiceUrl.Trim().TrimEnd('/');
        return $"{baseUrl}/health";
    }

    private static string BuildArguments(string servePath, string host, int port, string? configPath)
    {
        var args = $"\"{servePath}\" --host {host} --port {port}";
        var trimmedConfig = configPath?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedConfig))
        {
            args += $" --config \"{trimmedConfig}\"";
        }

        return args;
    }

    private static string? ResolvePythonServiceRoot()
    {
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "python_service")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "python_service")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "python_service")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "python_service")),
        };

        return candidates.FirstOrDefault(path =>
            Directory.Exists(path) && File.Exists(Path.Combine(path, "serve.py")));
    }
}
