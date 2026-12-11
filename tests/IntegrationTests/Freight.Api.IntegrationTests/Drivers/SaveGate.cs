using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Freight.Api.IntegrationTests.Drivers;

/// <summary>
/// Test-only interceptor for deterministic interleaving of concurrent requests. Armed with <see cref="HoldNext"/>, it stops
/// the first matching <c>SaveChanges</c>, after the request has read everything it decides on and before anything is written
/// (no transaction is open yet), until the test releases it. The test can then run a rival request to completion in between.
/// Unarmed, it does nothing.
/// </summary>
public sealed class SaveGate : SaveChangesInterceptor
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private SaveHold? _armed;

    public SaveHold HoldNext(Func<DbContext, bool> match)
    {
        var hold = new SaveHold(match);
        Assert.Null(Interlocked.CompareExchange(ref _armed, hold, null));
        return hold;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var hold = Volatile.Read(ref _armed);
        if (hold is not null && eventData.Context is { } context && hold.Matches(context) && Interlocked.CompareExchange(ref _armed, null, hold) == hold)
        {
            hold.MarkReached();
            await hold.WaitForReleaseAsync(Timeout, cancellationToken);
        }

        return result;
    }

    public sealed class SaveHold(Func<DbContext, bool> match)
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Completes when the held request is about to commit.</summary>
        public Task Reached => _reached.Task.WaitAsync(Timeout);

        public void Release() => _release.TrySetResult();

        internal bool Matches(DbContext context) => match(context);

        internal void MarkReached() => _reached.TrySetResult();

        internal Task WaitForReleaseAsync(TimeSpan timeout, CancellationToken cancellationToken) => _release.Task.WaitAsync(timeout, cancellationToken);
    }
}
