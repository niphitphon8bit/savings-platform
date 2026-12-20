# Savings Platform

An ASP.NET Core API for an investment account, with EF Core, unit tests, integration tests and CI.

## 📌 Features

✅ Deposit cash, and buy and sell units of index funds.

✅ Safe retries: the same `Idempotency-Key` never moves money twice.

✅ Safe concurrent requests: no lost balance updates.

✅ Exact money calculations with `decimal`.

✅ Clear errors as [problem details](https://www.rfc-editor.org/rfc/rfc9457), with a stable `code`.

## 🔍 API

| Method | Path | What it does | Responses |
| ------ | ---- | ------------ | --------- |
| GET | `/funds` | Funds and unit prices | 200 |
| POST | `/accounts` | Open an account | 201, 400 |
| GET | `/accounts/{id}` | Cash, holdings and total value | 200, 404 |
| POST | `/accounts/{id}/deposits` | Deposit cash | 201, 200 (repeat), 400, 404, 409 |
| POST | `/accounts/{id}/orders` | Buy by amount, or sell by units | 201, 200 (repeat), 400, 404, 409, 422 |
| GET | `/accounts/{id}/orders` | Order history, newest first | 200, 404 |
| GET | `/health` | Is the database reachable? | 200, 503 |

Deposits and orders need an `Idempotency-Key` header.

## Getting Started

Before you start, install the .NET 11 SDK → [Download .NET SDK](https://dotnet.microsoft.com/en-us/download)

### Installation

1. Clone the repository

       git clone https://github.com/niphitphon8bit/savings-platform

2. Go inside the directory

       cd savings-platform

3. Restore the dependencies

       dotnet restore

4. Run the tests to check that everything works

       dotnet test

5. Start the API on http://localhost:5127

       dotnet run --project src/Savings.Api

6. In a second terminal, try every step from deposit to sell

       ./try-it.sh

The first start creates the SQLite database, `savings.db`. The OpenAPI document is at http://localhost:5127/openapi/v1.json.

## 📖 Example of Usage

Replace `{id}` with the `id` returned when you open an account.

```bash
curl -X POST http://localhost:5127/accounts \
  -H 'Content-Type: application/json' \
  -d '{"ownerName":"Somchai"}'

curl -X POST http://localhost:5127/accounts/{id}/deposits \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: dep-1' \
  -d '{"amount":1000}'

curl -X POST http://localhost:5127/accounts/{id}/orders \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: ord-1' \
  -d '{"fund":"WORLD","side":"buy","amount":250.80}'
```

## 📁 Project Structure

```
savings-platform/
│── src/
│   ├── Savings.Domain/            # Business rules, no framework dependencies
│   ├── Savings.Api/               # HTTP endpoints, EF Core, migrations
│
│── tests/
│   ├── Savings.UnitTests/         # Domain rules
│   ├── Savings.IntegrationTests/  # The API over HTTP with a real database
│
│── doc/
│   ├── ARCHITECTURE.md            # Design choices and request flow
│
│── .github/workflows/ci.yml       # Build and test on GitHub
│── azure-pipelines.yml            # Build, test and package on Azure DevOps
│── try-it.sh                      # Calls a running API from start to finish
│── Savings.slnx                   # Solution file
```

# Architecture

For the design choices and the request flow, see [ARCHITECTURE.md](doc/ARCHITECTURE.md).
