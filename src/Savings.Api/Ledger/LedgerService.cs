using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Savings.Api.Data;
using Savings.Domain;

namespace Savings.Api.Ledger;

public enum Outcome { Created, Replayed, KeyReusedWithDifferentRequest, AccountNotFound }

public sealed record CommandResult<T>(Outcome Outcome, T? Entry = null) where T : LedgerEntry;

/// <summary>
/// Deposits and orders: every request that moves money. Each one is idempotent: the client sends an
/// Idempotency-Key header, and retrying the same request returns the first result instead of moving money twice.
/// </summary>
public sealed class LedgerService(SavingsDbContext db, TimeProvider clock, ILogger<LedgerService> logger)
{
    private const int MaxAttempts = 3;

    public Task<CommandResult<Deposit>> DepositAsync(Guid accountId, string key, decimal amount, CancellationToken ct) =>
        RunAsync(db.Deposits, accountId, key, $"deposit|{Format(amount)}", (account, now) =>
        {
            account.Deposit(amount);
            return new Deposit
            {
                AccountId = accountId,
                IdempotencyKey = key,
                RequestFingerprint = $"deposit|{Format(amount)}",
                CreatedAtUtc = now,
                Amount = amount,
            };
        }, ct);

    /// <summary>Buy by cash amount, or sell by units.</summary>
    public async Task<CommandResult<Order>> PlaceOrderAsync(
        Guid accountId, string key, string fundCode, OrderSide side, decimal quantity, CancellationToken ct)
    {
        var fund = await db.Funds.AsNoTracking().SingleOrDefaultAsync(f => f.Code == fundCode, ct)
            ?? throw DomainException.Invalid("unknown_fund", $"Fund '{fundCode}' does not exist.");

        var fingerprint = $"order|{side}|{fundCode}|{Format(quantity)}";
        var result = await RunAsync(db.Orders, accountId, key, fingerprint, (account, now) =>
        {
            var trade = side == OrderSide.Buy ? account.Buy(fund, quantity) : account.Sell(fund, quantity);
            return new Order
            {
                AccountId = accountId,
                IdempotencyKey = key,
                RequestFingerprint = fingerprint,
                CreatedAtUtc = now,
                FundCode = fund.Code,
                Side = side,
                Units = trade.Units,
                UnitPrice = trade.UnitPrice,
                CashAmount = trade.CashAmount,
            };
        }, ct);

        if (result.Outcome == Outcome.Created)
            logger.LogInformation("Order {OrderId}: {Side} {Units} units of {Fund} for account {AccountId}",
                result.Entry!.Id, side, result.Entry.Units, fund.Code, accountId);
        return result;
    }

    /// <summary>
    /// The shared idempotent flow:
    /// 1. The key was seen before: same request, return the stored result. Different request: conflict.
    /// 2. Otherwise load the account, apply the domain rule, add the ledger row, save once.
    ///    The account change and the ledger row are one SaveChanges, so one transaction: both or neither.
    /// 3. Two requests can race past step 1:
    ///    - same key: the unique index rejects the second INSERT (DbUpdateException); go round and replay the winner.
    ///    - different keys, same account: the Version check rejects the second UPDATE
    ///      (DbUpdateConcurrencyException); go round, reload the fresh balance, apply again.
    /// After <see cref="MaxAttempts"/> the exception reaches ProblemExceptionHandler: 409 "concurrent_update".
    /// The client can safely retry with the same key. Optimistic concurrency suits accounts that are rarely
    /// written at the same moment; a very busy row would need a lock or a queue instead.
    /// </summary>
    private async Task<CommandResult<T>> RunAsync<T>(
        DbSet<T> entries, Guid accountId, string key, string fingerprint,
        Func<Account, DateTime, T> apply, CancellationToken ct) where T : LedgerEntry
    {
        for (var attempt = 1; ; attempt++)
        {
            var existing = await entries.AsNoTracking()
                .SingleOrDefaultAsync(e => e.AccountId == accountId && e.IdempotencyKey == key, ct);
            if (existing is not null)
                return existing.RequestFingerprint == fingerprint
                    ? new(Outcome.Replayed, existing)
                    : new(Outcome.KeyReusedWithDifferentRequest);

            var account = await db.Accounts.Include(a => a.Holdings).SingleOrDefaultAsync(a => a.Id == accountId, ct);
            if (account is null)
                return new(Outcome.AccountNotFound);

            var entry = apply(account, clock.GetUtcNow().UtcDateTime);
            entries.Add(entry);

            try
            {
                await db.SaveChangesAsync(ct);
                return new(Outcome.Created, entry);
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts)
            {
                // Covers DbUpdateConcurrencyException too: it derives from DbUpdateException.
                logger.LogWarning(ex, "Save failed on attempt {Attempt} for account {AccountId}, retrying", attempt, accountId);
                db.ChangeTracker.Clear();

                // Wait a short, random time (jitter), so the requests that just collided don't collide again.
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(5, 25) * attempt), ct);
            }
        }
    }

    /// <summary>"G29" drops trailing zeros, so 10, 10.0 and 10.00 give the same fingerprint.</summary>
    private static string Format(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
}
