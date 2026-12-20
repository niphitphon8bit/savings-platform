namespace Savings.Domain;

public enum ErrorKind
{
    /// <summary>The request itself is wrong, for example a negative amount. The API answers 400.</summary>
    Invalid,

    /// <summary>The request is well formed but breaks a business rule, for example not enough cash. The API answers 422.</summary>
    RuleViolation,
}

/// <summary>A rule of the domain was broken. <see cref="Code"/> is stable, so clients can act on it.</summary>
public sealed class DomainException(ErrorKind kind, string code, string message) : Exception(message)
{
    public ErrorKind Kind { get; } = kind;
    public string Code { get; } = code;

    public static DomainException Invalid(string code, string message) => new(ErrorKind.Invalid, code, message);
    public static DomainException Rule(string code, string message) => new(ErrorKind.RuleViolation, code, message);
}
