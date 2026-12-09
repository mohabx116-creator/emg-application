# EMG — WINDOWS LAPTOP DEVELOPMENT ENVIRONMENT SETUP

> **Target Workspace Path (`AGENTS.md`):** `D:\mohabx116\EMG-application`
> **Security Rule:** Never store real production passwords, SSH private keys, `.env` files, backup encryption keys, or tokens inside this repository. All sensitive values below are placeholders only.

---

## 1. Required Software & Verified Versions

Verified against the canonical main workstation (`E:\mohabx_116\EMG-application`) and repository project files:

| Component | Required / Verified Version | Notes |
|---|---|---|
| **Operating System** | Windows 10 (22H2+) or Windows 11 (64-bit) | PowerShell 5.1+ (note: no `&&` chaining in Windows PowerShell 5.1; use `;`) |
| **.NET SDK** | **`.NET 10.0 SDK`** (verified: `10.0.103`) | `BackEnd/src/EMG.WebApi/EMG.WebApi.csproj` targets `<TargetFramework>net10.0</TargetFramework>` |
| **Node.js** | **Node.js `24.x`** (verified: `v24.13.0`) | Required for Vite / React 19 / TypeScript 5.9 frontend & `.mjs` acceptance scripts |
| **Package Manager** | **`npm 11.x`** (verified: `11.6.2`) | Canonical lockfile is `FrontEnd/package-lock.json` (`FrontEnd/yarn.lock` is gitignored — always use `npm ci` / `npm install`) |
| **Docker Desktop** | **Docker Desktop for Windows** (verified: `29.9.2`, WSL2 backend) | Required to run disposable **`postgres:16-alpine`** containers for local dev & integration tests |
| **Git** | **Git for Windows `2.36+`** | Configured with SSH key for `github.com` (`mohabx116-creator/emg-application`) |
| **Python (Optional QA)** | Python `3.12+` with `openpyxl` | Useful for inspecting exported `.xlsx` formulas and cells during QA |
| **Antigravity** | Latest Antigravity IDE / CLI | Open `D:\mohabx116\EMG-application` directly as the single canonical workspace |

---

## 2. Git Configuration & Synchronization on the Laptop

### First-Time Clone (if `D:\mohabx116\EMG-application` does not exist yet)
```powershell
New-Item -ItemType Directory -Force -Path D:\mohabx116 | Out-Null
git clone git@github.com:mohabx116-creator/emg-application.git D:\mohabx116\EMG-application
cd D:\mohabx116\EMG-application
git checkout main
```

### Existing Checkout Fast-Forward Sync (Recommended)
```powershell
cd D:\mohabx116\EMG-application
git status --short
git fetch origin main
git checkout main
git pull --ff-only origin main
git rev-parse HEAD
```
- Confirm `git rev-parse HEAD` matches the latest `origin/main` handoff SHA.
- Never use `git push --force`, `git reset --hard` over unbacked work, or create extra worktrees/clones.
- Verify SSH host alias if used (`~/.ssh/config` pointing to your laptop GitHub SSH key; for authorized production SSH, `AGENTS.md` / `DEP-08.3` specifies `%USERPROFILE%\.ssh\emg_hostinger_laptop` — never commit SSH keys to the repo).

---

## 3. Safe Local Disposable PostgreSQL 16 Setup

Never touch permanent production PostgreSQL (`srv2193601`) or permanent local port `5432` for testing. Always use a **disposable Docker container** on an ephemeral port (e.g., `55499`) and remove it immediately after validation:

```powershell
# Start disposable PostgreSQL 16
docker run -d --name emg-local-dev-pg `
  -e POSTGRES_USER=postgres `
  -e POSTGRES_PASSWORD=<LOCAL_DEV_PG_PASSWORD> `
  -e POSTGRES_DB=emg_dev `
  -p 127.0.0.1:55499:5432 `
  postgres:16-alpine

# Wait until ready
docker exec emg-local-dev-pg pg_isready -U postgres -d emg_dev

# Remove immediately when finished
docker rm -f emg-local-dev-pg
```

---

## 4. Required Environment Variables (Local Development Only)

Pass via PowerShell session env vars (never commit secrets or `appsettings.Local.json`):

```powershell
$env:ASPNETCORE_URLS = "http://127.0.0.1:5080"
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ConnectionStrings__EmgDb = "Host=127.0.0.1;Port=55499;Database=emg_dev;Username=postgres;Password=<LOCAL_DEV_PG_PASSWORD>"
$env:Database__ApplyMigrations = "true"          # Local disposable DB ONLY (ALWAYS false in production)
$env:Security__BootstrapAdmin__Enabled = "true"  # Local disposable DB ONLY (ALWAYS false in production)
$env:Security__BootstrapAdmin__UserName = "admin"
$env:Security__BootstrapAdmin__Email = "admin@emg.local"
$env:Security__BootstrapAdmin__DisplayName = "Local Dev Admin"
$env:Security__BootstrapAdmin__Password = "<STRONG_LOCAL_DEV_PASSWORD>"
```

> **Note:** EMG's host-guard middleware blocks direct IP requests (`127.0.0.1`) on API routes; call `http://localhost:5080` from browsers or scripts (and bypass system HTTP proxies for `localhost` if needed).

---

## 5. Build, Test & Acceptance Commands

### Backend Build & Unit / Safe Regression Tests
```powershell
cd D:\mohabx116\EMG-application

# Build Backend
dotnet build BackEnd\src\EMG.WebApi\EMG.WebApi.csproj -c Release --nologo

# Run Backend xUnit test suite
dotnet test BackEnd\tests\EMG.WebApi.Tests\EMG.WebApi.Tests.csproj -c Release --nologo
```

### Frontend Install, Build & Lint
```powershell
cd D:\mohabx116\EMG-application\FrontEnd

# Install exact dependencies from package-lock.json
npm ci

# Production build check (TypeScript + Vite)
npm run build

# Lint check (if configured)
npm run lint
```

### PostgreSQL Acceptance Scripts (against disposable PG16)
```powershell
cd D:\mohabx116\EMG-application

# Example: Execution monitoring & Unified operation entry scripts under BackEnd/tests/
Get-ChildItem BackEnd\tests\*.mjs | Select-Object Name
```
Run the relevant `.mjs` acceptance scripts with `node BackEnd/tests/<script>.mjs` against your disposable PostgreSQL 16 container (matching `.github/workflows/*.yml`).

---

## 6. Opening the Project in Antigravity

1. Install Antigravity on the laptop and sign in.
2. Open folder `D:\mohabx116\EMG-application` as the workspace root.
3. Verify Antigravity automatically loads:
   - `AGENTS.md`
   - `.agents/skills/emg-development-standards/SKILL.md`
   - `.agents/skills/emg-production-deployment/SKILL.md`
4. Start the next session by instructing the agent to read `docs/EMG-LAPTOP-HANDOFF.md`, `docs/EMG-ChatGPT-Handoff.md`, and `docs/funding-settlement/PHASE-03-*.md` before writing any PHASE 03 code.
