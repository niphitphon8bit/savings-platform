namespace Savings.Domain;

/// <summary>An index fund that customers buy units of, for example "WORLD" at 125.40 per unit.</summary>
public sealed class Fund
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required decimal UnitPrice { get; set; }
}
