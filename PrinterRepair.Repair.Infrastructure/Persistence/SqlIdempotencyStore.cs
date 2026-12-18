using Microsoft.EntityFrameworkCore;
using PrinterRepair.BAH.Application.Abstractions;

namespace PrinterRepair.BAH.Infrastructure.Persistence;

internal sealed class SqlIdempotencyStore : IIdempotencyStore
{
    private readonly BahDbContext _dbContext;

    public SqlIdempotencyStore(BahDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<StoredIdempotentResponse?> FindAsync(
        Guid idempotencyKey,
        string requestPath,
        CancellationToken cancellationToken = default)
    {
        IdempotentRequestRecord? record = await _dbContext.IdempotentRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.IdempotencyKey == idempotencyKey && r.RequestPath == requestPath,
                cancellationToken);

        return record is null
            ? null
            : new StoredIdempotentResponse(
                record.RequestPayloadHash,
                record.ResponseStatusCode,
                record.ResponseBodyJson);
    }

    public async Task SaveAsync(
        Guid idempotencyKey,
        string requestPath,
        string payloadHash,
        int statusCode,
        string responseBodyJson,
        CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;

        await _dbContext.IdempotentRequests.AddAsync(
            new IdempotentRequestRecord
            {
                IdempotencyKey = idempotencyKey,
                RequestPath = requestPath,
                RequestPayloadHash = payloadHash,
                ResponseStatusCode = statusCode,
                ResponseBodyJson = responseBodyJson,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddHours(24)
            },
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
