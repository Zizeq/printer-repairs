namespace PrinterRepair.BAH.Application.Abstractions;

public sealed record StoredIdempotentResponse(
    string RequestPayloadHash,
    int StatusCode,
    string ResponseBodyJson);

public interface IIdempotencyStore
{
    Task<StoredIdempotentResponse?> FindAsync(
        Guid idempotencyKey,
        string requestPath,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        Guid idempotencyKey,
        string requestPath,
        string payloadHash,
        int statusCode,
        string responseBodyJson,
        CancellationToken cancellationToken = default);
}
