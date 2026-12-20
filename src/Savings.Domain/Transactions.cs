namespace Savings.Domain;

public enum OrderSide { Buy, Sell }

/// <summary>
/// Every money movement is stored as a row that is never updated: the account's history.
/// <see cref="IdempotencyKey"/> is unique per account, so a retried request can't create a second row.
/// <see cref="RequestFingerprint"/> is the original request, so a reused key with a different body is detected.
/// </summary>
public abstract class LedgerEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid AccountId { get; init; }
    public required string IdempotencyKey { get; init; }
    public required string RequestFingerprint { get; init; }
    public required DateTime CreatedAtUtc { get; init; }
}

public sealed class Deposit : LedgerEntry
{
    public required decimal Amount { get; init; }
}

public sealed class Order : LedgerEntry
{
    public required string FundCode { get; init; }
    public required OrderSide Side { get; init; }
    public required decimal Units { get; init; }
    public required decimal UnitPrice { get; init; }

    /// <summary>Cash paid for a buy, or received for a sell.</summary>
    public required decimal CashAmount { get; init; }
}
