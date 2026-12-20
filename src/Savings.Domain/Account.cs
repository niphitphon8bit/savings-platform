namespace Savings.Domain;

/// <summary>
/// A customer's investment account: a cash balance and fund holdings.
/// Every change to the money goes through a method here, so the rules live in one place
/// and can be unit tested without a database.
/// </summary>
public sealed class Account
{
    public const int MaxOwnerNameLength = 100;

    private readonly List<Holding> _holdings = [];

    private Account() { } // for EF Core

    public Account(Guid id, string ownerName, DateTime createdAtUtc)
    {
        ownerName = ownerName?.Trim() ?? "";
        if (ownerName.Length is 0 or > MaxOwnerNameLength)
            throw DomainException.Invalid("owner_name_invalid", $"ownerName is required, at most {MaxOwnerNameLength} characters.");

        Id = id;
        OwnerName = ownerName;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public string OwnerName { get; private set; } = "";
    public DateTime CreatedAtUtc { get; private set; }
    public decimal Cash { get; private set; }
    public IReadOnlyCollection<Holding> Holdings => _holdings;

    /// <summary>
    /// Optimistic concurrency token. Every change increments it, and EF Core adds
    /// "WHERE Version = @old" to the UPDATE. If another request changed the account first,
    /// the update matches no row and EF throws DbUpdateConcurrencyException.
    /// </summary>
    public int Version { get; private set; }

    public void Deposit(decimal amount)
    {
        Money.EnsurePositive(amount, Money.CashDecimals, "amount");
        Cash += amount;
        Version++;
    }

    /// <summary>
    /// Invest <paramref name="amount"/> of cash in <paramref name="fund"/>.
    /// Units are rounded down to 4 decimals. The cash taken is the value of those units
    /// rounded up to the cent, which is never more than <paramref name="amount"/>.
    /// </summary>
    public Trade Buy(Fund fund, decimal amount)
    {
        Money.EnsurePositive(amount, Money.CashDecimals, "amount");
        if (amount > Cash)
            throw DomainException.Rule("insufficient_cash", $"Cash balance is {Cash}, the order needs {amount}.");

        var units = Money.Floor(amount / fund.UnitPrice, Money.UnitDecimals);
        if (units == 0)
            throw DomainException.Rule("amount_too_small", $"{amount} buys less than 0.0001 units of {fund.Code}.");

        var cost = Money.Ceiling(units * fund.UnitPrice, Money.CashDecimals);
        Cash -= cost;
        HoldingFor(fund.Code).Units += units;
        Version++;
        return new Trade(units, fund.UnitPrice, cost);
    }

    /// <summary>
    /// Sell <paramref name="units"/> of <paramref name="fund"/>. The cash received is rounded down to the cent.
    /// A holding that reaches 0 units is removed.
    /// </summary>
    public Trade Sell(Fund fund, decimal units)
    {
        Money.EnsurePositive(units, Money.UnitDecimals, "units");
        var holding = _holdings.SingleOrDefault(h => h.FundCode == fund.Code);
        var held = holding?.Units ?? 0;
        if (units > held)
            throw DomainException.Rule("insufficient_units", $"Account holds {held} units of {fund.Code}, the order sells {units}.");

        var proceeds = Money.Floor(units * fund.UnitPrice, Money.CashDecimals);
        holding!.Units -= units;
        if (holding.Units == 0)
            _holdings.Remove(holding);

        Cash += proceeds;
        Version++;
        return new Trade(units, fund.UnitPrice, proceeds);
    }

    private Holding HoldingFor(string fundCode)
    {
        var holding = _holdings.SingleOrDefault(h => h.FundCode == fundCode);
        if (holding is null)
        {
            holding = new Holding(Id, fundCode);
            _holdings.Add(holding);
        }
        return holding;
    }
}

/// <summary>The result of a buy or sell: units moved, the price used, and the cash that moved.</summary>
public readonly record struct Trade(decimal Units, decimal UnitPrice, decimal CashAmount);
