using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Savings.Api.Data;
using Savings.Api.Ledger;
using Savings.Domain;

namespace Savings.Api.Endpoints;

public static class AccountEndpoints
{
    public const string IdempotencyHeader = "Idempotency-Key";

    public static void MapSavingsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/funds", async (SavingsDbContext db, CancellationToken ct) =>
            await db.Funds.AsNoTracking()
                .OrderBy(f => f.Code)
                .Select(f => new FundResponse(f.Code, f.Name, f.UnitPrice))
                .ToListAsync(ct));

        var accounts = app.MapGroup("/accounts");

        accounts.MapPost("/", async (CreateAccountRequest body, SavingsDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var account = new Account(Guid.NewGuid(), body.OwnerName ?? "", clock.GetUtcNow().UtcDateTime);
            db.Accounts.Add(account);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/accounts/{account.Id}", await LoadAccountAsync(db, account.Id, ct));
        });

        accounts.MapGet("/{accountId:guid}", async (Guid accountId, SavingsDbContext db, CancellationToken ct) =>
            await LoadAccountAsync(db, accountId, ct) is { } account
                ? Results.Ok(account)
                : Results.Problem(statusCode: 404, title: "Account not found."));

        accounts.MapPost("/{accountId:guid}/deposits", async (
            Guid accountId,
            [FromHeader(Name = IdempotencyHeader)] string? key,
            DepositRequest body,
            LedgerService ledger,
            CancellationToken ct) =>
        {
            if (InvalidKey(key) is { } keyProblem) return keyProblem;

            var result = await ledger.DepositAsync(accountId, key!, body.Amount, ct);
            return ToHttp(result, $"/accounts/{accountId}/deposits", d => d.ToResponse());
        });

        accounts.MapPost("/{accountId:guid}/orders", async (
            Guid accountId,
            [FromHeader(Name = IdempotencyHeader)] string? key,
            OrderRequest body,
            LedgerService ledger,
            CancellationToken ct) =>
        {
            if (InvalidKey(key) is { } keyProblem) return keyProblem;

            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(body.Fund)) errors["fund"] = ["Required."];
            var side = body.Side?.ToLowerInvariant() switch
            {
                "buy" => OrderSide.Buy,
                "sell" => OrderSide.Sell,
                _ => (OrderSide?)null,
            };
            if (side is null) errors["side"] = ["Must be \"buy\" or \"sell\"."];
            if (side == OrderSide.Buy && (body.Amount is null || body.Units is not null))
                errors["amount"] = ["A buy needs \"amount\" (cash to invest) and no \"units\"."];
            if (side == OrderSide.Sell && (body.Units is null || body.Amount is not null))
                errors["units"] = ["A sell needs \"units\" and no \"amount\"."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var quantity = side == OrderSide.Buy ? body.Amount!.Value : body.Units!.Value;
            var result = await ledger.PlaceOrderAsync(accountId, key!, body.Fund!.ToUpperInvariant(), side!.Value, quantity, ct);
            return ToHttp(result, $"/accounts/{accountId}/orders", o => o.ToResponse());
        });

        accounts.MapGet("/{accountId:guid}/orders", async (Guid accountId, SavingsDbContext db, CancellationToken ct) =>
        {
            if (!await db.Accounts.AnyAsync(a => a.Id == accountId, ct))
                return Results.Problem(statusCode: 404, title: "Account not found.");

            var orders = await db.Orders.AsNoTracking()
                .Where(o => o.AccountId == accountId)
                .OrderByDescending(o => o.CreatedAtUtc)
                .ToListAsync(ct);
            return Results.Ok(orders.Select(o => o.ToResponse()));
        });
    }

    private static IResult? InvalidKey(string? key) =>
        string.IsNullOrWhiteSpace(key) || key.Length > 100
            ? Results.ValidationProblem(new Dictionary<string, string[]>
                { [IdempotencyHeader] = ["Header required, at most 100 characters."] })
            : null;

    private static IResult ToHttp<T, TResponse>(CommandResult<T> result, string location, Func<T, TResponse> map)
        where T : LedgerEntry => result.Outcome switch
    {
        Outcome.Created => Results.Created($"{location}/{result.Entry!.Id}", map(result.Entry)),
        Outcome.Replayed => Results.Ok(map(result.Entry!)),
        Outcome.KeyReusedWithDifferentRequest => Results.Problem(statusCode: 409,
            title: $"This {IdempotencyHeader} was already used for a different request."),
        Outcome.AccountNotFound => Results.Problem(statusCode: 404, title: "Account not found."),
        _ => throw new InvalidOperationException($"Unknown outcome {result.Outcome}."),
    };

    /// <summary>Read side: no tracking, and the holdings valued at today's fund prices.</summary>
    private static async Task<AccountResponse?> LoadAccountAsync(SavingsDbContext db, Guid accountId, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().Include(a => a.Holdings)
            .SingleOrDefaultAsync(a => a.Id == accountId, ct);
        if (account is null) return null;

        var prices = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Code, f => f.UnitPrice, ct);
        var holdings = account.Holdings
            .OrderBy(h => h.FundCode)
            .Select(h => new HoldingResponse(h.FundCode, h.Units, prices[h.FundCode],
                Money.Floor(h.Units * prices[h.FundCode], Money.CashDecimals)))
            .ToList();

        // SQLite can't SUM decimals, so totals are added up here, in C#.
        return new AccountResponse(account.Id, account.OwnerName, account.Cash, holdings,
            account.Cash + holdings.Sum(h => h.Value));
    }
}
