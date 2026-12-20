using Savings.Domain;

namespace Savings.UnitTests;

/// <summary>The business rules, tested without a database or HTTP: fast, and no setup.</summary>
public class AccountTests
{
    private static readonly Fund World = new() { Code = "WORLD", Name = "World", UnitPrice = 125.40m };

    private static Account NewAccount(decimal cash = 0)
    {
        var account = new Account(Guid.NewGuid(), "Somchai", new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc));
        if (cash > 0) account.Deposit(cash);
        return account;
    }

    private static string ErrorCode(Action act) => Assert.Throws<DomainException>(act).Code;

    [Fact]
    public void New_account_is_empty()
    {
        var account = NewAccount();
        Assert.Equal(0m, account.Cash);
        Assert.Empty(account.Holdings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Owner_name_is_required(string? name) =>
        Assert.Equal("owner_name_invalid", ErrorCode(() => new Account(Guid.NewGuid(), name!, DateTime.UtcNow)));

    [Fact]
    public void Deposit_adds_to_cash()
    {
        var account = NewAccount();
        account.Deposit(100.10m);
        account.Deposit(0.20m);
        Assert.Equal(100.30m, account.Cash);
    }

    [Theory]
    [InlineData("0", "amount_not_positive")]
    [InlineData("-5", "amount_not_positive")]
    [InlineData("10.001", "amount_too_precise")]
    public void Deposit_rejects_bad_amounts(string amount, string code)
    {
        var account = NewAccount();
        Assert.Equal(code, ErrorCode(() => account.Deposit(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture))));
        Assert.Equal(0m, account.Cash);
    }

    [Fact]
    public void Every_change_increments_the_version()
    {
        var account = NewAccount();
        account.Deposit(1000m);
        account.Buy(World, 100m);
        account.Sell(World, 0.5m);
        Assert.Equal(3, account.Version);
    }

    [Fact]
    public void Buy_rounds_units_down_and_never_takes_more_than_the_amount()
    {
        var account = NewAccount(cash: 1000m);

        var trade = account.Buy(World, 100m);

        // 100 / 125.40 = 0.79744... -> 0.7974 units, worth 99.99396 -> 100.00 rounded up to the cent.
        Assert.Equal(0.7974m, trade.Units);
        Assert.Equal(100.00m, trade.CashAmount);
        Assert.Equal(900.00m, account.Cash);
        Assert.Equal(0.7974m, Assert.Single(account.Holdings).Units);
    }

    [Fact]
    public void Buy_needs_enough_cash()
    {
        var account = NewAccount(cash: 50m);
        Assert.Equal("insufficient_cash", ErrorCode(() => account.Buy(World, 50.01m)));
        Assert.Equal(50m, account.Cash);
        Assert.Empty(account.Holdings);
    }

    [Fact]
    public void Buy_too_small_for_one_ten_thousandth_unit_is_rejected()
    {
        var account = NewAccount(cash: 10m);
        Assert.Equal("amount_too_small", ErrorCode(() => account.Buy(World, 0.01m)));
    }

    [Fact]
    public void Two_buys_of_the_same_fund_share_one_holding()
    {
        var account = NewAccount(cash: 1000m);
        account.Buy(World, 125.40m);
        account.Buy(World, 125.40m);
        Assert.Equal(2m, Assert.Single(account.Holdings).Units);
    }

    [Fact]
    public void Sell_rounds_cash_down_to_the_cent()
    {
        var account = NewAccount(cash: 1000m);
        account.Buy(World, 250.80m); // exactly 2 units

        var trade = account.Sell(World, 0.3333m);

        // 0.3333 * 125.40 = 41.79582 -> 41.79
        Assert.Equal(41.79m, trade.CashAmount);
        Assert.Equal(1.6667m, Assert.Single(account.Holdings).Units);
    }

    [Fact]
    public void Selling_everything_removes_the_holding()
    {
        var account = NewAccount(cash: 1000m);
        account.Buy(World, 250.80m);
        account.Sell(World, 2m);
        Assert.Empty(account.Holdings);
        Assert.Equal(1000m, account.Cash);
    }

    [Theory]
    [InlineData("2.0001", "insufficient_units")]
    [InlineData("0", "units_not_positive")]
    [InlineData("0.00001", "units_too_precise")]
    public void Sell_rejects_bad_units(string units, string code)
    {
        var account = NewAccount(cash: 1000m);
        account.Buy(World, 250.80m);
        Assert.Equal(code, ErrorCode(() => account.Sell(World, decimal.Parse(units, System.Globalization.CultureInfo.InvariantCulture))));
        Assert.Equal(2m, Assert.Single(account.Holdings).Units);
    }

    [Fact]
    public void Selling_a_fund_you_do_not_hold_is_rejected()
    {
        var account = NewAccount(cash: 1000m);
        Assert.Equal("insufficient_units", ErrorCode(() => account.Sell(World, 1m)));
    }
}
