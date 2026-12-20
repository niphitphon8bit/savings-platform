using Savings.Domain;

namespace Savings.Api.Endpoints;

// Requests and responses are separate from the domain types: the API contract can stay
// stable while the database model changes, and EF entities never leak into JSON.

public sealed record CreateAccountRequest(string? OwnerName);
public sealed record DepositRequest(decimal Amount);

/// <param name="Side">"buy" or "sell".</param>
/// <param name="Amount">For a buy: the cash to invest.</param>
/// <param name="Units">For a sell: the units to sell.</param>
public sealed record OrderRequest(string? Fund, string? Side, decimal? Amount, decimal? Units);

public sealed record FundResponse(string Code, string Name, decimal UnitPrice);
public sealed record HoldingResponse(string Fund, decimal Units, decimal UnitPrice, decimal Value);
public sealed record AccountResponse(
    Guid Id, string OwnerName, decimal Cash, IReadOnlyList<HoldingResponse> Holdings, decimal TotalValue);
public sealed record DepositResponse(Guid Id, decimal Amount, DateTime CreatedAtUtc);
public sealed record OrderResponse(
    Guid Id, string Fund, OrderSide Side, decimal Units, decimal UnitPrice, decimal CashAmount, DateTime CreatedAtUtc);

public static class Mapping
{
    public static DepositResponse ToResponse(this Deposit d) => new(d.Id, d.Amount, d.CreatedAtUtc);

    public static OrderResponse ToResponse(this Order o) =>
        new(o.Id, o.FundCode, o.Side, o.Units, o.UnitPrice, o.CashAmount, o.CreatedAtUtc);
}
