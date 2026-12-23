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
| JWT signing key | `Jwt__SecretKey` | At least 32 bytes. Store outside source control. |
| JWT issuer | `Jwt__Issuer` | Must match the configured issuer. |
| JWT audience | `Jwt__Audience` | Must match the configured audience. |
| Access token minutes | `Jwt__AccessTokenMinutes` | Optional; 1-60, default 15. |
| Frontend origins | `Cors__AllowedOrigins__0`, `Cors__AllowedOrigins__1`, ... | Browser origins allowed to call the API. Only set in `appsettings.Development.json` today. If omitted in production, browser calls are blocked. |
| Trusted reverse proxies | `ReverseProxy__KnownProxies__0`, `ReverseProxy__KnownProxies__1`, ... | IP addresses of load balancers or reverse proxies allowed to send `X-Forwarded-For` / `X-Forwarded-Proto`. Loopback is trusted by default. |
| Redis connection | `Redis__ConnectionString` | Optional. When set (for example `localhost:6379`), distributed caching uses Redis. When empty, an in-memory distributed cache is used instead. |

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
  - `/health` is excluded from rate limiting.
- **Security headers**: `X-Content-Type-Options`, `X-Frame-Options`,
  `Referrer-Policy`, `Permissions-Policy`, and a restrictive
  `Content-Security-Policy` on every response (except Swagger UI).
- **HSTS**: enabled automatically outside `Development`.
- **Forwarded headers**: `X-Forwarded-For` and `X-Forwarded-Proto` are honored
  from loopback proxies and any proxies configured via
  `ReverseProxy__KnownProxies`.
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

## Notes before scaling out

The general rate limiter uses in-memory counters. When the API runs on more than
one instance, each instance counts separately; a shared limiter (for example
backed by Redis) can be added in a later phase along with the load balancer.
The cache itself is already shared when Redis is configured.
