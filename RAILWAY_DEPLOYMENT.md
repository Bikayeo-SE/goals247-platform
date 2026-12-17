# Deploying Goals247 (full stack) to Railway.app

## Architecture overview

```
┌───────────────────────────────────────────────────────┐
│                    Railway Project                     │
│                                                       │
│  ┌──────────────┐  ┌──────────────┐                   │
│  │   MongoDB    │  │    Redis     │  ← Plugins        │
│  │   Plugin     │  │   Plugin     │                   │
│  └──────┬───────┘  └──────┬───────┘                   │
│         │ MONGODB_URL     │ REDIS_URL (auto-inject)   │
│         ▼                 ▼                           │
│  ┌──────────────┐  ┌──────────────┐                   │
│  │ mainapp-     │  │ streamer-    │                   │
│  │ backend      │  │ portal       │  ← Backend APIs   │
│  │ (port 8080)  │  │ backend      │                   │
│  └──────┬───────┘  └──────┬───────┘                   │
│         │ BACKEND_HOST    │ BACKEND_HOST              │
│         ▼                 ▼                           │
│  ┌──────────────┐  ┌──────────────┐                   │
│  │ mainapp-     │  │ streamer-    │  ← Frontends      │
│  │ frontend     │  │ portal       │  (Nginx port 80)  │
│  │ (port 80)    │  │ frontend     │                   │
│  └──────────────┘  └──────────────┘                   │
└───────────────────────────────────────────────────────┘
```

## Before you deploy

- A GitHub account with the project source
- A Railway.app account (Hobby plan: $5/month)
- The required API keys (ApiFootball, TencentCloud)

---

## Step 1: Push the latest code to GitHub

```bash
git add .
git commit -m "railway: fullstack deploy config"
git push
```

---

## Step 2: Add the MongoDB & Redis plugins

1. Open the Railway Dashboard → select the project
2. Click **"+ New"** → **Database** → **MongoDB**
3. Click **"+ New"** → **Database** → **Redis**

> The plugins inject `MONGODB_URL` and `REDIS_URL` into every service.

---

## Step 3: Set environment variables (project-level shared variables)

In the project's **Variables** tab, add these **Shared** variables (used by every service):

| Variable | Value | Notes |
|----------|---------|---------|
| `Auth__Jwt__Secret` | `<random-64-bytes>` | JWT signing key (≥32 bytes) |
| `Admin__ApiKey` | `<random-admin-key>` | Admin API key |
| `ApiFootball__ApiKey` | `<your-api-football-key>` | API-Football key (use your own) |
| `MongoDbSettings__DatabaseName` | `mainapp` | Database name |
| `TencentCloud__PushDomain` | `push.example.com` | Tencent push domain |
| `TencentCloud__PlayDomain` | `play.example.com` | Tencent play domain |
| `TencentCloud__PushKey` | `CHANGE_ME_TENCENT_KEY` | Tencent push key |
| `TencentCloud__PlayKey` | `CHANGE_ME_TENCENT_KEY` | Tencent play key |
| `TencentCloud__WebhookToken` | (your token) | Tencent webhook token |

---

## Step 4: Deploy the 4 services

### Service 1: mainapp-backend

Config file: `railway.json` in the root folder.
Railway picks this file up automatically.

### Service 2: mainapp-frontend

1. In the Railway Dashboard → click **"+ New"** → **"Deploy from GitHub"**
2. Select the same repository
3. Open the new service's Settings:
   - **Config as Code path**: `/MainApp/Frontend/railway.json`
4. Open the **Variables** tab → add:
   - `BACKEND_HOST` = **Reference** → `mainapp-backend` → `RAILWAY_PRIVATE_DOMAIN` → append `:8080`
     > Example: `abc123.railway.internal:8080`

### Service 3: streamerportal-backend

1. Click **"+ New"** → **"Deploy from GitHub"** → select the same repo
2. Settings:
   - **Config as Code path**: `/StreamerPortal/Backend/Api/railway.json`
3. **Variables** tab → add a service-level variable:
   - `DatabaseName` = `streamerPortal`

### Service 4: streamerportal-frontend

1. Click **"+ New"** → **"Deploy from GitHub"** → select the same repo
2. Settings:
   - **Config as Code path**: `/StreamerPortal/Frontend/railway.json`
3. **Variables** tab → add:
   - `BACKEND_HOST` = **Reference** → `streamerportal-backend` → `RAILWAY_PRIVATE_DOMAIN` → append `:8080`
     > Example: `def456.railway.internal:8080`

---

## Step 5: Create public domains for the frontends

After the deploy, open each frontend service → Settings → **Generate Domain**:

| Service | Domain |
|---------|--------|
| mainapp-frontend | `https://xxx.up.railway.app` |
| streamerportal-frontend | `https://yyy.up.railway.app` |

> The backends do not need a public domain (the frontends proxy /api/ over the internal network).

---

## Step 6: Check

1. Open `https://xxx.up.railway.app` → the MainApp UI appears
2. Open `https://yyy.up.railway.app` → the StreamerPortal UI appears
3. Open `https://xxx.up.railway.app/swagger` → Swagger API docs

---

## Services overview

| Service | Port | Dockerfile | Config |
|---------|:----:|-----------|--------|
| mainapp-backend | 8080 | `MainApp/Backend/Api/Dockerfile` | `./railway.json` |
| mainapp-frontend | 80 | `MainApp/Frontend/Dockerfile` | `MainApp/Frontend/railway.json` |
| streamerportal-backend | 8080 | `StreamerPortal/Backend/Api/Dockerfile` | `StreamerPortal/Backend/Api/railway.json` |
| streamerportal-frontend | 80 | `StreamerPortal/Frontend/Dockerfile` | `StreamerPortal/Frontend/railway.json` |
| mongodb (plugin) | 27017 | Railway managed | - |
| redis (plugin) | 6379 | Railway managed | - |

---

## Troubleshooting

| Error | Cause | Fix |
|-----|------------|----------|
| MongoDB connection string not set | MONGODB_URL is not referenced | Reference the variable from the MongoDB plugin in the backend service |
| Redis connection failed | REDIS_URL is not referenced | Reference the variable from the Redis plugin |
| Frontend 502 Bad Gateway | Wrong BACKEND_HOST | Check that RAILWAY_PRIVATE_DOMAIN references the right service |
| JWT Secret too short | Auth__Jwt__Secret is not set | Set the shared variable Auth__Jwt__Secret (≥ 32 bytes) |

---

## Local development

```bash
# Copy .env.example
cp MainApp/Backend/.env.example MainApp/Backend/.env

# Edit .env with your own values

# Start docker-compose
docker-compose up -d

# Open:
# MainApp:   http://localhost:80
# Streamer:  http://localhost:81
# API docs:  http://localhost:5250/swagger
```
