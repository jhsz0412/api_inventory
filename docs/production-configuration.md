# Production Configuration

This document lists the settings that must be supplied by the deployment
environment, and the baseline protections added in Phase 1.

Never commit production secrets, connection strings with credentials, or
production hostnames. Local development keeps secrets in user-secrets
(`dotnet user-secrets`) and non-secret local values in
`appsettings.Development.json`.

## Environment variables

ASP.NET Core maps `Section__Key` environment variables onto configuration keys.

| Setting | Environment variable | Notes |
| --- | --- | --- |
| Allowed hosts | `AllowedHosts` | `appsettings.json` allows only `localhost;127.0.0.1`. In production set the public host name(s), separated by `;`. |
| Database connection | `ConnectionStrings__InventoryManagement` | Provide through the hosting platform or secret store. |
| Automatic migrations | `Database__AutoMigrate` | `true` in Development by default. `false` in production by default. Set to `true` only after a database backup and during a controlled deployment.
| JWT signing key | `Jwt__SecretKey` | At least 32 bytes. Store outside source control. |
| JWT issuer | `Jwt__Issuer` | Must match the configured issuer. |
| JWT audience | `Jwt__Audience` | Must match the configured audience. |
| Access token minutes | `Jwt__AccessTokenMinutes` | Optional; 1-60, default 15. |
| Frontend origins | `Cors__AllowedOrigins__0`, `Cors__AllowedOrigins__1`, ... | Browser origins allowed to call the API. Only set in `appsettings.Development.json` today. If omitted in production, browser calls are blocked. |
| Trusted reverse proxies | `ReverseProxy__KnownProxies__0`, `ReverseProxy__KnownProxies__1`, ... | IP addresses of load balancers or reverse proxies allowed to send `X-Forwarded-For` / `X-Forwarded-Proto`. Loopback is trusted by default. |
| Trusted proxy networks | `ReverseProxy__KnownNetworks__0`, `ReverseProxy__KnownNetworks__1`, ... | CIDR ranges (for example `172.28.0.0/16`) allowed to send forwarded headers. Useful when proxy IPs change, such as container networks. |
| Redis connection | `Redis__ConnectionString` | Optional. When set (for example `localhost:6379`), distributed caching and the SignalR backplane use Redis. When empty, an in-memory distributed cache is used and SignalR runs single-instance. |
| Data protection keys | `DataProtection__KeysPath` | Optional. Directory used to persist the ASP.NET Core Data Protection key ring. Required when multiple API instances validate SignalR connection tokens across a load balancer. Must be writable and shared by all instances. |

Example (Windows cmd, adjust values):

```cmd
set ASPNETCORE_ENVIRONMENT=Production
set AllowedHosts=inventory.example.gov.ph
set Cors__AllowedOrigins__0=https://inventory.example.gov.ph
set ReverseProxy__KnownProxies__0=10.0.0.10
```

## Built-in protections (Phase 1)

- **Error handling**: unhandled exceptions return RFC 7807 `ProblemDetails`
  (`application/problem+json`) with a `traceId`. Unexpected failures return a
  generic 500 message; details are written to the application log only.
- **Rate limiting** (in-memory, per instance):
  - General API traffic: 120 requests per minute per authenticated user, or per
    client IP for anonymous requests.
  - Login and refresh (`/api/identity/login`, `/api/identity/refresh`):
    10 requests per minute per client IP.
  - Rejections return `429 Too Many Requests` with `Retry-After` and a
    `ProblemDetails` body.
  - `/health`, `/health/live`, and `/health/ready` are excluded from rate
    limiting.
- **Security headers**: `X-Content-Type-Options`, `X-Frame-Options`,
  `Referrer-Policy`, `Permissions-Policy`, and a restrictive
  `Content-Security-Policy` on every response (except Swagger UI).
- **HSTS**: enabled automatically outside `Development`.
- **Forwarded headers**: `X-Forwarded-For` and `X-Forwarded-Proto` are honored
  from loopback proxies and any proxies configured via
  `ReverseProxy__KnownProxies` or `ReverseProxy__KnownNetworks`.
- **Kestrel**: the `Server` response header is disabled.

## Caching (Phase 2)

- **Provider selection**: if `Redis:ConnectionString` is configured, the API uses
  Redis via `Microsoft.Extensions.Caching.StackExchangeRedis` with key prefix
  `InventoryManagement:`. Otherwise it uses `AddDistributedMemoryCache()`, so
  local development needs no Redis server.
- **What is cached**:
  - Visible menu tree per employee: 30 second TTL.
  - Menu item catalog: 60 second TTL, invalidated immediately on menu
    create/update/deactivate.
  - Permissions catalog: 60 second TTL, invalidated immediately on permission
    create/update/delete.
- **Not cached by design**: session/token validation, access context, stock
  balances, requisitions, deliveries, and notifications. Revocation and
  operational data remain fresh on every request.
- **Failure behavior**: cache read, write, and invalidation errors are logged as
  warnings and treated as a cache miss, so the API keeps working from SQL Server
  if Redis is unavailable.
- **Startup log**: the API logs `Cache provider: Redis` or
  `Cache provider: InMemory`.

## Scaling and load balancing (Phase 3)

### Health endpoints

All health endpoints are anonymous and excluded from rate limiting:

| Endpoint | Purpose | Checks |
| --- | --- | --- |
| `GET /health` | Existing lightweight liveness response. | None. |
| `GET /health/live` | Container / process liveness probe. | None (returns healthy while the process is running). |
| `GET /health/ready` | Readiness probe for a load balancer or orchestrator. | SQL Server `SELECT 1` (5 second timeout) and, when Redis is configured, a short Redis probe (3 second timeout). |

- `/health/ready` returns `503 Service Unavailable` with `status: Unhealthy` if
  SQL Server cannot be reached.
- If the Redis probe fails, the check is reported as `Degraded` (HTTP `200`
  by default) because the API falls back to SQL Server when the cache is
  unavailable. Check the `checks[].status` field when monitoring for degraded
  capacity.
- Both endpoints return JSON with `status`, per-check `name`/`status`/
  `description`/`durationMs`, and `timestampUtc`.

### System dashboard

- `GET /api/system/dashboard` returns a sanitized runtime snapshot for the new
  **System Dashboard** page in the frontend (`/system-dashboard`).
- The endpoint requires an authenticated user with the
  `system.dashboard.read` permission.
- It runs the same readiness checks as `/health/ready` and reports the API host
  and runtime, overall health, SQL Server connection details (provider, server,
  database, authentication mode, latency), cache provider/endpoint/status,
  SignalR backplane and scale-out configuration, security/rate-limit/CORS/proxy
  settings, Data Protection key storage, and registered runtime services.
- Secrets are never returned: connection strings, passwords, JWT signing keys,
  and raw Redis credentials are excluded.
- The `system.dashboard.read` permission and the **System Dashboard** menu item
  are part of the default seed. For an existing database, re-run
  `DatabaseSetup` (or grant the permission and menu assignment through the
  administration UI) so the Administrator role and SYSADMIN group receive them,
  then sign in again to refresh the JWT permission claims.

### SignalR backplane

- When `Redis:ConnectionString` is set, the notifications hub
  (`/hubs/notifications`) uses the Redis backplane with channel prefix
  `InventoryManagement`. Messages published by one API instance reach clients
  connected to any other instance.
- When Redis is not configured, SignalR remains in-memory and supports only a
  single API instance.
- All instances must share the same Data Protection key ring so SignalR
  connection tokens created by one instance are accepted by another. Set
  `DataProtection__KeysPath` to a shared, writable directory (the provided
  Compose file mounts a named volume at `/keys`).
- The provided nginx configuration forwards WebSocket upgrade headers. Using
  sticky sessions at the load balancer (for example nginx `ip_hash`) is an
  alternative for deployments without a Redis backplane or when long polling
  or Server-Sent Events are used. WebSockets with the Redis backplane do not
  require sticky sessions.

### Local Docker Compose proof

The repository includes:

- `Dockerfile` — multi-stage build of the API, listening on port `8080` as a
  non-root container user.
- `.dockerignore` — keeps local settings, build output, tests and the frontend
  out of the image build context.
- `docker-compose.yml` — SQL Server 2022, Redis 7, two API replicas, and an
  nginx reverse proxy on `http://localhost:8080`.
- `deploy/nginx/nginx.conf` — upstream proxy with WebSocket support.
- `.env.example` — placeholder secrets for the Compose demo.

Windows cmd steps:

```cmd
copy .env.example .env
notepad .env
docker compose up --build -d
docker compose ps
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

Then prepare the database from the host (the SQL Server container is exposed on
local port `14333`). `DatabaseSetup` reads
`src\InventoryManagement.Api\appsettings.json` for its base configuration, then
environment variables override the connection string and it prompts for the
Administrator password interactively:

```cmd
set "ConnectionStrings__InventoryManagement=Server=localhost,14333;Database=InventoryManagementDbV2;User Id=sa;Password=ChangeMe!StrongPassw0rd2026;TrustServerCertificate=True;"
dotnet run --project src\InventoryManagement.DatabaseSetup\InventoryManagement.DatabaseSetup.csproj
```

Replace the password with the value from `.env`. After seeding, verify the
proxied API through `http://localhost:8080` and stop the stack with:

```cmd
docker compose down
```

Use `docker compose down -v` only when you intentionally want to delete the SQL
Server data and Data Protection key volumes.

Notes:

- The SQL Server container uses a Developer edition container for local
  demonstration only; use a managed SQL Server instance or persistent server in
  production.
- The Compose network subnet is `172.28.0.0/16` and nginx has static address
  `172.28.0.10`; the API trusts that address via `ReverseProxy__KnownProxies__0`.
  In production, configure your actual load balancer IPs or narrow CIDR ranges
  via `ReverseProxy__KnownProxies__*` / `ReverseProxy__KnownNetworks__*`.
- Do not bake `appsettings.json` or any secrets into images. The image reads all
  settings from environment variables.

## Notes before scaling out

The general rate limiter uses in-memory counters. When the API runs on more than
one instance, each instance counts separately; a shared limiter (for example
backed by Redis) can be added in a later phase along with the load balancer.
The cache and SignalR messages are shared when Redis is configured, and the
Data Protection key ring is shared when `DataProtection__KeysPath` is set.

## Automatic database migrations on startup

The API can apply pending EF Core migrations automatically before it starts
accepting requests.

### Configuration

```json
{
  "Database": {
    "AutoMigrate": false
  }
}
```

Environment variable:

```cmd
set Database__AutoMigrate=true
```

Behavior:

- `Database:AutoMigrate` defaults to `false` in `appsettings.json`.
- `appsettings.Development.json` sets it to `true`.
- Production keeps it `false` unless a deployment explicitly enables it.
- When disabled, the API starts without touching the database schema.
- When enabled, the API applies pending migrations for every module context in
  dependency order: Organization, Identity, Planning, Inventory, Requisitions,
  Delivery, Approvals, Navigation, Fulfillment, and Notifications.
- A SQL Server application lock serializes migration work when several API
  instances start at the same time.
- Migration start, pending migration names, completion, and failures are
  written to the application log. Connection strings and credentials are not
  logged.
- If a migration fails, startup stops and the API does not run against an
  incompatible database.

### Deployment workflow

1. Back up the SQL Server database.
2. Deploy the new API build.
3. Set `Database__AutoMigrate=true` for the deployment.
4. Start one API instance and watch the logs for
   `Automatic database migration completed successfully.`
5. Start the remaining instances after the first one finishes.
6. Set `Database__AutoMigrate=false` again for normal steady-state operation,
   or leave it enabled only if your deployment process requires it.

Seeding is not performed by the API. Continue to use
`InventoryManagement.DatabaseSetup` for organization, identity, fiscal year,
inventory, opening stock, and navigation seed data. Its migration step remains
the authoritative first-time setup path.

### Backup requirements

Always take a full SQL Server backup before enabling automatic migrations in
production. Keep the backup until the new version is verified. Test restores
in a non-production environment before relying on them.

### Rollback limitations

- EF Core migrations are forward-only in this application. There is no
  automatic downgrade when an API version is rolled back.
- Rolling back the API to an older build can leave the database schema newer
  than that build expects.
- If a rollback is required, restore the database from the pre-deployment
  backup or apply a tested reverse migration manually.
- `EnsureDeleted()` and `EnsureCreated()` are never used by this feature.
