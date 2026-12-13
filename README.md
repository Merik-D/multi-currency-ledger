# Multi-Currency Ledger API

Мультивалютний фінансовий гаманець та журнал операцій для курсової роботи з дисципліни **«Мережні інформаційні технології»**.

- **Backend:** ASP.NET Core MVC на .NET 10, EF Core та SQLite.
- **Frontend:** статичний dashboard на HTML5, CSS3 та Vanilla JavaScript без npm або кроку збірки.

## Архітектура

```text
.
├── src/LedgerApi/
│   ├── Domain/          EF Core entities, AppDbContext, supported currency codes
│   ├── Features/
│   │   ├── Audit/       request audit API
│   │   ├── Limits/      spending-limit CRUD
│   │   ├── Operations/  deposits, withdrawals, exchanges, portfolio summary
│   │   ├── Rates/       rates API and NBU integration
│   │   ├── System/      health, version, endpoint catalog
│   │   └── Wallets/     wallet CRUD and monthly spending summaries
│   ├── Infrastructure/  API-key middleware, rate limiting, request logging, startup seed
│   ├── Program.cs       dependency injection and HTTP middleware pipeline
│   └── LedgerApi.csproj
├── frontend/            index.html, styles.css, app.js; served as static files
└── deploy/              systemd unit and Nginx API reverse-proxy configuration
```

### Backend and persistence

- `AppDbContext` stores wallets, spending limits, ledger operations, cached rates, API keys, and request logs in SQLite. The default connection is `Data Source=ledger.db`, relative to the process working directory.
- Startup calls `Database.EnsureCreated()` and seeds missing API keys, fallback exchange rates, sample wallets, and a spending limit. `EnsureCreated()` does **not** migrate an existing schema; back up the database and use an explicit migration plan for future schema changes.
- Amounts and exchange rates use `decimal`. Monthly wallet outflow includes withdrawals and exchange-out operations, measured against the current UTC calendar month.
- `NbuExchangeRateService` calls the National Bank of Ukraine JSON API through `IHttpClientFactory` with a five-second timeout. Successful results are cached in memory for 15 minutes and upserted into SQLite; unavailable NBU data falls back to `CachedRates` with `source: "DB_CACHE"`.
- `/version` reports version `1.0.0` and resolves the commit from `GIT_COMMIT` or the assembly informational version populated from `SourceRevisionId` during builds.

### Request pipeline and access control

The pipeline records requests, handles unhandled exceptions, applies CORS, validates API keys, applies rate limits, and dispatches to MVC controllers.

- Every `/api/*` route requires an active `X-API-Key`. Missing or invalid keys return `401` with `{ "error": "Invalid or missing API key" }`.
- Fixed-window rate limiting is partitioned by key and uses that key’s `RequestsPerMinute`; rejected calls return `429` and `Retry-After`.
- Requests, including failed and public requests, are persisted in `RequestLogs`. `GET /api/audit/logs` exposes the latest 50 entries.
- CORS allows the production frontend origin and HTTP development origins `http://localhost:*` and `http://127.0.0.1:*`, with any method and header.
- Swagger UI is available at `/swagger`. The public system routes are intentionally excluded from its OpenAPI document.

## API reference

For JSON request bodies, send `Content-Type: application/json`. All `/api/*` paths below require `X-API-Key`; system and Swagger paths are public. Currency values must be one of `UAH`, `USD`, `EUR`, `PLN`, `GBP`, or `CHF`.

| Group | Method | Path | Auth | Request / query | Response |
| :--- | :--- | :--- | :--- | :--- | :--- |
| Service | `GET` | `/health` | Public | None | `200` with service status, UTC timestamp, and SQLite connectivity; `503` if the database is unavailable. |
| Service | `GET` | `/version` | Public | None | `200` with static version and resolved Git commit hash (hash may be `null` when unavailable). |
| Service | `GET` | `/endpoints` | Public | None | `200` with the registered route catalog, methods, access requirements, and descriptions. |
| Service | `GET` | `/swagger` | Public | None | Swagger/OpenAPI UI. |
| Service | `GET` | `/swagger/v1/swagger.json` | Public | None | OpenAPI document for described API routes. |
| Wallets | `GET` | `/api/wallets` | `X-API-Key` | None | `200` list with balance, current UTC-month outgoing total, and active spending limits for each wallet. |
| Wallets | `GET` | `/api/wallets/{id}` | `X-API-Key` | `id`: wallet ID | `200` wallet details with current UTC-month outflow and active limits; `400` invalid ID; `404` not found. |
| Wallets | `POST` | `/api/wallets` | `X-API-Key` | JSON: `{ "name": "Travel", "currencyCode": "EUR" }` | `201` created wallet with zero balance and a `WALLET_CREATED` history event; `400` invalid name or unsupported currency. |
| Wallets | `PUT` | `/api/wallets/{id}` | `X-API-Key` | JSON: `{ "name": "Travel", "isActive": true }` | `200` updated wallet; `400` invalid ID/name; `404` not found. Currency and balance are not editable here. |
| Wallets | `DELETE` | `/api/wallets/{id}` | `X-API-Key` | `id`: wallet ID | `204` wallet archived (`IsActive=false`) with a `WALLET_CLOSED` history event; prior ledger history is preserved; `400` invalid ID; `404` not found; `409` non-zero balance. |
| Limits | `GET` | `/api/limits` | `X-API-Key` | None | `200` list with wallet name, currency, monthly limit, and active status. |
| Limits | `POST` | `/api/limits` | `X-API-Key` | JSON: `{ "walletId": 1, "monthlyLimit": 5000 }` | `201` created active limit; `400` invalid amount/ID; `404` wallet not found. |
| Limits | `PUT` | `/api/limits/{id}` | `X-API-Key` | JSON: `{ "walletId": 1, "monthlyLimit": 6000, "isActive": true }` | `200` updated limit; `400` invalid ID/amount; `404` limit or wallet not found. |
| Limits | `DELETE` | `/api/limits/{id}` | `X-API-Key` | `id`: limit ID | `204` deleted; `400` invalid ID; `404` not found. |
| Operations | `POST` | `/api/operations/deposit` | `X-API-Key` | JSON: `{ "walletId": 1, "amount": 100, "description": "Optional" }`; optional `Idempotency-Key` header | `201` new deposit; `200` existing operation for a duplicate key; `400` invalid ID or non-positive amount; `404` wallet not found. Balance and operation are saved in one transaction. |
| Operations | `POST` | `/api/operations/withdraw` | `X-API-Key` | JSON: `{ "walletId": 1, "amount": 25, "description": "Optional" }` | `201` withdrawal; `400` invalid ID or non-positive amount; `404` wallet not found; `422` insufficient balance or any active monthly limit would be exceeded. |
| Operations | `POST` | `/api/operations/exchange` | `X-API-Key` | JSON: `{ "fromWalletId": 1, "toWalletId": 2, "amount": 10, "description": "Optional" }` | `201` paired exchange-out/in records sharing a `correlationId`; `400` invalid amount/IDs or same wallet; `404` source/destination not found; `422` insufficient source balance. Wallet updates and both records commit atomically. |
| Operations | `GET` | `/api/operations` | `X-API-Key` | Optional query: `walletId`, `type` | `200` newest-first operation history; either filter may be used independently. |
| Rates | `GET` | `/api/rates` | `X-API-Key` | None | `200` rates for supported currencies, including `UAH`; `source` is `NBU_LIVE` or `DB_CACHE`. |
| Portfolio | `GET` | `/api/portfolio/summary` | `X-API-Key` | Optional query: `baseCurrency` (defaults to `UAH`) | `200` total value and active-wallet breakdown converted to the base currency; `400` unsupported currency. |
| Audit | `GET` | `/api/audit/logs` | `X-API-Key` | None | `200` newest-first list of up to 50 HTTP request audit entries. |

### Seed data

On a new database the application seeds:

- Development API key `dev-frontend-key-2026` (120 requests/minute) and limited test key `test-limited-key-2026` (5 requests/minute).
- Fallback rates: `UAH=1.0`, `USD=41.50`, `EUR=44.80`, `PLN=10.35`, `GBP=52.60`, `CHF=47.10`.
- Three sample wallets and one monthly spending limit.

These seeded keys are for development and testing only. The VPS instructions below describe replacing them before exposing the API. Any key entered in the browser is visible to that browser’s user; do not treat it as a server-side secret.

## Local development

Prerequisites: .NET 10 SDK and Python 3. No frontend package manager or build step is needed.

From the repository root, use two terminals:

```powershell
# Terminal 1: API (the dashboard expects local API port 5000)
dotnet restore LedgerApi.sln
dotnet run --project src\LedgerApi\LedgerApi.csproj -- --urls http://localhost:5000
```

```powershell
# Terminal 2: static dashboard
python -m http.server 5500 --directory frontend
```

Open `http://localhost:5500`. The dashboard automatically uses `http://localhost:5000` on localhost and the production API domain when hosted on the production frontend domain. The checked-in Visual Studio launch profiles use ports `5151`/`7093`; override the URL to port `5000` when using those profiles, or change the frontend’s `LOCAL_API` in `frontend/app.js`.

- API health: `http://localhost:5000/health`
- Swagger UI: `http://localhost:5000/swagger`
- API key: the seeded `dev-frontend-key-2026` is prefilled in the dashboard and may also be entered in Swagger’s **Authorize** dialog.

