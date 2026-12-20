namespace Savings.Domain;

/// <summary>How many units of one fund an account owns. Only <see cref="Account"/> changes it.</summary>
public sealed class Holding
{
    private Holding() { } // for EF Core

    internal Holding(Guid accountId, string fundCode)
    {
        AccountId = accountId;
        FundCode = fundCode;
    }

    public Guid AccountId { get; private set; }
    public string FundCode { get; private set; } = "";
    public decimal Units { get; internal set; }
}
