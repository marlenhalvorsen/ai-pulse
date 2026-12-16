# AI Pulse

[![CI](https://github.com/marlenhalvorsen/ai-pulse/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/marlenhalvorsen/ai-pulse/actions/workflows/ci.yml)
[![Tests](https://github.com/marlenhalvorsen/ai-pulse/actions/workflows/tests.yml/badge.svg?branch=main)](https://github.com/marlenhalvorsen/ai-pulse/actions/workflows/tests.yml)

> **Live at [marlenhalvorsen.dev](https://marlenhalvorsen.dev)**

> ⚠️ **Under active development.** This project is being built in public with Claude Code and OpenAI Codex. Expect breaking changes.

> **What the AI world is talking about right now.**

---
## Product Preview
<img width="1775" height="922" alt="image" src="https://github.com/user-attachments/assets/bab7451b-61d2-4302-b0c6-4ee45849722d" />


## My Role

I designed the layered architecture, wrote CLAUDE.md as an architectural contract
governing Claude Code's behaviour, defined the MoSCoW priorities, built the skills
pipeline (write-tests → implement → review → pr → docs), and reviewed every PR
before merge.

See [AGENTS.md](AGENTS.md) for the shared development instructions.

---
### AI-Assisted Development

AI Pulse started as an experiment in building software with Claude Code. I defined the architecture, specifications, and development workflow, while Claude Code handled much of the implementation.

As the project evolved, I also began using OpenAI Codex for maintenance, infrastructure improvements, and documentation updates, including changes to database persistence and deployment configuration.

The tools may change, but my role remains the same: making architectural decisions, reviewing changes, and taking responsibility for what gets merged and deployed.

## Reflections

`RedditFetcher` is implemented and registered in the refresh job, using the
configured Cloudflare Worker proxy. Reddit ingestion currently does not work in
production. The integration is intentionally retained as technical debt, and
Reddit is hidden from the sidebar.

Looking back, the layered architecture is arguably over-engineered for a project of this size. For a solo hobby project with a handful of data sources, a simpler structure would have been sufficient. But the architecture was chosen deliberately — to practice designing a system that can grow, and to give the TDD pipeline a meaningful structure to enforce. The tradeoff was worth it for the learning, but I would reach for something leaner in a purely production-first context.

Building with Claude Code clarified something quickly: the quality of the output
is a direct function of the quality of the specification. Vague input produces
vague code. Writing CLAUDE.md as a strict architectural contract — not just a
prompt — was the most important thing I did.

---


## About this project

The AI world moves fast. New papers, tools, videos, and debates emerge daily — scattered across HackerNews, YouTube, Spotify, and dozens of newsletters. There is no single place that shows you what the AI community is *actually* talking about right now, ranked by real momentum rather than all-time popularity. **Trending means trending this week** — not what has the most lifetime views.

AI Pulse is a free, read-only platform for discovering AI discussions, articles, tools, repositories, and podcast episodes. Everyone sees the same ranking for a given feed and time window. The site has no login or behavioral tracking.

It is also an experiment in agentic coding. Claude Code and OpenAI Codex implement changes. I define the architecture, review every pull request, and decide what gets merged.

---

## Engineering Methodology

Every feature follows the same disciplined pipeline — no exceptions.

### Source-of-truth documents

| Document | Purpose |
|---|---|
| [`AGENTS.md`](AGENTS.md) | Shared engineering rules, workflow, and security constraints. Claude Code loads them through [`CLAUDE.md`](CLAUDE.md). |
| [`SPEC.md`](SPEC.md) | Full technical specification: stack, layer map, API contract, MoSCoW priorities, hosting architecture |

Both agents follow the same TDD rules, SOLID and DRY principles, layer boundaries, Git workflow, and security constraints.

### TDD pipeline via shared skills

Each feature moves through a fixed sequence of focused, single-purpose skills:

```
/pipeline feature: {description}
    └── /write-tests    → writes failing xUnit tests — no production code yet
    └── /implement      → implements only enough to make the tests pass
    └── /review         → self-reviews the diff for quality, coverage, and regressions
    └── /open-pr        → pushes the branch, opens the PR, and stops
    └── /docs           → updates README.md and SPEC.md to reflect the merged feature
```

No production code is written before a failing test exists. The pipeline enforces the same sequence for both agents. A human reviews and approves every PR before it merges to `main`.

### How this prevents breaking changes

| Safeguard | What it catches |
|---|---|
| TDD — red before green | Regressions and incorrect implementations before they ship |
| Focused single-purpose skills | Scope creep and accidental bundling of unrelated changes |
| One feature = one branch = one PR | Unreviewed changes reaching `main` |
| Human PR review | Anything the automated checks miss |

Passing tests, CI checks, architectural review, and human approval are required by the development workflow.

---

## How It Works

1. Hangfire refreshes six registered sources every six hours, and the API also refreshes on startup. The sources are Reddit, Hacker News, Product Hunt, DEV.to, GitHub Trending, and curated podcast RSS feeds. Reddit ingestion has a known production failure.
2. Each fetcher selects and labels its own content. Hacker News and GitHub Trending use AI keywords, DEV.to uses tags, and Product Hunt queries vote-ranked posts since midnight UTC.
3. The API defaults to a seven-day window and also supports a 24-hour window. Its shared score weights votes or equivalent reactions at 0.6, comments at 0.3, and a recency bonus that declines over seven days from 0.1 to zero. Items at least seven days old score zero.
4. The home page shows source rows in a fixed order. The API ranks candidates by score before applying limits, and source pages rank their results by score. The sidebar hides Reddit.

---

## Tech Stack

| Concern | Choice |
|---|---|
| API | C# .NET 10 — ASP.NET Core Web API (`AiPulse.Api`) |
| Frontend | Blazor WASM (`AiPulse.Client`) |
| Database | SQLite via Entity Framework Core |
| Background Jobs | Hangfire (SQLite storage) |
| Testing | xUnit + Moq + FluentAssertions + bUnit + NetArchTest |
| API hosting | Oracle Cloud free-tier VM + Cloudflare Tunnel |
| Frontend hosting | Cloudflare Pages |

---

## Running Locally

```bash
# Clone the repo
git clone git@github.com:marlenhalvorsen/ai-pulse.git
cd ai-pulse

# Set ProductHunt__DeveloperToken in your shell or supply ProductHunt:DeveloperToken
# in the ignored AiPulse.Api/appsettings.Development.json before starting the API.
dotnet run --project AiPulse.Api --launch-profile http

# Run tests
dotnet test
```

The API runs at `http://localhost:5293`. For a local frontend, set `ApiBaseUrl` to `http://localhost:5293` in `AiPulse.Client/wwwroot/appsettings.Development.json` and run `dotnet run --project AiPulse.Client --launch-profile http`. The client runs at `http://localhost:5243`. Its checked-in configuration points to the production API.

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download)

---

## Production Deployment

The production endpoints are:

| Component | Platform | URL | How |
|---|---|---|---|
| `AiPulse.Api` | Oracle Cloud VM (free tier) | `https://api.marlenhalvorsen.dev` | GitHub Actions → SSH → systemd |
| `AiPulse.Client` | Cloudflare Pages | `https://marlenhalvorsen.dev` | GitHub Actions → Wrangler CLI |

### Architecture

```
Browser → Cloudflare Pages (static WASM files)
               ↓ API calls to api.marlenhalvorsen.dev
         Cloudflare Tunnel → Oracle Cloud VM → AiPulse.Api (systemd, port 5000)
                                                     ↓
                                               SQLite + Hangfire
```

Cloudflare Pages serves the Blazor WASM client. The public API routes through Cloudflare Tunnel to the loopback-bound service on the Oracle Cloud VM. The API deployment workflow also requires SSH access to the VM.

The frontend workflow publishes with `dotnet publish AiPulse.Client -c Release -o publish` and deploys `publish/wwwroot` to the existing `ai-pulse` Cloudflare Pages project using Wrangler.

Production deployments are managed through GitHub Actions, with `main` as the production branch. Cloudflare Pages deployment in this repository uses Wrangler.

### GitHub Actions workflows

| Workflow | Trigger | What it does |
|---|---|---|
| `ci.yml` | Push to `main` or `feature/**`, or PR targeting `main` | Restores, builds, and tests in Release |
| `tests.yml` | Push to `main` or `feature/**`, or PR targeting `main` | Restores, builds, and runs the full test suite in Release |
| `deploy-api.yml` | Push to `main` | Publishes and stages the API, installs the systemd storage drop-in, swaps the release, and checks service state |
| `deploy.yml` | Push to `main` | Publishes the Blazor client, checks the static output, and deploys it to Cloudflare Pages with Wrangler |
| `diagnose-api.yml` | Manual | Reports API service state, redacted journal diagnostics, and SQLite directory metadata and database-file existence |

Hangfire schedules ingestion every six hours. The API also triggers a refresh on startup and logs startup refresh failures. A shared gate runs one full refresh at a time in each API host. Scheduled runs fail for Hangfire to retry when every source fails or no fetchers are registered. The API exposes only read endpoints. The API deployment checks systemd service state. Check refresh logs and the read API to verify ingestion after deployment.

### Repository secrets

| Secret | Used by | Description |
|---|---|---|
| `ORACLE_HOST` | `deploy-api.yml`, `diagnose-api.yml` | VM public IP |
| `ORACLE_USER` | `deploy-api.yml`, `diagnose-api.yml` | SSH user |
| `ORACLE_SSH_KEY` | `deploy-api.yml`, `diagnose-api.yml` | Private key (PEM) |
| `CLOUDFLARE_API_TOKEN` | `deploy.yml` | Pages edit permissions |
| `CLOUDFLARE_ACCOUNT_ID` | `deploy.yml` | Cloudflare account ID |

Set `ProductHunt__DeveloperToken` in the API service environment on the VM. The API validates it at startup.

### VM setup (one-time)

```bash
# Install the ASP.NET Core 8 runtime (framework-dependent API deployment)
sudo apt install -y aspnetcore-runtime-8.0

# Create app directory
sudo mkdir -p /opt/ai-pulse/app

# Create systemd service
sudo tee /etc/systemd/system/ai-pulse-api.service <<EOF
[Unit]
Description=AI Pulse API
After=network.target

[Service]
WorkingDirectory=/opt/ai-pulse/app
ExecStart=/usr/bin/dotnet /opt/ai-pulse/app/AiPulse.Api.dll
Restart=always
RestartSec=10
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://localhost:5000
Environment=ProductHunt__DeveloperToken=<your-producthunt-token>
StateDirectory=ai-pulse
StateDirectoryMode=0750

[Install]
WantedBy=multi-user.target
EOF

sudo systemctl enable --now ai-pulse-api

# Cloudflare Tunnel (exposes the API at api.marlenhalvorsen.dev)
# cloudflared tunnel login
# cloudflared tunnel create ai-pulse
# cloudflared tunnel route dns ai-pulse api.marlenhalvorsen.dev
# cloudflared tunnel run ai-pulse
```

### Persistent production databases

`appsettings.Production.json` stores the application database at
`/var/lib/ai-pulse/aipulse.db` and the Hangfire database at
`/var/lib/ai-pulse/hangfire.db`. Local development keeps the existing relative paths.

The API deployment workflow installs a systemd drop-in that selects the Production
environment and sets `StateDirectory=ai-pulse` with mode `0750`. On service startup,
systemd creates `/var/lib/ai-pulse/` and assigns ownership to the service's configured
user and group (root for the unit above). The directory survives service restarts
and replacement of `/opt/ai-pulse/app`.

The move to persistent storage intentionally starts with fresh databases in
`/var/lib/ai-pulse/`. Previous SQLite data from `/opt/ai-pulse/app` is not migrated
by design; the deployment replaces that app directory. The workflow requires an
existing `ai-pulse-api` service and sudo access for the SSH deploy user.

If `ConnectionStrings__DefaultConnection` or `ConnectionStrings__HangfireConnection`
is set in the service environment, it overrides the corresponding JSON connection
string. Use a SQLite connection string with an absolute `DataSource` under
`/var/lib/ai-pulse/`. Hangfire receives the `DataSource` filename parsed from its
connection string.

---

## Run the API in Docker

The image runs the ASP.NET Core API and its Hangfire worker in the same process.
Build it from the repository root with Docker Desktop set to Linux containers.

### Local Windows test with PowerShell

Create a fresh named volume for each test. The API listens on port 10000 in the
container and is published only on the Windows loopback interface.

```powershell
docker build --tag ai-pulse-api:local .
$volume = "ai-pulse-test-$([guid]::NewGuid().ToString('N'))"
docker volume create $volume
$token = Read-Host 'Product Hunt developer token' -AsSecureString
$env:ProductHunt__DeveloperToken = [System.Net.NetworkCredential]::new('', $token).Password
Remove-Variable token

function Start-AiPulseTestContainer {
    docker run --detach --name ai-pulse-api-test --publish 127.0.0.1:10000:10000 `
        --mount "type=volume,source=$volume,target=/var/lib/ai-pulse" `
        --env ProductHunt__DeveloperToken `
        --env 'ConnectionStrings__DefaultConnection=DataSource=/var/lib/ai-pulse/aipulse.db' `
        --env 'ConnectionStrings__HangfireConnection=DataSource=/var/lib/ai-pulse/hangfire.db' `
        ai-pulse-api:local
}

Start-AiPulseTestContainer
```

Once the API is listening, check for HTTP 200 and record both database inode
numbers. Stop and remove the container, then start a replacement using the same
volume. Check for HTTP 200 and matching inode numbers after it starts.

```powershell
(Invoke-WebRequest -UseBasicParsing http://127.0.0.1:10000/api/trending).StatusCode
$databasePaths = @('/var/lib/ai-pulse/aipulse.db', '/var/lib/ai-pulse/hangfire.db')
docker exec ai-pulse-api-test stat -c '%i %n' @databasePaths

docker stop ai-pulse-api-test
docker rm ai-pulse-api-test
Start-AiPulseTestContainer

# Wait for the replacement API to listen before running these checks.
(Invoke-WebRequest -UseBasicParsing http://127.0.0.1:10000/api/trending).StatusCode
docker exec ai-pulse-api-test stat -c '%i %n' @databasePaths
```

After testing, stop and remove `ai-pulse-api-test` and clear the token with
`Remove-Item Env:ProductHunt__DeveloperToken`. To discard the test data, run
`docker volume rm $volume`.

### Oracle VM bind mount

For a future cutover, make the API image available on the VM and use the VM's
existing `/var/lib/ai-pulse` directory as the bind-mount source. SQLite needs
write access to the directory for journal files and to any existing database
and journal files. Run the preflight with the same image and
effective user as the API container. If you supply a `--user` override, pass it
to both commands.

```bash
docker run --rm --entrypoint sh \
  --mount type=bind,source=/var/lib/ai-pulse,target=/var/lib/ai-pulse \
  ai-pulse-api:local -ec '
    id
    cd /var/lib/ai-pulse
    probe=$(mktemp .write-check.XXXXXX)
    rm "$probe"
    for file in aipulse.db hangfire.db aipulse.db-* hangfire.db-*; do
      if [ -e "$file" ]; then
        test -r "$file" && test -w "$file" || { echo "Check permissions: $file" >&2; exit 1; }
      fi
    done
  '
```

If the preflight fails, check the directory and database ownership and mode on
the VM against the UID and GID printed by `id`. At cutover, stop the systemd
service and confirm it is inactive before opening the same databases with the
container. Export the Product Hunt token in the shell that starts Docker.

```bash
sudo systemctl stop ai-pulse-api || exit 1
test "$(sudo systemctl show ai-pulse-api --property=ActiveState --value)" = inactive || exit 1

read -rsp 'Product Hunt developer token: ' ProductHunt__DeveloperToken
printf '\n'
export ProductHunt__DeveloperToken
docker run --detach --name ai-pulse-api --publish 127.0.0.1:5000:10000 \
  --mount type=bind,source=/var/lib/ai-pulse,target=/var/lib/ai-pulse \
  --env ProductHunt__DeveloperToken \
  --env 'ConnectionStrings__DefaultConnection=DataSource=/var/lib/ai-pulse/aipulse.db' \
  --env 'ConnectionStrings__HangfireConnection=DataSource=/var/lib/ai-pulse/hangfire.db' \
  ai-pulse-api:local
unset ProductHunt__DeveloperToken
```

## Contributing

Contributions are welcome. Please follow the project's Git workflow:

**Branch strategy:**
- Never commit directly to `main`
- Create a feature branch: `feature/your-feature-name`
- One feature per branch, one PR per feature

**Commit messages — semantic commits only:**
```
feat: add RSS feed output
fix: correct decay calculation for old items
test: add edge cases for UrlClassifier
chore: update Hangfire dependency
```

Open a PR against `main` and describe what you built and what tests cover it.

---

## Privacy

The application has no login, session cookies, analytics scripts, or application-level visitor tracking. Cloudflare, the VM, and linked external sites are outside the application's privacy controls.

---

## License

This checkout does not contain a license file. The intended license needs confirmation from the maintainer.

---

*Built in public. Powered by curiosity.*
