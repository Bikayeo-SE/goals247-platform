# Goals247

A multi-language football platform: live scores, fixtures, standings, news, match predictions and livestream rooms, plus a separate portal for streamers.

## What is inside

| Part | Path | Stack |
|---|---|---|
| Public site | `MainApp/Frontend` | Angular 21 with server-side rendering, Tailwind CSS, SignalR client |
| Public API | `MainApp/Backend/Api` | ASP.NET Core (.NET 10), SignalR hubs, MongoDB, Redis |
| Crawler | `MainApp/Backend/Workers` | .NET background workers |
| Streamer portal | `StreamerPortal` | Angular and ASP.NET Core |
| Infrastructure | `terraform`, `infra/srs`, `.github/workflows` | Terraform (Tencent Cloud), SRS and coturn, GitHub Actions, Docker Compose |

## Main features

- **Live matches:** a realtime worker polls API-Football, keeps live state in Redis and pushes updates over SignalR. Match detail is pushed only for fixtures that have viewers.
- **Data crawler:** works through leagues and seasons by priority tier, records progress so it can resume, and handles API rate limits.
- **News:** ingests RSS sources per language, extracts article content and removes duplicates by normalised URL.
- **Predictions:** combines several signals into a match prediction.
- **Livestream rooms:** RTMP publishing through SRS or Tencent Cloud, with live comments.
- **Localisation and SEO:** English, Vietnamese, Chinese and Thai, with per-language URLs, meta tags and a sitemap.

## Architecture

```
            API-Football / RSS
                    |
                 Workers ------> MongoDB <------ Streamer portal API
                    |               |                    |
                  Redis <-------- Public API       Streamer portal UI
                                    |
                           REST + SignalR
                                    |
                           Angular SSR site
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

## Frontend build and tests

Use Node 22, the version in the Dockerfile.

```bash
cd MainApp/Frontend && npm ci && npm run build && npx ng test --watch=false
```

## Deployment

See [RAILWAY_DEPLOYMENT.md](RAILWAY_DEPLOYMENT.md) for Railway. The GitHub Actions workflows deploy to Tencent Cloud and only run when started by hand.
