namespace Savings.Domain;

/// <summary>
/// Money is always <see cref="decimal"/>, never double: 0.1 + 0.2 must be exactly 0.3.
/// Cash has 2 decimals (cents). Fund units have 4 decimals.
/// </summary>
public static class Money
{
    public const int CashDecimals = 2;
    public const int UnitDecimals = 4;

    public static void EnsurePositive(decimal value, int maxDecimals, string field)
    {
        if (value <= 0)
            throw DomainException.Invalid($"{field}_not_positive", $"{field} must be greater than 0.");
        if (decimal.Round(value, maxDecimals) != value)
            throw DomainException.Invalid($"{field}_too_precise", $"{field} has at most {maxDecimals} decimals.");
    }

    /// <summary>Round down to <paramref name="decimals"/>: never give away a fraction we don't have.</summary>
    public static decimal Floor(decimal value, int decimals) =>
        decimal.Round(value, decimals, MidpointRounding.ToZero);

    /// <summary>Round up to <paramref name="decimals"/>.</summary>
    public static decimal Ceiling(decimal value, int decimals) =>
        decimal.Round(value, decimals, MidpointRounding.ToPositiveInfinity);
}
