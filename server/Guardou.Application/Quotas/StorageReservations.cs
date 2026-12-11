using Guardou.Application.Spaces;

namespace Guardou.Application.Quotas;

internal sealed class StorageReservations(IStorageQuotaStore quotas, StorageQuotaLocks locks, ISpaceStore spaces)
{
    public async Task<T> ReserveAsync<T>(string ownerId, long bytes, Func<Task<T>> work, CancellationToken cancellationToken)
    {
        string accountId = (await spaces.FindAsync(ownerId, cancellationToken))?.OwnerId ?? ownerId;
        SemaphoreSlim ownerLock = locks.For(accountId);
        await ownerLock.WaitAsync(cancellationToken);
        try
        {
            if (!(await quotas.FindAsync(accountId, cancellationToken)).Permits(bytes))
            {
                throw new QuotaExceededException();
            }

            return await work();
        }
        finally
        {
            ownerLock.Release();
        }
    }
}
