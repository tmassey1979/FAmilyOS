using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using FamilyOS.Application.Interfaces;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FamilyOS.Api.Middleware;

/// <summary>
/// Makes replayable PUT/DELETE requests exactly-once within the database transaction.
/// Authorization runs before this middleware, so every replay is authenticated and authorized again.
/// </summary>
public sealed class OfflineIdempotencyMiddleware
{
    private const string HeaderName = "Idempotency-Key";
    private const int MaxRequestBytes = 1024 * 1024;
    private const int MaxResponseBytes = 1024 * 1024;
    private readonly RequestDelegate _next;

    public OfflineIdempotencyMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(
        HttpContext context,
        FamilyOsDbContext db,
        ICurrentUserService currentUser)
    {
        if (!IsReplayableMutation(context.Request) || !context.Request.Headers.TryGetValue(HeaderName, out var header))
        {
            await _next(context);
            return;
        }

        var key = header.ToString();
        if (!IsValidKey(key))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { detail = "A valid Idempotency-Key header is required." });
            return;
        }

        await currentUser.EnsureLoadedAsync(context.RequestAborted);
        if (!currentUser.UserId.HasValue)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        context.Request.EnableBuffering();
        await using var requestBuffer = new MemoryStream();
        var readBuffer = new byte[81920];
        while (true)
        {
            var read = await context.Request.Body.ReadAsync(readBuffer.AsMemory(), context.RequestAborted);
            if (read == 0)
                break;
            if (requestBuffer.Length + read > MaxRequestBytes)
            {
                context.Request.Body.Position = 0;
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }
            await requestBuffer.WriteAsync(readBuffer.AsMemory(0, read), context.RequestAborted);
        }

        var requestBytes = requestBuffer.ToArray();
        context.Request.Body.Position = 0;
        var requestPath = context.Request.Path.ToString() + context.Request.QueryString.ToString();
        if (requestPath.Length > 1024)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var requestHash = SHA256.HashData(Encoding.UTF8.GetBytes(
            context.Request.Method + "\n" + requestPath + "\n").Concat(requestBytes).ToArray());

        var userId = currentUser.UserId.Value;
        var familyId = currentUser.FamilyId ?? Guid.Empty;
        var memberId = currentUser.MemberId ?? Guid.Empty;
        await using var transaction = await db.Database.BeginTransactionAsync(context.RequestAborted);
        var connection = db.Database.GetDbConnection();
        var dbTransaction = transaction.GetDbTransaction();

        var recordId = await TryCreateRecordAsync(
            connection, dbTransaction, userId, familyId, memberId,
            context.Request.Method, requestPath, key, requestHash, context.RequestAborted);

        if (recordId is null)
        {
            var existing = await ReadRecordAsync(
                connection, dbTransaction, userId, familyId, memberId,
                context.Request.Method, requestPath, key, context.RequestAborted);
            await transaction.RollbackAsync(context.RequestAborted);

            if (existing is null)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            if (!CryptographicOperations.FixedTimeEquals(existing.Value.RequestHash, requestHash))
            {
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                await context.Response.WriteAsJsonAsync(new
                {
                    detail = "This Idempotency-Key was already used with a different request."
                });
                return;
            }

            context.Response.StatusCode = existing.Value.StatusCode;
            if (!string.IsNullOrWhiteSpace(existing.Value.ContentType))
                context.Response.ContentType = existing.Value.ContentType;
            context.Response.Headers["Idempotency-Replayed"] = "true";
            if (existing.Value.Body.Length > 0)
                await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(existing.Value.Body), context.RequestAborted);
            return;
        }

        var originalResponseBody = context.Response.Body;
        await using var responseBuffer = new MemoryStream();
        context.Response.Body = responseBuffer;
        try
        {
            await _next(context);
            var responseBytes = responseBuffer.ToArray();
            if (context.Response.StatusCode >= StatusCodes.Status500InternalServerError
                || responseBytes.Length > MaxResponseBytes)
            {
                await transaction.RollbackAsync(context.RequestAborted);
                context.Response.Body = originalResponseBody;
                if (responseBytes.Length > MaxResponseBytes)
                {
                    context.Response.Clear();
                    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                    await context.Response.WriteAsJsonAsync(new { detail = "The mutation response exceeded the idempotency storage limit." });
                }
                else
                {
                    await originalResponseBody.WriteAsync(responseBytes, context.RequestAborted);
                }
                return;
            }

            var responseText = Encoding.UTF8.GetString(responseBytes);
            await CompleteRecordAsync(
                connection, dbTransaction, recordId.Value,
                context.Response.StatusCode, context.Response.ContentType ?? string.Empty,
                responseText, context.RequestAborted);

            await transaction.CommitAsync(context.RequestAborted);
            context.Response.Body = originalResponseBody;
            await originalResponseBody.WriteAsync(responseBytes, context.RequestAborted);
        }
        catch
        {
            context.Response.Body = originalResponseBody;
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            context.Response.Body = originalResponseBody;
        }
    }

    private static bool IsReplayableMutation(HttpRequest request)
    {
        var isPut = HttpMethods.IsPut(request.Method);
        var isDelete = HttpMethods.IsDelete(request.Method);
        if (!isPut && !isDelete)
            return false;

        var segments = (request.Path.Value ?? string.Empty)
            .Trim('/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !string.Equals(segments[0], "api", StringComparison.Ordinal))
            return false;

        if (segments.Length == 2 && segments[1] == "family")
            return isPut;

        if (segments.Length == 3 && segments[1] == "me"
            && segments[2] is "profile" or "quiet-hours")
            return isPut;

        if (segments.Length == 3 && segments[1] == "tasks"
            && Guid.TryParse(segments[2], out _))
            return isPut || isDelete;

        if (segments.Length == 4 && segments[1] == "tasks"
            && Guid.TryParse(segments[2], out _) && segments[3] == "planned-times")
            return isPut;

        if (segments.Length == 3 && segments[1] == "requests"
            && Guid.TryParse(segments[2], out _))
            return isPut;

        return segments.Length == 5 && isPut
            && segments[1] == "family" && segments[2] == "members"
            && Guid.TryParse(segments[3], out _) && segments[4] == "role";
    }

    private static bool IsValidKey(string key) =>
        key.Length is > 0 and <= 128
        && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':');

    private static async Task<Guid?> TryCreateRecordAsync(
        DbConnection connection, DbTransaction transaction,
        Guid userId, Guid familyId, Guid memberId, string method, string path,
        string key, byte[] requestHash, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO familyos."OfflineIdempotencyRecords"
                ("Id", "UserId", "FamilyId", "MemberId", "HttpMethod", "RequestPath",
                 "IdempotencyKey", "RequestHash", "ResponseStatusCode", "ResponseContentType",
                 "ResponseBody", "CreatedAtUtc")
            VALUES
                (@id, @userId, @familyId, @memberId, @method, @path,
                 @key, @requestHash, 0, '', '', NOW())
            ON CONFLICT ("UserId", "FamilyId", "MemberId", "HttpMethod", "RequestPath", "IdempotencyKey")
            DO NOTHING
            RETURNING "Id";
            """;
        AddParameter(command, "@id", Guid.NewGuid());
        AddParameter(command, "@userId", userId);
        AddParameter(command, "@familyId", familyId);
        AddParameter(command, "@memberId", memberId);
        AddParameter(command, "@method", method.ToUpperInvariant());
        AddParameter(command, "@path", path);
        AddParameter(command, "@key", key);
        AddParameter(command, "@requestHash", requestHash);
        var result = await command.ExecuteScalarAsync(ct);
        return result is Guid id ? id : null;
    }

    private static async Task<(byte[] RequestHash, int StatusCode, string ContentType, string Body)?> ReadRecordAsync(
        DbConnection connection, DbTransaction transaction,
        Guid userId, Guid familyId, Guid memberId, string method, string path, string key, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT "RequestHash", "ResponseStatusCode", "ResponseContentType", "ResponseBody"
            FROM familyos."OfflineIdempotencyRecords"
            WHERE "UserId" = @userId AND "FamilyId" = @familyId AND "MemberId" = @memberId
              AND "HttpMethod" = @method AND "RequestPath" = @path AND "IdempotencyKey" = @key;
            """;
        AddParameter(command, "@userId", userId);
        AddParameter(command, "@familyId", familyId);
        AddParameter(command, "@memberId", memberId);
        AddParameter(command, "@method", method.ToUpperInvariant());
        AddParameter(command, "@path", path);
        AddParameter(command, "@key", key);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return ((byte[])reader.GetValue(0), reader.GetInt32(1), reader.GetString(2), reader.GetString(3));
    }

    private static async Task CompleteRecordAsync(
        DbConnection connection, DbTransaction transaction, Guid id,
        int statusCode, string contentType, string body, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE familyos."OfflineIdempotencyRecords"
            SET "ResponseStatusCode" = @status, "ResponseContentType" = @contentType,
                "ResponseBody" = @body
            WHERE "Id" = @id;
            """;
        AddParameter(command, "@status", statusCode);
        AddParameter(command, "@contentType", contentType);
        AddParameter(command, "@body", body);
        AddParameter(command, "@id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
