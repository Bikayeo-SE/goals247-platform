# Goals247 Football Platform

A multi-language football platform: live scores, fixtures, standings, news, match predictions and livestream rooms, plus a separate portal for streamers.

## What is inside

| Part | Path | Stack |
|---|---|---|
| Public site | `MainApp/Frontend` | Angular 21 with server-side rendering, Tailwind CSS, SignalR client |
| Public API | `MainApp/Backend/Api` | ASP.NET Core (.NET 10), SignalR hubs, MongoDB, Redis |
| Crawler | `MainApp/Backend/Workers` | .NET background workers |
| Streamer portal | `StreamerPortal` | Angular 21, ASP.NET Core (.NET 10), MongoDB |
| Infrastructure | `terraform`, `infra/srs`, `.github/workflows` | Terraform (Tencent Cloud), SRS and coturn, GitHub Actions, Docker Compose |

## Main features

- **Live matches:** a realtime worker polls API-Football, keeps live state in Redis and pushes updates over SignalR. Match detail is pushed only for fixtures that have viewers.
- **Data crawler:** works through leagues and seasons by priority tier, records progress so it can resume, and handles API rate limits.
- **News:** ingests RSS sources per language, extracts article content and removes duplicates by normalised URL.
- **Predictions:** combines bookmaker odds with API-Football predictions into win, draw and loss probabilities. Likely scores come from the odds, or from a Poisson distribution when the odds have none.
- **Livestream rooms:** RTMP publishing through SRS or Tencent Cloud, with live comments.
- **Localisation and SEO:** English, Vietnamese, Chinese and Thai, with per-language URLs, meta tags and a sitemap.

## Architecture

```mermaid
flowchart LR
    F[API-Football] --> W[Workers]
    N[RSS feeds] --> W
    W --> M[(MongoDB)]
    W <--> R[(Redis)]
    M <--> A[Public API]
    R <--> A
    A -->|REST + SignalR| S[Angular SSR site]
    U[Streamer portal UI] --> P[Streamer portal API]
    P --> M
    P --> A
```

The backend follows a layered structure: `Domain`, `Application`, `Infrastructure`, `Api` and `Workers`.

## Run locally

Requires Docker.

```bash
cp MainApp/Backend/.env.example .env   # then fill in your own values
docker compose up -d --build
```

- Public site: http://localhost
- Streamer portal: http://localhost:81
- API: http://localhost:5250

You need your own [API-Football](https://www.api-football.com/) key. No real credentials are stored in this repository.

## Build and test

Backend tests need the .NET 10 SDK. They use stand-in repositories, so no database or API key is needed.

```bash
dotnet test MainApp/Backend/Tests
```

The frontend uses Node 22, the version in the Dockerfile.

```bash
cd MainApp/Frontend && npm ci && npm run build && npx ng test --watch=false
```

## Known limits

- Automated tests cover only part of the code: predictions, the World Cup pages and news digest on the backend, and very little of the frontend.

## Deployment

See [RAILWAY_DEPLOYMENT.md](RAILWAY_DEPLOYMENT.md) for Railway. The GitHub Actions workflows deploy to Tencent Cloud and only run when started by hand.
