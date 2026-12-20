# Savings Platform - Architecture & Design

## 1. Overview

Savings Platform is an ASP.NET Core API for an investment account: deposit cash, buy and sell units of index funds, and see what the account is worth. This document explains the **internal architecture**, the **design choices**, and the **flow of a request that moves money**.

## 2. System Design

The business rules are in `Savings.Domain`, which has no dependency on EF Core or ASP.NET Core. `Savings.Api` depends on the domain and handles HTTP and the database. The domain never depends on the API.

```
HTTP request
   │
   ▼
Endpoints (Savings.Api)         Check the request shape, choose the status code
   │
   ▼
LedgerService (Savings.Api)     Idempotency, retries, one transaction
   │                  │
   ▼                  ▼
Account               SavingsDbContext
(Savings.Domain)      (EF Core)
Business rules        SQLite
```

```
savings-platform/
│── src/
│   ├── Savings.Domain/              # Business rules only
│   │   ├── Account.cs               # Deposit, Buy, Sell
│   │   ├── Holding.cs               # Units of one fund in an account
│   │   ├── Fund.cs                  # Fund code, name and unit price
│   │   ├── Money.cs                 # Decimal and rounding rules
│   │   ├── Transactions.cs          # Deposit and Order ledger rows
│   │   ├── DomainException.cs       # A broken rule, with a stable code
│   │
│   ├── Savings.Api/
│       ├── Program.cs               # Dependency injection, middleware, startup
│       ├── Endpoints/               # Routes, request and response records
│       ├── Ledger/                  # Idempotent flow for deposits and orders
│       ├── Data/                    # DbContext, health check, migrations
│       ├── Errors/                  # Exceptions to problem details
│
│── tests/
│   ├── Savings.UnitTests/           # Domain rules, no database
│   ├── Savings.IntegrationTests/    # The API over HTTP with a SQLite file
│
│── doc/
│   ├── ARCHITECTURE.md              # This document
│
│── .github/workflows/ci.yml         # Build and test on GitHub
│── azure-pipelines.yml              # Build, test and package on Azure DevOps
│── Directory.Build.props            # Settings shared by every project
│── try-it.sh                        # Calls a running API from start to finish
│── Savings.slnx                     # Solution file
```

## 3. Flow Breakdown

Deposits and orders use the same flow, `RunAsync` in `LedgerService.cs`.

### Request Processing Flow

 1. The endpoint checks the `Idempotency-Key` header and the request body.
 2. Look for a ledger row with the same account and key:
    * Same request → return the stored result with `200`.
    * Different request → `409`.
 3. Load the account. If it doesn't exist → `404`.
 4. Call `Deposit`, `Buy` or `Sell` on the account. A broken rule throws `DomainException`.
 5. Add the ledger row and call `SaveChangesAsync` once. The balance and the ledger row are saved in one transaction: both or neither.
 6. If the save fails because of another request, clear the context, wait a short random time, and go back to step 2. After 3 failed attempts, the error is returned.

### Two Requests at the Same Time

| Situation | What detects it | What happens |
| --------- | --------------- | ------------ |
| Same key twice | Unique index on `(AccountId, IdempotencyKey)`, or the account version | The second request retries, finds the first result and returns it |
| Different keys, same account | `Account.Version`, an optimistic concurrency token | The second request reloads the balance and applies its change again |

EF Core adds the old version to the update:

```sql
UPDATE Accounts SET Cash = @cash, Version = @new WHERE Id = @id AND Version = @old
```

If another request changed the account first, no row matches and EF Core throws `DbUpdateConcurrencyException`. With the token removed, the integration test that sends ten deposits of 10 at once ended with a balance of 10 instead of 100.

A request that loses all 3 attempts gets `409` with the code `concurrent_update`. The client can retry safely with the same key.

### Rounding Rules

Money is always `decimal`, never `double`. Cash has 2 decimals and fund units have 4.

 * **Buy:** units are rounded down. The cost is the value of those units rounded up to the cent, and never more than the requested amount.
 * **Sell:** the cash received is rounded down to the cent.

### Processing Example

WORLD costs 125.40 per unit.

| Request | Process | Cash after | WORLD units after |
| ------- | ------- | ---------- | ----------------- |
| Deposit 1000, key `dep-1` | New key, balance increases | 1000.00 | 0 |
| Deposit 1000, key `dep-1` again | Known key, first result returned | 1000.00 | 0 |
| Buy for 250.80 | 250.80 / 125.40 = 2 units | 749.20 | 2 |
| Buy for 5000 | Not enough cash, `422` | 749.20 | 2 |
| Sell 0.5 units | 0.5 × 125.40 = 62.70 | 811.90 | 1.5 |

### Error Mapping

`ProblemExceptionHandler` turns exceptions into problem details in one place.

| Error | Status |
| ----- | ------ |
| Invalid input, for example a negative amount | `400` |
| Account not found | `404` |
| Key reused for a different request, or too many concurrent updates | `409` |
| Broken business rule, for example not enough cash | `422` |
| Anything unexpected | `500`, without internal details |

## 4. Core Classes & Methods

* `Account`: cash, holdings and version. The setters are private, so `Deposit`, `Buy` and `Sell` are the only ways to change the balance.
* `LedgerEntry`: base class of `Deposit` and `Order`. Rows are added and never updated.
* `LedgerService`: the flow in section 3.
* `SavingsDbContext`: tables, precision, indexes and the concurrency token.

```csharp
public sealed class Account
{
    public decimal Cash { get; private set; }
    public IReadOnlyCollection<Holding> Holdings => _holdings;
    public int Version { get; private set; }

    public void Deposit(decimal amount);
    public Trade Buy(Fund fund, decimal amount);
    public Trade Sell(Fund fund, decimal units);
}
```

For the full code, see [Account.cs](../src/Savings.Domain/Account.cs) and [LedgerService.cs](../src/Savings.Api/Ledger/LedgerService.cs).

## 5. Testing & Delivery

* **Unit tests** check the domain rules without a database.
* **Integration tests** call the API over HTTP with a real SQLite file. EF Core's InMemory provider is not used, because it ignores unique indexes.
* **Migrations** version the database schema. They run at startup in Development and in tests. For a release, `azure-pipelines.yml` builds a migration bundle to run before the new version is deployed.

## 6. Future Improvements

 - SQL Server or Azure SQL, with integration tests against a SQL Server container.
 - Authentication, so customers can only use their own account.
 - Managed Identity and Key Vault for access and secrets.
 - OpenTelemetry or Application Insights for monitoring.
 - Outbox and Azure Service Bus → tell other systems when an order is placed.
 - Daily fund prices, with orders executed at the next price.
 - Expiry for old idempotency keys.
