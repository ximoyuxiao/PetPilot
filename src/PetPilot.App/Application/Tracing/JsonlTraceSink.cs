using System.IO;
using System.Text;
using System.Text.Json;

namespace PetPilot.App.Application.Tracing;

public sealed class JsonlTraceSink : ITraceSink
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _baseDirectory;
    private readonly int _rotateMb;
    private readonly bool _enabled;

    public JsonlTraceSink(string? baseDirectory = null, int rotateMb = 10, bool enabled = true)
    {
        _baseDirectory = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PetPilot", "logs", "traces")
            : baseDirectory;
        _rotateMb = Math.Clamp(rotateMb, 1, 256);
        _enabled = enabled;
    }

    public async Task WriteAsync(TraceEvent traceEvent, CancellationToken cancellationToken = default)
    {
        if (!_enabled)
        {
            return;
        }

        Directory.CreateDirectory(_baseDirectory);
        var path = Path.Combine(_baseDirectory, $"trace-{DateTime.UtcNow:yyyyMMdd}.jsonl");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            RotateIfNeeded(path);

            var json = JsonSerializer.Serialize(traceEvent, JsonOptions);
            await File.AppendAllTextAsync(path, json + Environment.NewLine, Encoding.UTF8, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void RotateIfNeeded(string filePath)
    {
        if (!File.Exists(filePath))
        {
            return;
        }

        var fileInfo = new FileInfo(filePath);
        var maxBytes = _rotateMb * 1024L * 1024L;
        if (fileInfo.Length < maxBytes)
        {
            return;
        }

        var rotatedPath = Path.Combine(
            fileInfo.DirectoryName ?? _baseDirectory,
            $"{Path.GetFileNameWithoutExtension(fileInfo.Name)}-{DateTime.UtcNow:HHmmss}.jsonl");
        File.Move(filePath, rotatedPath, overwrite: true);
    }
}

