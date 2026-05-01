using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace PetPilot.App.Plugins;

public sealed class PluginProcess : IPluginProcess
{
    private Process? _process;

    public PluginProcess(PluginManifest manifest)
    {
        Manifest = manifest;
    }

    public PluginManifest Manifest { get; }

    public bool IsRunning => _process is { HasExited: false };

    public async Task<bool> StartAsync(CancellationToken cancellationToken = default)
    {
        if (IsRunning)
        {
            return true;
        }

        var entryPath = Path.IsPathRooted(Manifest.Entry)
            ? Manifest.Entry
            : Path.GetFullPath(Path.Combine(Manifest.RootDirectory, Manifest.Entry));

        if (!File.Exists(entryPath))
        {
            return false;
        }

        var info = new ProcessStartInfo
        {
            FileName = entryPath,
            WorkingDirectory = Manifest.RootDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        _process = new Process
        {
            StartInfo = info,
            EnableRaisingEvents = true,
        };
        _process.Start();

        // Best-effort initialize ping.
        var init = await RequestAsync("petpilot.initialize", new { manifest = Manifest.Id }, cancellationToken);
        return init is not null;
    }

    public async Task<string?> RequestAsync(string method, object? @params, CancellationToken cancellationToken = default)
    {
        if (!IsRunning || _process?.StandardInput is null || _process.StandardOutput is null)
        {
            return null;
        }

        var envelope = new
        {
            jsonrpc = "2.0",
            id = Guid.NewGuid().ToString("N"),
            method,
            @params,
        };

        var payload = JsonSerializer.Serialize(envelope);
        await _process.StandardInput.WriteLineAsync(payload);
        await _process.StandardInput.FlushAsync();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(4));
        while (!timeoutCts.Token.IsCancellationRequested)
        {
            var readTask = _process.StandardOutput.ReadLineAsync();
            var completed = await Task.WhenAny(readTask, Task.Delay(Timeout.InfiniteTimeSpan, timeoutCts.Token));
            if (completed != readTask)
            {
                return null;
            }

            var line = await readTask;
            if (line is null)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            return line;
        }

        return null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_process is null)
        {
            return;
        }

        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore.
        }

        _process.Dispose();
        _process = null;
        await Task.CompletedTask;
    }
}
