#!/usr/bin/env bash
# Run the API first, in another terminal:  dotnet run --project src/Savings.Api
# Then:  ./try-it.sh
set -euo pipefail
BASE=${BASE:-http://localhost:5127}

show() { echo; echo "== $1"; }

show "Funds"
curl -s "$BASE/funds"; echo

show "Create an account"
ACCOUNT=$(curl -s -X POST "$BASE/accounts" -H 'Content-Type: application/json' -d '{"ownerName":"Somchai"}')
echo "$ACCOUNT"
ID=$(echo "$ACCOUNT" | sed -E 's/.*"id":"([^"]+)".*/\1/')

show "Deposit 1000 (expect 201)"
curl -s -o /dev/null -w "%{http_code}\n" -X POST "$BASE/accounts/$ID/deposits" \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: dep-1' -d '{"amount":1000}'

show "Same deposit again, same key (expect 200, no second deposit)"
curl -s -o /dev/null -w "%{http_code}\n" -X POST "$BASE/accounts/$ID/deposits" \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: dep-1' -d '{"amount":1000}'

show "Same key, different amount (expect 409)"
curl -s -w "\n%{http_code}\n" -X POST "$BASE/accounts/$ID/deposits" \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: dep-1' -d '{"amount":5}'

show "Buy WORLD for 250.80 (expect 201)"
curl -s -w "\n%{http_code}\n" -X POST "$BASE/accounts/$ID/orders" \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: ord-1' -d '{"fund":"WORLD","side":"buy","amount":250.80}'

show "Buy for more than the cash (expect 422)"
curl -s -w "\n%{http_code}\n" -X POST "$BASE/accounts/$ID/orders" \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: ord-2' -d '{"fund":"GREEN","side":"buy","amount":5000}'

show "Sell 0.5 WORLD (expect 201)"
curl -s -w "\n%{http_code}\n" -X POST "$BASE/accounts/$ID/orders" \
  -H 'Content-Type: application/json' -H 'Idempotency-Key: ord-3' -d '{"fund":"WORLD","side":"sell","units":0.5}'

show "The account (cash 811.90, 1.5 WORLD, total 1000.00)"
curl -s "$BASE/accounts/$ID"; echo

show "Health"
curl -s "$BASE/health"; echo
