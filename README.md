# InfoJoy (IJUI)

A full-stack application with an ASP.NET Core API (`InfoJoy.Api`) and a Next.js frontend (`next-app`), backed by SQL Server, Redis, Elasticsearch, and MailHog.

---

## Table of Contents

- [Prerequisites](#prerequisites)
- [Project Structure](#project-structure)
- [Option A — Run with Docker](#option-a--run-with-docker)
  - [1. Local / Default](#1-local--default)
  - [2. GitHub Codespaces](#2-github-codespaces)
  - [3. Production](#3-production)
  - [Useful Docker Commands](#useful-docker-commands)
- [Option B — Run without Docker](#option-b--run-without-docker)
  - [1. Start Infrastructure](#1-start-infrastructure-sql-server-redis-elasticsearch-mailhog)
  - [2. Run the API](#2-run-the-api-infojoyapi)
  - [3. Run the Frontend](#3-run-the-frontend-next-app)
- [Environment Variables Reference](#environment-variables-reference)
- [Service URLs](#service-urls)
- [Troubleshooting](#troubleshooting)

---

## Prerequisites

### For Docker

| Tool | Minimum version | Install |
|------|----------------|---------|
| Docker Desktop (or Docker Engine + Compose plugin) | Docker 24+, Compose 2.20+ | https://docs.docker.com/get-docker |

> **Codespaces:** Docker is pre-installed. Skip this step.

### For running without Docker

| Tool | Minimum version | Install |
|------|----------------|---------|
| .NET SDK | 8.0+ | https://dotnet.microsoft.com/download |
| Node.js | 18.x or 20.x LTS | https://nodejs.org |
| SQL Server | 2019 or 2022 | https://www.microsoft.com/sql-server or use Docker just for infra (see below) |
| Redis | 7.x | https://redis.io/docs/install |
| Elasticsearch | 8.13+ | https://www.elastic.co/downloads/elasticsearch |

---

## Project Structure

```
IJUI/
├── InfoJoy.Api/          # ASP.NET Core Web API
│   └── Dockerfile
├── next-app/             # Next.js frontend
│   └── Dockerfile
├── docker-compose.yml            # Base — all services
├── docker-compose.dev.yml        # Dev override — infra only in Docker
├── docker-compose.prod.yml       # Prod overlay — secrets + resource limits
├── docker-compose.codespaces.yml # Codespaces overlay — fixes forwarded-port URLs
└── .env.production.example       # Template for production secrets
```

---

## Option A — Run with Docker

### 1. Local / Default

Runs all six services (SQL Server, Redis, Elasticsearch, MailHog, API, Next.js) in Docker.

**Step 1 — Clone the repository**

```bash
git clone https://github.com/samherejoy-web/IJUI.git
cd IJUI
```

**Step 2 — Build and start all services**

```bash
docker compose up -d --build
```

The first run downloads base images and compiles the app — allow 5–10 minutes.

**Step 3 — Verify all containers are running**

```bash
docker compose ps
```

All six services should show `Up` or `healthy`. If `infojoy-api` or `infojoy-nextjs` show `starting`, wait another 30–60 seconds for SQL Server and Elasticsearch to finish their health checks, then check again.

**Step 4 — Open the app**

| Service | URL |
|---------|-----|
| Next.js frontend | http://localhost:3001 |
| API | http://localhost:5000 |
| MailHog (email UI) | http://localhost:8025 |
| Elasticsearch | http://localhost:9200 |

---

### 2. GitHub Codespaces

The browser loads Next.js from a `*.app.github.dev` URL, so `localhost` in the JS bundle doesn't point to the Codespace. A separate overlay fixes this.

**Step 1 — Open the repo in a Codespace**

Click **Code → Codespaces → Create codespace on main** on GitHub.

**Step 2 — Verify `CODESPACE_NAME` is set**

```bash
echo $CODESPACE_NAME
# Should print something like: miniature-computing-machine-q7gr9pq47rg7crqx
```

**Step 3 — Build and start with the Codespaces overlay**

```bash
docker compose -f docker-compose.yml -f docker-compose.codespaces.yml up -d --build
```

**Step 4 — Forward ports and set visibility**

Open the **Ports** tab in VS Code (or the Codespaces web editor):

| Port | Service | Visibility |
|------|---------|------------|
| 3001 | Next.js | **Public** |
| 5000 | API | **Public** |
| 8025 | MailHog | Private |

Right-click each port row → **Port Visibility → Public**.

**Step 5 — Open the app**

Click the globe icon next to port `3001` in the Ports tab, or navigate to:
```
https://<CODESPACE_NAME>-3001.app.github.dev
```

> **Tip:** If you use **VS Code Desktop** with the GitHub Codespaces extension instead of the browser editor, port forwarding is automatic and `http://localhost:3001` works directly — no visibility change needed.

---

### 3. Production

**Step 1 — Clone and enter the repository**

```bash
git clone https://github.com/samherejoy-web/IJUI.git
cd IJUI
```

**Step 2 — Create your production secrets file**

```bash
cp .env.production.example .env.production
```

Open `.env.production` and fill in every value:

```env
SA_PASSWORD=YourStrongSQLPassword!123
REDIS_PASSWORD=yourredispassword
ELASTIC_PASSWORD=yourElasticPassword
JWT_KEY=<random string, minimum 32 characters>
STRIPE_SECRET_KEY=sk_live_...
STRIPE_WEBHOOK_SECRET=whsec_...
NEXT_PUBLIC_STRIPE_PUBLISHABLE_KEY=pk_live_...
SMTP_HOST=smtp.sendgrid.net
SMTP_PORT=587
SMTP_USERNAME=apikey
SMTP_PASSWORD=SG.xxxxx
SMTP_FROM=noreply@yourdomain.com
APP_BASE_URL=https://yourdomain.com
NEXT_PUBLIC_API_BASE_URL=https://api.yourdomain.com
```

**Step 3 — Build and start**

```bash
docker compose \
  -f docker-compose.yml \
  -f docker-compose.prod.yml \
  --env-file .env.production \
  up -d --build
```

**Step 4 — Verify**

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml ps
```

---

### Useful Docker Commands

```bash
# View logs for a specific service
docker compose logs -f api
docker compose logs -f nextjs

# Stop all services (keeps data volumes)
docker compose down

# Stop and delete all data volumes (full reset)
docker compose down -v

# Rebuild a single service without restarting others
docker compose up -d --build api

# Open a shell inside the API container
docker exec -it infojoy-api bash

# Open a shell inside the SQL Server container
docker exec -it infojoy-sqlserver bash
```

---

## Option B — Run without Docker

This approach runs only SQL Server, Redis, Elasticsearch, and MailHog in Docker (infrastructure only), and runs the API and Next.js directly on your machine for fast hot-reload development.

---

### 1. Start Infrastructure (SQL Server, Redis, Elasticsearch, MailHog)

**Step 1 — Start only the infra containers**

```bash
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d \
  sqlserver redis elasticsearch mailhog
```

Wait ~60 seconds for Elasticsearch to finish starting, then verify:

```bash
docker compose ps
# sqlserver, redis, elasticsearch, mailhog should all be Up/healthy
```

**Step 2 — Verify SQL Server is reachable**

```bash
docker exec -it infojoy-sqlserver-dev \
  /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P 'InfoJoy@2026!Secure' -C -Q 'SELECT @@VERSION'
```

---

### 2. Run the API (`InfoJoy.Api`)

**Step 1 — Enter the API project folder**

```bash
cd InfoJoy.Api
```

**Step 2 — Create a local settings override file**

Create `appsettings.Development.json` in `InfoJoy.Api/` if it doesn't already exist:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost,1433;Database=InfoJoyDB;User Id=sa;Password=InfoJoy@2026!Secure;TrustServerCertificate=True;MultipleActiveResultSets=true;"
  },
  "Jwt": {
    "Key": "InfoJoySecretKey2026!XYZ#ProductionSuperSecureMinimum32CharsRequired",
    "Issuer": "InfoJoy",
    "Audience": "InfoJoyClient",
    "AccessTokenMinutes": "15",
    "RefreshTokenDays": "7"
  },
  "Redis": {
    "ConnectionString": "localhost:6379"
  },
  "Elasticsearch": {
    "Uri": "http://localhost:9200"
  },
  "Email": {
    "Host": "localhost",
    "Port": "1025",
    "From": "noreply@infojoy.com",
    "DisplayName": "InfoJoy"
  },
  "FrontendUrl": "http://localhost:3000",
  "AllowedOrigins": [
    "http://localhost:3000",
    "https://localhost:3000"
  ],
  "HIBP": {
    "Enabled": false
  }
}
```

**Step 3 — Restore dependencies**

```bash
dotnet restore
```

**Step 4 — Apply database migrations**

```bash
dotnet ef database update
```

> If `dotnet ef` is not found, install the EF Core tools first:
> ```bash
> dotnet tool install --global dotnet-ef
> ```

**Step 5 — Run the API**

```bash
dotnet run --environment Development
```

The API starts on `http://localhost:5000`. You should see:

```
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://localhost:5000
```

Leave this terminal open.

---

### 3. Run the Frontend (`next-app`)

**Step 1 — Open a new terminal and enter the frontend folder**

```bash
cd next-app
```

**Step 2 — Install dependencies**

```bash
npm install
# or if the project uses yarn:
yarn install
```

**Step 3 — Create a local environment file**

Create `.env.local` in `next-app/`:

```env
NEXT_PUBLIC_API_BASE_URL=http://localhost:5000
NEXT_PUBLIC_STRIPE_PUBLISHABLE_KEY=pk_test_...
```

**Step 4 — Start the development server**

```bash
npm run dev
# or:
yarn dev
```

The frontend starts on `http://localhost:3000`.

**Step 5 — Open the app**

| Service | URL |
|---------|-----|
| Next.js frontend | http://localhost:3000 |
| API | http://localhost:5000 |
| MailHog (email UI) | http://localhost:8025 |
| Elasticsearch | http://localhost:9200 |

---

## Environment Variables Reference

| Variable | Used by | Description |
|----------|---------|-------------|
| `SA_PASSWORD` | SQL Server, API | SQL Server `sa` account password |
| `JWT_KEY` | API | Secret for signing JWTs (min 32 chars) |
| `REDIS_PASSWORD` | Redis, API | Redis auth password (prod only) |
| `ELASTIC_PASSWORD` | Elasticsearch, API | Elasticsearch `elastic` user password (prod only) |
| `SMTP_HOST` | API | SMTP server hostname |
| `SMTP_PORT` | API | SMTP port (default 587) |
| `SMTP_USERNAME` | API | SMTP auth username |
| `SMTP_PASSWORD` | API | SMTP auth password |
| `SMTP_FROM` | API | From address for outgoing emails |
| `APP_BASE_URL` | API | Public base URL of the app (prod CORS) |
| `NEXT_PUBLIC_API_BASE_URL` | Next.js build | API URL baked into the browser JS bundle |
| `NEXT_PUBLIC_STRIPE_PUBLISHABLE_KEY` | Next.js build | Stripe public key for the browser |
| `STRIPE_SECRET_KEY` | API | Stripe secret key (server-side) |
| `STRIPE_WEBHOOK_SECRET` | API | Stripe webhook signing secret |
| `CODESPACE_NAME` | Codespaces overlay | Auto-set by Codespaces — used to construct forwarded-port URLs |

---

## Troubleshooting

**`infojoy-api` or `infojoy-nextjs` container keeps restarting**

Check the logs:
```bash
docker compose logs --tail=50 api
docker compose logs --tail=50 nextjs
```

The API waits for SQL Server and Redis to be healthy before starting. If those are still initialising, the API will exit and Docker will restart it — this is normal for the first 30–60 seconds.

---

**`dotnet ef database update` fails with connection error**

Make sure the infra containers are running and SQL Server has finished its health check:
```bash
docker compose ps sqlserver
# Should show: healthy
```

---

**CORS error after login in Codespaces**

You're hitting the API with a `localhost:5000` URL that was baked in at build time. Two options:

1. Rebuild using the Codespaces overlay (permanent fix):
   ```bash
   docker compose -f docker-compose.yml -f docker-compose.codespaces.yml up -d --build
   ```
2. Use VS Code Desktop with the GitHub Codespaces extension — port forwarding makes `localhost:5000` resolve to the Codespace automatically, no rebuild needed.

---

**Elasticsearch fails to start — exit code 78**

The Linux kernel's `vm.max_map_count` is too low. Fix it on the host:
```bash
sudo sysctl -w vm.max_map_count=262144
# To make it permanent:
echo "vm.max_map_count=262144" | sudo tee -a /etc/sysctl.conf
```

---

**Port already in use**

Find and stop the conflicting process:
```bash
# macOS / Linux
lsof -i :5000
kill -9 <PID>

# Windows (PowerShell)
netstat -ano | findstr :5000
taskkill /PID <PID> /F
```
