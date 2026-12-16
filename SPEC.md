# AI Pulse — Technical Specification

> See [AGENTS.md](AGENTS.md) for the shared development instructions.

---

## 1. Vision

The AI world moves fast. New papers, tools, videos, podcasts, and debates emerge daily — scattered across HackerNews, YouTube, Spotify, and dozens of newsletters. There is no single place that shows you what the AI community is *actually* talking about **right now**, across all formats, ranked by real social momentum rather than all-time popularity.

**AI Pulse** solves this. The trending signal is: *what are people sharing and discussing in the last 7 days*, not what has the most lifetime views.

---

## 2. Technology Stack

| Concern | Choice |
|---|---|
| API | C# .NET 10 — ASP.NET Core Web API, minimal API style (`AiPulse.Api`) |
| Frontend | Blazor WASM (`AiPulse.Client`) |
| Database | SQLite via Entity Framework Core |
| Background Jobs | Hangfire with separate SQLite job storage (persists across restarts) |
| HTTP Client | `IHttpClientFactory` per named client |
| Testing | xUnit + Moq + FluentAssertions + bUnit + NetArchTest |
| API hosting | Oracle Cloud free-tier VM · Cloudflare Tunnel · systemd |
| Frontend hosting | Cloudflare Pages |
| CI/CD | GitHub Actions |

---

## 3. Architecture & Engineering Principles

### Layer Map

Core dependency direction: **Domain ← Application ← Infrastructure**. Presentation depends on the core contracts. The API host is the composition root and also references Infrastructure for registration and startup tasks.

```
AiPulse.Domain          # Pure models, enums — no dependencies
AiPulse.Application     # Use cases, interfaces, DTOs — references Domain only
AiPulse.Infrastructure  # Fetchers, EF Core, Hangfire — references Application
AiPulse.Api             # ASP.NET host and composition root — references Application and Infrastructure
AiPulse.Client          # Blazor WASM frontend — references Application + Domain
AiPulse.Tests           # All tests — xUnit + Moq + FluentAssertions
```

Project references and selected NetArchTest checks cover layer boundaries. API endpoint handlers use application queries. `Program.cs` wires Infrastructure and resolves the database, refresh job, and podcast cleanup.

### File Structure

```
AiPulse/
  AiPulse.Domain/
    Models/ContentItem.cs
    Models/TrendScore.cs
    Enums/ContentType.cs      # Video, Podcast, Article, Newsletter, ResearchPaper, Discussion, Tool, Repository
    Enums/SourceType.cs       # HackerNews, DevTo, GitHub, ProductHunt, Podcast, Reddit
  AiPulse.Application/
    Interfaces/
      ITrendFetcher.cs
      IContentRepository.cs
      ITrendingQuery.cs
    UseCases/
      GetTrendingItemsQuery.cs
      GetSourceItemsQuery.cs
    DTOs/TrendingItemDto.cs
    Services/
      TrendScoreCalculator.cs
      UrlClassifier.cs
  AiPulse.Infrastructure/
    Fetchers/
      HackerNewsFetcher.cs
      DevToFetcher.cs
      GitHubTrendingFetcher.cs
      ProductHuntFetcher.cs
      PodcastFetcher.cs
      RedditFetcher.cs          # refresh job fetcher using the configured Cloudflare Worker proxy
    Persistence/
      AppDbContext.cs
      ContentRepository.cs
      PodcastDescriptionCleanup.cs
    Jobs/
      TrendRefreshJob.cs
      TrendRefreshGate.cs
    Configuration/              # typed settings classes per source
    DependencyInjection.cs
  AiPulse.Api/
    Program.cs
    Api/
      TrendingEndpoints.cs      # GET /api/trending, GET /api/source/{name}
    Middleware/SecurityHeadersMiddleware.cs
    appsettings.json
  AiPulse.Client/
    Pages/
      Index.razor               # Row-based trending layout
      Source.razor              # Per-source view
    Components/
      TrendingRow.razor
      TrendingCard.razor
      SiteLogo.razor
    wwwroot/
      appsettings.json          # ApiBaseUrl
  AiPulse.Tests/
    Domain/
      TrendScoreCalculatorTests.cs
      UrlClassifierTests.cs
    Infrastructure/
      HackerNewsFetcherTests.cs
      DevToFetcherTests.cs
      GitHubTrendingFetcherTests.cs
      ProductHuntFetcherTests.cs
      PodcastFetcherTests.cs
      RedditFetcherTests.cs
      ContentRepositoryTests.cs
      TrendRefreshJobTests.cs
    Api/
      TrendingEndpointTests.cs
      SourceEndpointTests.cs
    Architecture/LayerBoundaryTests.cs
```

### SOLID

| Principle | How it applies |
|---|---|
| **S** Single Responsibility | Each fetcher fetches one source. `UrlClassifier` only classifies. `TrendScoreCalculator` only scores. |
| **O** Open/Closed | Add a source by implementing `ITrendFetcher` and registering it in DI. The refresh loop discovers fetchers through the interface. |
| **L** Liskov Substitution | The refresh job accepts any `ITrendFetcher`. Source-specific parsing and behavior are covered by individual fetcher tests. |
| **I** Interface Segregation | `ITrendFetcher` (fetch), `IContentRepository` (read/write), `ITrendingQuery` (read-only). No fat interfaces. |
| **D** Dependency Inversion | Inject service dependencies through constructors. Keep composition in `Program.cs` and Infrastructure DI registration. |

---

## 4. MoSCoW Prioritisation

### ✅ Must Have (complete)

- GitHub Actions CI/CD — `dotnet build` + `dotnet test` on PRs targeting `main`
- TrendScoreCalculator with 7-day decay window
- HackerNewsFetcher (topstories + beststories, AI keyword filter)
- DevToFetcher (AI tags)
- GitHubTrendingFetcher (AI keyword filter)
- ProductHuntFetcher
- PodcastFetcher (curated RSS feeds)
- RedditFetcher implemented and registered. Restoring reliable production ingestion is still pending.
- Standalone `UrlClassifier` with tested URL rules. Current fetchers assign content types directly.
- ContentRepository (EF Core + SQLite)
- TrendRefreshJob via Hangfire (every 6 hours, SQLite-backed)
- Public read-only API: `GET /api/trending`, `GET /api/source/{name}`
- Blazor WASM frontend — home rows by source and per-source pages
- API time-window filtering for the last 24 hours or seven days
- Rate limiting (shared fixed window of 60 requests per minute, 429 on breach)
- Security headers middleware (CSP, HSTS, X-Frame-Options, etc.)
- CORS locked to known frontend origins
- Automated tests for scoring, classification, fetchers, persistence, the API, frontend components, and selected architectural boundaries
- Deploy pipeline: GitHub Actions → Oracle Cloud VM (API) + Cloudflare Pages (frontend)
- Cloudflare Tunnel exposing API at `api.marlenhalvorsen.dev` while the API service binds to loopback

### 🔵 Should Have

- Restore Reddit ingestion in production; the integration is retained as technical debt.
- Keyword search across trending item titles
- Frontend time-window selector
- Health check endpoint: `GET /health`
- Broader structured observability. Refresh and startup failures already use `ILogger`.

### 🟡 Could Have

- RSS feed output of current trending items
- Dark / light mode toggle
- Trending sparkline chart (score over 7 days)
- OpenAPI / Swagger docs

### 🔴 Won't Have

- User accounts, login, or any authentication
- Personalisation or recommendation algorithms
- Paid tiers or paywalled features
- General-purpose third-party scraping. GitHub Trending already uses targeted parsing of its public HTML page.
- Native mobile apps
- Push notifications or email digests

---

## 5. Data Sources & Trending Signal

### Registered Sources

| Source | Fetcher | Notes |
|---|---|---|
| Reddit | `RedditFetcher` | Hot posts from five configured subreddits through a Cloudflare Worker. Stored as discussions. Known production ingestion failure. |
| Hacker News | `HackerNewsFetcher` | First 50 unique IDs across top stories then best stories by default. AI keyword match on titles. Stored as discussions. |
| DEV.to | `DevToFetcher` | Configured AI/ML tags, deduplicated by article ID. Positive reactions populate upvotes. |
| GitHub Trending | `GitHubTrendingFetcher` | Parses `/trending` HTML and matches AI keywords in owner/repository names and descriptions. Uses stars today as upvotes and the fetch time as `PostedAt`. |
| Product Hunt | `ProductHuntFetcher` | Token-authenticated GraphQL query for vote-ranked posts since midnight UTC. Stored as tools. The query has no AI-category filter. |
| Podcasts | `PodcastFetcher` | Curated RSS feeds such as Latent Space and Hard Fork. Upvotes and comments are zero. |

### Known Limitations

| Source | Status | Reason |
|---|---|---|
| Reddit | Ingestion currently does not work in production; hidden from the sidebar | `RedditFetcher` is implemented and registered in the refresh job, using the configured Cloudflare Worker proxy at `https://reddit-proxy.marlenhalvorsen.workers.dev`. The integration is intentionally retained as technical debt. |

### TrendScore Formula

```
TrendScore = (upvotes × 0.6) + (comments × 0.3) + (recency_boost × 0.1)
```

- `recency_boost = 1 - max(0, ageInDays) / 7` for items younger than seven days. The entire score becomes zero at age seven days. The recency bonus is the only term that declines before the cutoff.
- The repository filters by `PostedAt` strictly after the selected cutoff and by any requested source or content type. It drops nonpositive scores, sorts descending, and applies the limit. The calculation is shared in `TrendScoreCalculator`.

### Refresh lifecycle
- Hangfire is the only recurring ingestion scheduler and runs `TrendRefreshJob` every six hours. The API also triggers a refresh on startup in all environments.
- Both triggers share a gate within each API host. A run that overlaps a refresh waits, then runs with its own scope. This avoids duplicate simultaneous fetches and competing writes to SQLite from these two triggers.
- The job logs each source failure and completes if any source fetches and persists successfully, including an empty result. If no source succeeds or no fetchers are registered, the job throws so Hangfire can record the failure and retry.
- The gate is local to the API host. Separate API processes sharing the same databases can still overlap. The independent startup podcast cleanup can also write while a refresh is running.
- The startup launcher catches and logs exceptions from the full refresh. The separate podcast cleanup fetches episodes and only replaces the cached podcast rows inside a transaction when it has results.
- The job counts successful method calls. A fetcher can return an empty result after upstream failures, such as when every podcast feed responds with an HTTP failure, or when Product Hunt returns a payload without post data. Persistence failures can also affect subsequent sources because they share one scoped EF Core context.

---

## 6. API Contract

### `GET /api/trending`

Query parameters:
- `type` (optional) — `video`, `podcast`, `article`, `newsletter`, `research`, `discussion`
- `limit` (optional, default 10, clamped to 1–50)
- `window` (optional, default `week`) — exact `day` selects 24 hours. Other values select seven days.

Unrecognized `type` values use the unfiltered query. Without a type filter, the limit applies per content type, with separate Reddit and Hacker News selections for discussions. The response groups selected items by source label and does not apply a second global sort. With a type filter the limit applies to the whole selection. On this endpoint both row and item `contentType` fields carry the source row label. The source endpoint uses the actual item type instead.

Response shape:
```json
{
  "generatedAt": "2026-04-18T10:00:00Z",
  "rows": [
    {
      "contentType": "Podcast",
      "items": [
        {
          "id": "podcast_latent_space_ep42",
          "title": "The GPT-5 episode",
          "url": "https://www.latent.space/p/gpt5",
          "sourceName": "Latent Space",
          "trendScore": 0.08511904761904762,
          "upvotes": 0,
          "commentCount": 0,
          "postedAt": "2026-04-17T09:00:00Z",
          "contentType": "Podcast"
        }
      ]
    }
  ]
}
```

### `GET /api/source/{sourceName}`

Returns trending items filtered to a single source. Source names are case-insensitive.

- `sourceName`: `HackerNews`, `DevTo`, `GitHub`, `ProductHunt`, `Podcast`, `Reddit`
- Query parameters: `limit` (default 20, clamped to 1–50) and `window` (default `week`, exact `day` selects 24 hours).
- Returns `generatedAt`, `source`, and `items` ordered by descending trend score. Reddit remains queryable even though the sidebar hides it.

The API exposes no manual ingestion endpoint on this branch. The former GitHub Actions ingestion workflow and its shared-secret configuration have been removed.

---

## 7. Hosting & Deployment

### Production Architecture

```
Browser → Cloudflare Pages (marlenhalvorsen.dev)
               ↓ HTTPS API calls to api.marlenhalvorsen.dev
         Cloudflare Tunnel → Oracle Cloud VM → AiPulse.Api (systemd, port 5000)
                                                     ↓
                                               SQLite + Hangfire (SQLite-backed)
```

On pushes to `main`, GitHub Actions publishes `AiPulse.Client` with
`dotnet publish AiPulse.Client -c Release -o publish`, verifies `index.html` and
`_framework/blazor.webassembly.js` under `publish/wwwroot`, and uploads that
directory to the `ai-pulse` Cloudflare Pages project on branch `main` using
Wrangler `4.158.0` on Node.js `22`. The workflow uses `CLOUDFLARE_API_TOKEN` and
`CLOUDFLARE_ACCOUNT_ID`.

The API is published as a framework-dependent ASP.NET Core 8 app and requires
`aspnetcore-runtime-8.0` on the VM. The API workflow uploads the release to
`/opt/ai-pulse/staging` and installs
`/etc/systemd/system/ai-pulse-api.service.d/storage.conf`. The drop-in selects
`Production` and sets `StateDirectory=ai-pulse` with mode `0750`. The workflow
stops `ai-pulse-api`, replaces `/opt/ai-pulse/app` with the staged release, starts
the service, and checks that systemd reports it active. This checks service state,
not HTTP availability or end-to-end ingestion. An existing `ai-pulse-api` service
and sudo access for the SSH deploy user are required.

`AiPulse.Api/appsettings.Production.json` puts the application and Hangfire databases
at `/var/lib/ai-pulse/aipulse.db` and `/var/lib/ai-pulse/hangfire.db`. These files
survive app-directory replacement. The move to persistent storage intentionally
starts with fresh databases in `/var/lib/ai-pulse/`. Previous SQLite data from
`/opt/ai-pulse/app` is not migrated by design; the deployment replaces that app
directory.
Local development uses the relative filenames `aipulse.db` and `hangfire.db`.
Hangfire receives the `DataSource` filename parsed from its connection string.

The repository also contains a Dockerfile for packaging the API. The current deployment workflows publish to the VM and Cloudflare Pages directly.

### GitHub Actions Workflows

| Workflow | Trigger | Action |
|---|---|---|
| `ci.yml` | Push to `main` or `feature/**`, or PR targeting `main` | Restores, builds, and tests in Release |
| `tests.yml` | Push to `main` or `feature/**`, or PR targeting `main` | Restores, builds, and runs the full test suite in Release |
| `deploy-api.yml` | Push to `main` | Publishes and stages the API, installs the systemd storage drop-in, swaps the release, and checks service state |
| `deploy.yml` | Push to `main` | Publishes the Blazor client, checks the static output, and deploys it to Cloudflare Pages with Wrangler |
| `diagnose-api.yml` | Manual | Reports API service state, redacted journal diagnostics, and SQLite directory metadata and database-file existence |

### Environment Variables (VM)

| Variable | Purpose |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ASPNETCORE_URLS` | `http://localhost:5000` |
| `ProductHunt__DeveloperToken` | Product Hunt Developer API token (required for startup) |
| `ConnectionStrings__DefaultConnection` | Optional SQLite connection-string override. Production default is `DataSource=/var/lib/ai-pulse/aipulse.db`. |
| `ConnectionStrings__HangfireConnection` | Optional SQLite connection-string override. Production default is `DataSource=/var/lib/ai-pulse/hangfire.db`. |

Set these variables in the API service environment on the VM. The API validates
`ProductHunt__DeveloperToken` at startup. Connection-string environment overrides
take precedence over JSON configuration; use an absolute SQLite `DataSource` under
`/var/lib/ai-pulse/` for each override.

---

## 8. Privacy & Security

### Application privacy requirements

- Never sets any identifying cookie
- Never loads third-party analytics scripts
- Never logs IP addresses
- Never stores information about who visited or clicked

### Security Headers

`SecurityHeadersMiddleware` sets these headers on API responses. Hosting and proxy headers are outside the middleware's control:

```
Content-Security-Policy:   default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: i.ytimg.com; frame-ancestors 'none'
X-Frame-Options:           DENY
X-Content-Type-Options:    nosniff
Referrer-Policy:           no-referrer
Permissions-Policy:        camera=(), microphone=(), geolocation=()
Strict-Transport-Security: max-age=63072000; includeSubDomains
Server header:             Removed entirely
```

### Other Security Controls

- **CORS**: `AllowedOrigins` in config — locked to `localhost:5243`, `ai-pulse-70n.pages.dev`, `marlenhalvorsen.dev`, `www.marlenhalvorsen.dev`
- **Rate limiting**: Fixed window, shared 60 req/min budget across both read endpoints; `429 Too Many Requests` on breach
- **Data access**: Read and upsert paths use EF Core. Startup podcast cleanup currently uses a fixed SQL DELETE with no user input inside its cache replacement transaction.

---

*AI Pulse — Free. Open. No login. No tracking. Just the AI conversation happening right now.*
