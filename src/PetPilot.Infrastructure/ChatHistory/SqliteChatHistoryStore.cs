using System.Globalization;
using Microsoft.Data.Sqlite;
using PetPilot.Application.ChatHistory;

namespace PetPilot.Infrastructure.ChatHistory;

public sealed class SqliteChatHistoryStore : IChatHistoryStore
{
    private readonly string _dbPath;
    private readonly string _connectionString;

    public SqliteChatHistoryStore(string dbPath)
    {
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            throw new ArgumentException("Chat history db path cannot be empty.", nameof(dbPath));
        }

        _dbPath = Path.GetFullPath(dbPath);
        var directory = Path.GetDirectoryName(_dbPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        }.ToString();

        EnsureSchema();
    }

    public async ValueTask<IReadOnlyList<ChatHistoryMessage>> LoadTimelineAsync(
        string clientId,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeClientId(clientId);
        if (string.IsNullOrEmpty(normalized))
        {
            return Array.Empty<ChatHistoryMessage>();
        }

        var result = new List<ChatHistoryMessage>();
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                id,
                client_id,
                role,
                content,
                created_at,
                request_id,
                action,
                tool,
                arguments_json,
                error_code,
                error_message
            FROM chat_messages
            WHERE client_id = $client_id
            ORDER BY created_at ASC, id ASC
            """;
        command.Parameters.AddWithValue("$client_id", normalized);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(ReadMessage(reader));
        }

        return result;
    }

    public async ValueTask<IReadOnlyList<ChatHistoryMessage>> LoadRecentAsync(
        string clientId,
        int take,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeClientId(clientId);
        if (string.IsNullOrEmpty(normalized))
        {
            return Array.Empty<ChatHistoryMessage>();
        }

        var safeTake = Math.Clamp(take, 1, 200);
        var temp = new List<ChatHistoryMessage>();
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                id,
                client_id,
                role,
                content,
                created_at,
                request_id,
                action,
                tool,
                arguments_json,
                error_code,
                error_message
            FROM chat_messages
            WHERE client_id = $client_id
            ORDER BY created_at DESC, id DESC
            LIMIT $take
            """;
        command.Parameters.AddWithValue("$client_id", normalized);
        command.Parameters.AddWithValue("$take", safeTake);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            temp.Add(ReadMessage(reader));
        }

        temp.Reverse();
        return temp;
    }

    public async ValueTask AppendAsync(
        ChatHistoryWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var clientId = NormalizeClientId(request.ClientId);
        if (string.IsNullOrEmpty(clientId))
        {
            return;
        }

        var role = NormalizeRole(request.Role);
        var content = (request.Content ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(content))
        {
            return;
        }

        var createdAt = (request.CreatedAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var requestId = NullIfEmpty(request.RequestId);
        var action = NullIfEmpty(request.Action);
        var tool = NullIfEmpty(request.Tool);
        var argumentsJson = NullIfEmpty(request.ArgumentsJson);
        var errorCode = NullIfEmpty(request.ErrorCode);
        var errorMessage = NullIfEmpty(request.ErrorMessage);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO chat_messages(
                client_id,
                role,
                content,
                created_at,
                request_id,
                action,
                tool,
                arguments_json,
                error_code,
                error_message
            )
            VALUES(
                $client_id,
                $role,
                $content,
                $created_at,
                $request_id,
                $action,
                $tool,
                $arguments_json,
                $error_code,
                $error_message
            )
            """;
        command.Parameters.AddWithValue("$client_id", clientId);
        command.Parameters.AddWithValue("$role", role);
        command.Parameters.AddWithValue("$content", content);
        command.Parameters.AddWithValue("$created_at", createdAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$request_id", (object?)requestId ?? DBNull.Value);
        command.Parameters.AddWithValue("$action", (object?)action ?? DBNull.Value);
        command.Parameters.AddWithValue("$tool", (object?)tool ?? DBNull.Value);
        command.Parameters.AddWithValue("$arguments_json", (object?)argumentsJson ?? DBNull.Value);
        command.Parameters.AddWithValue("$error_code", (object?)errorCode ?? DBNull.Value);
        command.Parameters.AddWithValue("$error_message", (object?)errorMessage ?? DBNull.Value);
        _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> TryUpdateLastFailedAssistantAsync(
        string clientId,
        ChatHistoryAssistantUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalizedClientId = NormalizeClientId(clientId);
        if (string.IsNullOrEmpty(normalizedClientId))
        {
            return false;
        }

        var content = (request.Content ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(content))
        {
            return false;
        }

        var requestId = NullIfEmpty(request.RequestId);
        var action = NullIfEmpty(request.Action);
        var tool = NullIfEmpty(request.Tool);
        var argumentsJson = NullIfEmpty(request.ArgumentsJson);
        var errorCode = NullIfEmpty(request.ErrorCode);
        var errorMessage = NullIfEmpty(request.ErrorMessage);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            WITH target AS (
                SELECT id
                FROM chat_messages
                WHERE client_id = $client_id
                  AND role = 'assistant'
                  AND LOWER(COALESCE(action, '')) = 'error'
                ORDER BY created_at DESC, id DESC
                LIMIT 1
            )
            UPDATE chat_messages
            SET content = $content,
                request_id = $request_id,
                action = $action,
                tool = $tool,
                arguments_json = $arguments_json,
                error_code = $error_code,
                error_message = $error_message
            WHERE id IN (SELECT id FROM target)
            """;
        command.Parameters.AddWithValue("$client_id", normalizedClientId);
        command.Parameters.AddWithValue("$content", content);
        command.Parameters.AddWithValue("$request_id", (object?)requestId ?? DBNull.Value);
        command.Parameters.AddWithValue("$action", (object?)action ?? DBNull.Value);
        command.Parameters.AddWithValue("$tool", (object?)tool ?? DBNull.Value);
        command.Parameters.AddWithValue("$arguments_json", (object?)argumentsJson ?? DBNull.Value);
        command.Parameters.AddWithValue("$error_code", (object?)errorCode ?? DBNull.Value);
        command.Parameters.AddWithValue("$error_message", (object?)errorMessage ?? DBNull.Value);
        var affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return affected > 0;
    }

    private void EnsureSchema()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragmas = connection.CreateCommand();
        pragmas.CommandText =
            """
            PRAGMA journal_mode=WAL;
            PRAGMA busy_timeout=5000;
            PRAGMA foreign_keys=ON;
            """;
        _ = pragmas.ExecuteNonQuery();

        using var create = connection.CreateCommand();
        create.CommandText =
            """
            CREATE TABLE IF NOT EXISTS chat_messages (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                client_id TEXT NOT NULL,
                role TEXT NOT NULL,
                content TEXT NOT NULL,
                created_at TEXT NOT NULL,
                request_id TEXT,
                action TEXT,
                tool TEXT,
                arguments_json TEXT,
                error_code TEXT,
                error_message TEXT
            );

            CREATE INDEX IF NOT EXISTS idx_chat_messages_client_timeline
            ON chat_messages(client_id, created_at, id);

            CREATE INDEX IF NOT EXISTS idx_chat_messages_request_id
            ON chat_messages(request_id);
            """;
        _ = create.ExecuteNonQuery();
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var pragma = connection.CreateCommand();
        pragma.CommandText =
            """
            PRAGMA busy_timeout=5000;
            """;
        _ = await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    private static ChatHistoryMessage ReadMessage(SqliteDataReader reader)
    {
        var id = reader.GetInt64(0);
        var clientId = reader.GetString(1);
        var role = reader.GetString(2);
        var content = reader.GetString(3);
        var createdAtRaw = reader.GetString(4);
        var createdAt = DateTimeOffset.TryParse(
            createdAtRaw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? parsed
            : DateTimeOffset.UtcNow;

        return new ChatHistoryMessage(
            Id: id,
            ClientId: clientId,
            Role: role,
            Content: content,
            CreatedAtUtc: createdAt,
            RequestId: reader.IsDBNull(5) ? null : reader.GetString(5),
            Action: reader.IsDBNull(6) ? null : reader.GetString(6),
            Tool: reader.IsDBNull(7) ? null : reader.GetString(7),
            ArgumentsJson: reader.IsDBNull(8) ? null : reader.GetString(8),
            ErrorCode: reader.IsDBNull(9) ? null : reader.GetString(9),
            ErrorMessage: reader.IsDBNull(10) ? null : reader.GetString(10));
    }

    private static string NormalizeRole(string role)
    {
        var trimmed = (role ?? string.Empty).Trim().ToLowerInvariant();
        return trimmed == ChatHistoryRoles.User ? ChatHistoryRoles.User : ChatHistoryRoles.Assistant;
    }

    private static string NormalizeClientId(string clientId)
    {
        return (clientId ?? string.Empty).Trim();
    }

    private static string? NullIfEmpty(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
