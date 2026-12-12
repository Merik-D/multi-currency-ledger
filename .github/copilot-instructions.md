# GitHub Copilot Agent Instructions — Multi-Currency Ledger API

## 1. Project Overview & Environment Constraints
- **Project**: Multi-Currency Ledger & Operations API (Coursework: Network Information Technologies).
- **Backend Stack**: C# / ASP.NET Core (.NET 10 LTS), Minimal APIs (or Controllers), Entity Framework Core with SQLite (`Data Source=ledger.db`).
- **Target Server**: Azure VPS (`Ubuntu 24.04 LTS`, `x64`, `1 GiB RAM`). Keep memory footprint minimal (~70–90 MB), avoid heavy background dependencies, and use `decimal` for all monetary amounts and exchange rates (never `double` or `float`).
- **SQLite & EF Core Note**: SQLite does not natively support server-side `SUM()` or `ORDER BY` on `decimal` columns in EF Core. Always materialize query results with `.ToListAsync()` before aggregating or sorting `decimal` fields in memory.
- **Frontend Stack**: Dependency-free Vanilla HTML5, CSS3, and ES6 JavaScript in `/frontend` (`index.html`, `styles.css`, `app.js`) served as static files by Nginx. No npm/React build step.

## 2. Repository Structure
```text
multi-currency-ledger/
├── .github/
│   └── copilot-instructions.md
├── src/
│   └── LedgerApi/
│       ├── Domain/               # EF Core entities (Wallet, SpendingLimit, LedgerOperation, CachedRate, ApiKey, RequestLog)
│       ├── Infrastructure/       # AppDbContext, Auth/RateLimit/Logging middleware
│       ├── Features/             # Endpoints & DTOs (Wallets, Limits, Operations, Rates, System, Audit)
│       ├── Program.cs
│       └── LedgerApi.csproj
├── frontend/                     # Static dashboard (deployed to /var/www/html)
│   ├── index.html
│   ├── styles.css
│   └── app.js
├── deploy/
│   ├── ledger-api.service        # systemd unit for VPS
│   └── nginx-api.conf            # Nginx reverse proxy config for api.<domain>
└── README.md
```

## 3. Mandatory Coursework & Grading Requirements
1. **API Key Authentication**:
   - All `/api/*` endpoints MUST require a valid `X-API-Key` HTTP header validated against the `ApiKeys` table in SQLite (`IsActive == true`).
   - Missing or invalid keys MUST return `401 Unauthorized` with JSON `{ "error": "Invalid or missing API key" }`.
2. **Public Service Endpoints (Exempt from `X-API-Key`)**:
   - `GET /health` — returns service health status, UTC timestamp, and SQLite DB connectivity check.
   - `GET /version` — returns static application version (`"1.0.0"`) AND the Git commit hash resolved **automatically** from `AssemblyInformationalVersionAttribute` (injected via MSBuild `SourceRevisionId`) or `GIT_COMMIT` environment variable. Never hardcode the commit hash.
   - `GET /endpoints` — dynamically inspects `EndpointDataSource` and returns a clean JSON catalog of all registered routes, HTTP methods, auth requirement, and descriptions. Also expose Swagger/OpenAPI UI (`/swagger`).
3. **Per-Key Rate Limiting**:
   - Enforce fixed-window rate limiting partitioned by `X-API-Key` using each key's `RequestsPerMinute` limit from SQLite.
   - Exceeding the limit MUST return `429 Too Many Requests` with a `Retry-After` header and JSON error message.
4. **Request Audit Logging**:
   - Log every incoming HTTP request to the `RequestLogs` SQLite table (`ApiKeyId`, `ClientName`, `Method`, `Path`, `StatusCode`, `DurationMs`, `TimestampUtc`).
   - Expose `GET /api/audit/logs` (protected by `X-API-Key`) returning the latest 50 log entries.
5. **External Data Source with Offline Fallback**:
   - Fetch official UAH exchange rates for `USD`, `EUR`, `PLN`, `GBP`, `CHF` (with `UAH = 1.0m`) from the National Bank of Ukraine (NBU) public JSON API:
     `https://bank.gov.ua/NBUStatService/v1/statdirectory/exchange?json`
   - Use `IHttpClientFactory` with a 5-second timeout.
   - Cache live results in `IMemoryCache` (15 minutes) and upsert into the `CachedRates` SQLite table.
   - If the NBU API fails or times out, fall back gracefully to `CachedRates` in SQLite and indicate `"source": "DB_CACHE"` instead of `"NBU_LIVE"` in responses.
6. **Financial Operations & Data Integrity**:
   - `POST /api/operations/deposit`: supports optional `Idempotency-Key` header (returns existing operation with `200 OK` on duplicate key).
   - `POST /api/operations/withdraw`: checks both wallet balance AND active monthly `SpendingLimits` for that wallet; returns `422 Unprocessable Entity` if balance is insufficient or monthly limit would be exceeded.
   - `POST /api/operations/exchange`: atomically debits source wallet and credits destination wallet inside a single EF Core transaction using cross-rates via UAH, linking both `LedgerOperation` records via a shared `CorrelationId` (`Guid`).
   - `DELETE /api/wallets/{id}`: returns `409 Conflict` if `Balance != 0`.
7. **CORS**:
   - Allow `https://myroslav-diakunchak.politechlinux.webuniverseua.com` and `http://localhost:*` (including `X-API-Key` and `Idempotency-Key` headers).

## 4. Seed Data on Startup (`Database.EnsureCreated()`)
- Seed 2 API keys if `ApiKeys` is empty:
  - `dev-frontend-key-2026` (`ClientName = "web-frontend"`, `RequestsPerMinute = 120`, `IsActive = true`)
  - `test-limited-key-2026` (`ClientName = "rate-limit-tester"`, `RequestsPerMinute = 5`, `IsActive = true`)
- Seed fallback rates in `CachedRates` (`UAH = 1.0`, `USD = 41.50`, `EUR = 44.80`, `PLN = 10.35`, `GBP = 52.60`, `CHF = 47.10`) so the app works even if started without internet access.
- Seed 3 sample wallets (`Основний UAH`, `ФОП Рахунок USD`, `Євро Картка EUR`) and 1 monthly spending limit if `Wallets` is empty.
