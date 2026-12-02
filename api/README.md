# Expenn — .NET Web API

ASP.NET Core 9 Web API. Single backend for the web and mobile apps — handles all auth, business logic, data access, file storage, email, and async messaging.

## Architecture

Expenn is a modular monolith: one deployable API and one public HTTP surface,
with each business domain owning a PostgreSQL schema. Modules communicate
in-process through application services and domain events; clients never address
a module or schema directly. See [MODULES.md](MODULES.md) for ownership,
dependencies, and migration guidance.

## Stack

| Layer | Choice |
|---|---|
| Framework | ASP.NET Core 9 Web API |
| ORM | EF Core 9 + Npgsql (PostgreSQL) |
| Auth | JWT Bearer — Email OTP, Password, AD (LDAP), Azure AD (Entra ID), Generic OIDC |
| Messaging | MassTransit 8 — RabbitMQ in production, in-memory in dev |
| Email | MailKit (SMTP) or Resend HTTP API |
| Storage | MinIO / S3-compatible via AWS SDK |
| API Docs | Swagger / OpenAPI at `/swagger` |
| Architecture | Clean Architecture — Domain / Application / Infrastructure / Controllers |

## Quick start

From the repository root:

```bash
cp .env.example .env
# Fill every empty value in .env before starting Compose.
docker compose up --build api
```

For native API work, start `db`, `minio`, `minio-init`, and `rabbitmq` with Compose, then run `node scripts/with-root-env.mjs --api dotnet run --project api/Expenn.Api --no-launch-profile` from the repository root so the root `.env` is loaded.

On startup the API creates the target database if it doesn't exist yet and applies pending EF Core migrations — in every environment, since this API is the sole owner of the schema. Set `SKIP_MIGRATIONS=true` when a separate migration step/job handles it instead (e.g. to avoid every replica racing to migrate in a multi-instance deployment).

## Environment variables

The API reads the same names as the root `.env.example` (shared by `.env` and
`.env.prod`); `Configuration/EnvironmentAliases.cs` maps them onto the ASP.NET
settings. Advanced settings below keep ASP.NET's double-underscore form
(`Oidc__Authority` → `Oidc.Authority`).

### Minimum required

| Variable | Description |
|---|---|
| `DATABASE_URL` | `postgresql://user:password@host:port/database` (query options such as `?sslmode=require` pass through) |
| `AUTH_SECRET` | ≥32-char random string (`openssl rand -base64 48`) |
| `APP_URL` | Web app origin allowed by CORS, e.g. `http://localhost:3001` |
| `MINIO_ENDPOINT`, `MINIO_PUBLIC_URL`, `MINIO_ACCESS_KEY`, `MINIO_SECRET_KEY` | MinIO or any S3-compatible storage |

### Optional groups

**Email** (Resend): `RESEND_API_KEY` and `EMAIL_FROM`. Without a key, emails are logged
instead of sent.

**Active Directory:**
```
ActiveDirectory__Enabled=true
ActiveDirectory__Mode=ldap           # or: azure

# LDAP (on-premises):
ActiveDirectory__LdapHost=dc.corp.example.com
ActiveDirectory__LdapPort=389
ActiveDirectory__LdapBaseDn=DC=corp,DC=example,DC=com
ActiveDirectory__LdapBindDn=CN=svc-expenn,OU=ServiceAccounts,DC=corp,DC=example,DC=com
ActiveDirectory__LdapBindPassword=

# Azure AD / Entra ID:
ActiveDirectory__TenantId=
ActiveDirectory__ClientId=
ActiveDirectory__ClientSecret=
```

**Generic OIDC (Okta, Auth0, Keycloak, Ping, …):**
```
Oidc__Enabled=true
Oidc__ProviderName=Okta
Oidc__Authority=https://your-org.okta.com
Oidc__ClientId=
Oidc__ClientSecret=
Oidc__Scopes=openid email profile
Oidc__WebCallbackUrl=http://localhost:3000/auth/oidc-callback
Oidc__MobileCallbackUrl=expenn://auth/oidc-callback
```

**Route planning — OpenRouteService (optional):**
| Variable | Description |
|---|---|
| `ORS_API_KEY` | OpenRouteService key, sent as the `Authorization` header. Empty disables routing: routing and place endpoints return `503`, `GET /api/routing/status` reports `enabled: false`, and itineraries are saved without a route. |
| `OpenRouteService__BaseUrl` | Provider base URL (default `https://api.openrouteservice.org`); point it at a self-hosted ORS if you run one. |
| `OpenRouteService__TimeoutSeconds` | Per-request timeout (default `10`). |

**RabbitMQ / MassTransit:**
```
RabbitMq__Enabled=true               # false = in-memory bus (default)
RabbitMq__Host=localhost
RabbitMq__Port=5672
RabbitMq__VirtualHost=/
RabbitMq__Username=guest
RabbitMq__Password=
```

## API endpoints

All endpoints (except auth) require `Authorization: Bearer <token>`.

### Auth
| Method | Path | Description |
|---|---|---|
| POST | `/api/auth/send-otp` | Send 6-digit OTP to email |
| POST | `/api/auth/verify-otp` | Verify OTP → returns JWT |
| POST | `/api/auth/login` | Email + password → JWT |
| POST | `/api/auth/register` | Create account with password |
| POST | `/api/auth/ad/login` | Active Directory (LDAP or Azure AD) → JWT |
| GET | `/api/auth/oidc/info` | Returns `{ enabled, providerName }` |
| GET | `/api/auth/oidc/login?client=web\|mobile` | Start OIDC browser flow |
| GET | `/api/auth/oidc/callback` | OIDC callback → redirect with JWT |
| GET | `/api/auth/me` | Current user + org context |
| POST | `/api/auth/switch-org` | Re-issue JWT for a different org |
| POST | `/api/auth/logout` | Stateless — client discards token |

All auth flows return:
```json
{ "accessToken": "...", "expiresAt": "2026-08-01T00:00:00Z", "user": { "id": "...", "name": "...", "email": "..." } }
```

### Organizations
| Method | Path | Description |
|---|---|---|
| GET | `/api/organizations` | List the caller's workspaces |
| POST | `/api/organizations` | Create workspace |
| GET | `/api/organizations/{orgId}/members` | List members |
| POST | `/api/organizations/{orgId}/invitations` | Invite member |
| PATCH | `/api/organizations/{orgId}/invitations/{id}` | Accept / decline |
| GET | `/api/organizations/{orgId}/teams` | List teams |
| POST | `/api/organizations/{orgId}/teams` | Create team |
| PUT | `/api/organizations/{orgId}/teams/{teamId}/members` | Assign team members |

### Trips & approvals
| Method | Path | Description |
|---|---|---|
| GET | `/api/trips` | List trips (`?status=&teamId=&mine=true`) |
| POST | `/api/trips` | Create trip |
| GET | `/api/trips/{id}` | Get trip |
| PATCH | `/api/trips/{id}/status` | Update trip status |
| GET | `/api/trips/{id}/travelers` | List travelers |
| PUT | `/api/trips/{id}/travelers` | Assign travelers |
| GET | `/api/trips/approvals` | List travel approvals |
| POST | `/api/trips/{id}/approvals` | Request travel approval |
| PATCH | `/api/trips/approvals/{id}` | Approve / reject |
| GET | `/api/trips/{id}/itinerary` | Ordered stops plus the cached route (`routingEnabled`, `routeError`) |
| PUT | `/api/trips/{id}/itinerary` | Replace stops `{ profile, stops, routeIndex }` (max 25) and recompute the route; a routing failure still saves the stops and sets `routeError` |

Trip list and detail responses also carry `stopCount`, `routeDistanceMeters`,
`routeDurationSeconds`, `routeSummary` (`"Berlin → Prague → Vienna"`, or
`"Berlin → +3 → Vienna"` for longer trips) and `routePreview` (at most 48 `[lon, lat]`
points for thumbnails). Itinerary access: org owners/admins, managers of the trip's
team, and travelers assigned to the trip.

### Routing & places
| Method | Path | Description |
|---|---|---|
| GET | `/api/routing/status` | `{ enabled, profiles }` |
| GET | `/api/places/search?q=&lat=&lon=&limit=6` | Place autocomplete (`q` ≥ 2 chars, `limit` 1–10, optional focus point) |
| GET | `/api/places/reverse?lat=&lon=` | Nearest place, `404` when none |
| POST | `/api/routing/directions` | `{ profile, coordinates: [[lon,lat],…], alternatives }` → route options (2–25 points; alternatives only for 2 points) |
| POST | `/api/routing/optimize` | `{ profile, coordinates, keepStart, keepEnd }` → `{ order }`, a permutation of the point indices (2–48 points) |

Profiles: `driving-car`, `driving-hgv`, `cycling-regular`, `foot-walking`. Coordinates are
GeoJSON order `[lon, lat]`. Without a key these endpoints return `503`; provider failures
return `502 { error }` with a readable message (rejected key, rate limit, no route, timeout).

### Expenses
| Method | Path | Description |
|---|---|---|
| GET | `/api/expenses` | List expenses (`?status=&tripId=&mine=true&from=&to=`), with review flags |
| POST | `/api/expenses` | Create expense (draft) |
| GET | `/api/expenses/{id}` | Get expense |
| PUT | `/api/expenses/{id}` | Edit a draft or rejected expense (rejected returns to draft) |
| DELETE | `/api/expenses/{id}` | Soft-delete a draft or rejected expense |
| POST | `/api/expenses/{id}/submit` | Submit draft for review |
| PATCH | `/api/expenses/{id}/review` | Approve / reject (reason required) / reimburse |
| POST | `/api/expenses/review` | Bulk review `{ ids, status, notes }`; invalid items are skipped and reported |
| GET | `/api/expenses/summary` | Counts by status and totals per currency (pending, owed, reimbursed) |
| GET | `/api/expenses/export` | CSV export; same filters and visibility as the list |

Status changes follow `Domain/Expenses/ExpenseWorkflow.cs`:
`draft → submitted → approved → reimbursed`, and `submitted → rejected → draft`
(after an edit). Any other transition returns `400`. `ExpenseFlags` adds non-blocking
review hints (`missing_receipt`, `possible_duplicate`). Money is never summed across
currencies in summaries or analytics.

### Documents
| Method | Path | Description |
|---|---|---|
| GET | `/api/documents` | List documents |
| POST | `/api/documents` | Upload document (multipart/form-data) |
| GET | `/api/documents/{id}` | Get document |
| DELETE | `/api/documents/{id}` | Soft-delete document |

### Other
| Method | Path | Description |
|---|---|---|
| GET | `/api/comments?tripId=` | Comments for a trip |
| POST | `/api/comments` | Add comment |
| GET | `/api/analytics/overview` | Per-currency spend, budgets, categories, months, trips, top spenders, cycle times (`?year=&month=`) |
| GET | `/api/analytics/spend-by-group` | Spend by team and currency |
| POST | `/api/storage/upload` | Upload file → returns URL |
| GET | `/api/search?q=` | Full-text search (trips + expenses) |
| GET | `/api/notifications` | Action counts: approvals, expenses to review/pay, own sent-back and draft expenses |
| GET | `/health` | Health check (`{ status, timestamp, environment }`) |

## Architecture overview

```
Expenn.Api/
├── Domain/               Pure domain layer — no external dependencies
│   ├── Events/           Domain event records (ExpenseSubmittedEvent, …)
│   └── Exceptions/       DomainException, NotFoundException, ForbiddenException
│
├── Application/          Orchestration layer
│   └── Common/
│       ├── ICurrentUserContext.cs   JWT claims (userId, orgId, role) as a service
│       ├── CurrentUserContext.cs    Reads from IHttpContextAccessor
│       └── Result.cs                Result<T> — success / failure without throwing
│
├── Infrastructure/       External integrations
│   └── Messaging/
│       ├── RabbitMqSettings.cs
│       ├── MassTransitExtensions.cs   Registers transport (RabbitMQ or in-memory)
│       └── Consumers/                 One file per domain event
│
├── Controllers/          Thin HTTP layer — delegates to services, publishes events
├── Data/                 EF Core DbContext + 15 entity classes
├── Services/             Auth (JWT, OTP, LDAP), Email, Storage
├── Configuration/        Strongly-typed settings classes
└── DTOs/                 Request / response records per controller
```

### Domain events & messaging

Domain events are published with MassTransit's `IPublishEndpoint`:

| Event | Published when | Consumer (default: log + TODO) |
|---|---|---|
| `ExpenseSubmittedEvent` | Expense moves from draft → submitted | Notify managers, sync accounting |
| `ExpenseReviewedEvent` | Expense approved / rejected / reimbursed | Notify submitter, trigger reimbursement |
| `TravelApprovalRequestedEvent` | Traveler requests approval for a trip | Notify managers |
| `TravelApprovalDecidedEvent` | Manager approves / rejects approval | Notify traveler |
| `TripItineraryUpdatedEvent` | A trip's stops are replaced | — (no consumer yet) |

Set `RabbitMq__Enabled=false` (default) to run with an in-memory bus — events are still published and consumed in-process, no broker needed. Flip to `true` to go distributed.

Add new consumers in `Infrastructure/Messaging/Consumers/` and register them in `MassTransitExtensions.cs`.

## Docker

```bash
# Build (context is the api/ directory)
docker build -f Expenn.Api/Dockerfile -t expenn-api .

# Run — pass all required env vars at startup
docker run -p 5000:8080 \
  -e DATABASE_URL="postgresql://postgres:postgres@host.docker.internal:5432/expenn" \
  -e AUTH_SECRET="your-secret-min-32-chars" \
  -e APP_URL=http://localhost:3000 \
  -e MINIO_ENDPOINT=http://host.docker.internal:9000 \
  -e MINIO_ACCESS_KEY=expenn \
  -e MINIO_SECRET_KEY=your-minio-secret \
  -e AllowedHosts=localhost \
  expenn-api
```

The container runs as a non-root user (`dotnetuser`, UID 1001) and exposes port `8080`.  
Health check: `GET /health` — returns `200` when the server is ready.

## Connecting the web app

The web app reads `API_URL` from the root `.env` (for example `http://localhost:5000`).

```ts
// Server component (SSR)
import { apiClient } from '@/lib/api-client';
import { cookies } from 'next/headers';
const api = apiClient({ cookie: cookies().toString() });
const trips = await api.trips.list();

// Client component
import { api } from '@/lib/api-client';
const expenses = await api.expenses.list({ mine: true });
```

## Connecting the mobile app

Export this value when starting Expo:
```
EXPO_PUBLIC_API_URL=http://192.168.1.x:5000   # use LAN IP for physical devices
```

```ts
import { trips, auth } from '@/lib/api';
const result = await auth.sendOtp({ email: 'user@example.com' });
```
