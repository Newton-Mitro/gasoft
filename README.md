# Finora

Finora is a multi-tenant accounting and business operations application. It provides a .NET 10 REST API backed by PostgreSQL and an Angular 22 web client. Each workspace can manage its companies, users, accounting, inventory, and operational workflows.

## Features

- **Workspace and access management:** workspace registration, sign-in, company selection, users, and role-based access.
- **Sales and receivables:** sales quotes, invoices, credit notes, refunds, customer payments, and a separately hosted point-of-sale application.
- **Purchasing and payables:** purchase orders, purchase bills, and supplier payments.
- **Accounting:** chart of accounts, journals and entries, general ledger, fiscal years, accounting periods, and close workflows.
- **Inventory:** item catalog with uploaded product images and item detail pages, warehouses and locations, stock receipts/issues, valuation, inventory counts, and stock balances.
- **Business operations:** expense reports and reimbursements, fixed assets and depreciation, and bank reconciliation.
- **Reporting:** financial statements, aging, cash flow, budgets, and consolidated reporting.
- **Administration:** company settings, owner-only company deletion that retains shared workspace records and audit history, tax configuration, notification preferences, email configuration, audit history, and owner/admin workspace backups that can be restored as a separate copy.
- **Licensing:** a separate platform-admin console for tenant license assignments, quota usage, and plan pricing.
- **Commerce:** a separate admin workspace for publishing a public company storefront with product images and shopper detail pages, managing orders, and fulfilling them into Finora invoices and inventory. POS includes product images and quick-view details.

## Technology

- .NET 10 / ASP.NET Core
- Entity Framework Core 10 and PostgreSQL 16
- Angular 22, TypeScript, and npm

## Requirements

- Git
- Docker Engine and Docker Compose V2 for the containerized setup
- Or, for the native setup: .NET 10 SDK, Node.js 22.12 or later and npm, and PostgreSQL 16 or later

## Clone the repository

```sh
git clone https://github.com/Newton-Mitro/gasoft.git
cd finora
```

## Run with Docker Compose

Install Docker Engine (or Docker Desktop) and the Compose V2 plugin using the [official Docker instructions](https://docs.docker.com/get-docker/). Verify the installation:

```sh
docker --version
docker compose version
```

Create a local environment file and generate random values for the database password and JWT signing key:

```sh
cp .env.example .env
openssl rand -hex 32
```

Run `openssl rand -hex 32` a second time for a separate value, then put the generated values in `.env` as `POSTGRES_PASSWORD` and `JWT_SIGNING_KEY`. Keep `.env` private; it is excluded from Git.

To use the AI assistant in the Docker setup, install and start Ollama on the host and pull the configured model with `ollama pull qwen2.5:3b`. The API container connects to `OLLAMA_BASE_URL` (defaults to `http://host.docker.internal:11434`) and requests `OLLAMA_MODEL` (defaults to `qwen2.5:3b`). Ensure Ollama is reachable from Docker; on Linux, configure Ollama to listen on an address accessible to Docker and restrict access with your firewall. After changing these values, apply them with `docker compose up -d api`.

Store customer accounts use email verification and password-reset links. In Development, emails are written to `src/Finora.Api/App_Data/logs/mail.log` (and `/app/App_Data/logs/mail.log` in Docker), so account flows can be tested without SMTP. Set `EMAIL_MAILER=smtp` and configure `EMAIL_SMTP_HOST`, `EMAIL_SMTP_PORT`, `EMAIL_SMTP_USERNAME`, `EMAIL_SMTP_PASSWORD`, and `EMAIL_FROM_ADDRESS` in `.env` to send real emails. Guest checkout remains available without email configuration.

To enable POS, storefront, or workspace license payments, add your SSLCOMMERZ sandbox `store_id` and `store_passwd` to `.env` as `SSLCOMMERZ_STORE_ID` and `SSLCOMMERZ_STORE_PASSWORD`. Keep `SSLCOMMERZ_SANDBOX=true` while testing and set `SSLCOMMERZ_CALLBACK_BASE_URL` to the public HTTPS origin of the API. SSLCOMMERZ must be able to reach the success, failure, cancellation, and IPN callback routes; a localhost URL is not reachable by the gateway. Customers return to the POS at `POS_URL` and to the standalone storefront at `STOREFRONT_URL`; `APP_URL` is the main ERP origin used for license-payment returns. To offer license checkout, configure Starter and/or Business monthly or annual prices in BDT in the License Console. Workspace Owners and Admins can then open ERP > Administration > Plan & billing, select a plan and term, and pay through SSLCOMMERZ. License purchases are one-time per term; they activate only after the API verifies the payment callback and do not renew automatically. After changing gateway configuration, restart the API with `docker compose up -d api`.

Stripe can be enabled for each storefront. Set `STRIPE_SECRET_KEY` and `STRIPE_WEBHOOK_SECRET` in `.env`, configure `STRIPE_API_BASE_URL` to the public API origin (default `http://localhost:5035`), and register `POST <API-origin>/api/v1/payments/stripe/webhook` in Stripe for `checkout.session.completed`, `checkout.session.async_payment_succeeded`, `checkout.session.async_payment_failed`, and `checkout.session.expired` events. Use Stripe test keys and a test webhook secret while developing. In Docker, restart with `docker compose up -d api`; in Store settings, enable Stripe for each store that should offer it. POS payment choices are Cash, physical card swipe, bank transfer, mobile wallet, and Other; SSLCOMMERZ and Stripe checkout are not shown as POS tender choices. Stripe Checkout is hosted by Stripe; the API verifies the session and signed webhook before marking orders paid or posting POS sales. Keep secret keys server-side. For local webhook testing, run `stripe listen --forward-to localhost:5035/api/v1/payments/stripe/webhook` and set its printed signing secret as `STRIPE_WEBHOOK_SECRET`.

Start the app from the repository root:

```sh
docker compose up --build -d
```

Compose starts PostgreSQL, applies the EF Core migrations to its persistent database volume, and then starts the API, main app, license console, standalone storefront app, and POS app. Open Finora at [http://localhost:4200](http://localhost:4200), the license console at [http://localhost:4400](http://localhost:4400), the configured store at [http://localhost:4301](http://localhost:4301), and POS at [http://localhost:4300](http://localhost:4300). From another device on the same network, use the corresponding host ports `4200`, `4400`, `4301`, and `4300`. Set `APP_URL`, `STOREFRONT_URL`, and `POS_URL` in `.env` to the corresponding LAN URLs when generated links should open on other devices. The license console is restricted by the API's `LICENSING_PLATFORM_ADMIN_EMAILS` allowlist; an authorized account must also have an active workspace membership. Commerce admin is part of Finora at `/commerce`. Set `STOREFRONT_STORE_SLUG` in `.env` to choose which published store the standalone storefront opens at its base URL; each store also remains available at `/shop/<store-slug>`. Orders are fulfilled into Finora invoices and inventory. POS has its own sign-in session, cashier-focused design, and uses the existing API. The API health check is at `http://localhost:${API_PORT:-5035}/health` (5035 by default).

Each store is available at `/shop/<store-slug>` in the standalone storefront app. The base URL opens the store selected by `STOREFRONT_STORE_SLUG` in `.env` (defaults to `apple`). Set `STOREFRONT_URL` to the public HTTPS origin for customer email links and payment returns; set `APP_URL` to the main app origin. Configure a publicly reachable HTTPS `SSLCOMMERZ_CALLBACK_BASE_URL` as above. For Stripe returns and webhooks, `STRIPE_API_BASE_URL` must be reachable by the customer's browser and registered in the Stripe dashboard.

Stop the containers with `docker compose down`. The PostgreSQL database and uploaded files are stored in persistent volumes. To permanently delete the database and uploads, use `docker compose down --volumes`; this is destructive.

This Compose configuration is intended for local development, not production deployment. Published app and API ports bind to all host interfaces, so devices that can reach the machine may connect. Restrict access with your firewall and do not forward these development ports to the public internet. Nginx serves each independently built Angular app and forwards API requests. For a hosted deployment, set `APP_URL`, `STOREFRONT_URL`, and `POS_URL` to their public app origins and route each app's domain to its server; terminate TLS at the public reverse proxy.

Compose builds the ERP, license console, storefront, and POS as separate static Nginx containers from `erp-frontend/`, `license-frontend/`, `storefront-frontend/`, and `pos-frontend/`; each proxies `/api` requests to the API service. Use `docker compose up -d erp license-frontend storefront pos` to start the frontends with their required API and database dependencies, or `docker compose logs -f erp license-frontend storefront pos` to follow their logs. Their host ports are configurable with `WEB_PORT`, `LICENSE_WEB_PORT`, `STOREFRONT_WEB_PORT`, and `POS_WEB_PORT`.

Upload an item's JPEG, PNG, or WebP image from ERP > Inventory > Items (up to 5 MB). Images are stored with the API's persistent uploads volume and are shared with the POS catalog and public storefront.

## Run locally

The native setup runs the API and ERP frontend in separate terminals. The commands below assume a Linux development environment; use your PostgreSQL service's equivalent commands on other operating systems.

After completing the PostgreSQL and API configuration below, start the API, ERP, license console, storefront, and POS together with one command:

```sh
npm run start:local
```

The process runs in the foreground and stops all native app processes when you press `Ctrl+C`.

### 1. Create a fresh PostgreSQL database

Create a dedicated database role and an empty database. If you already have a suitable role or database, you can skip the corresponding command.

```sh
sudo -u postgres createuser --pwprompt finora
sudo -u postgres createdb --owner=finora finora
```

Choose and keep the password entered for `finora`; you will use it in the API connection string below.

### 2. Configure local API secrets

The API project has .NET User Secrets enabled. Store the database connection string and JWT configuration there, not in committed settings files:

```sh
dotnet user-secrets set "ConnectionStrings:Default" \
  "Host=localhost;Port=5432;Database=finora;Username=finora;Password=<your-local-database-password>" \
  --project src/Finora.Api
dotnet user-secrets set "Jwt:Issuer" "Finora.Local" --project src/Finora.Api
dotnet user-secrets set "Jwt:Audience" "Finora.Local" --project src/Finora.Api
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/Finora.Api
```

Replace `<your-local-database-password>` with the password you chose. The signing-key command requires `openssl`; alternatively, set a randomly generated key of at least 32 bytes. Never commit real credentials.

To use the AI assistant in the native setup, install and start [Ollama](https://ollama.com/download), then pull the default model:

```sh
ollama pull qwen2.5:3b
```

The API defaults to `http://localhost:11434` and `qwen2.5:3b`. Override them with user secrets if needed:

```sh
dotnet user-secrets set "Ai:Ollama:BaseUrl" "http://localhost:11434" --project src/Finora.Api
dotnet user-secrets set "Ai:Ollama:Model" "qwen2.5:3b" --project src/Finora.Api
```

Restart the API after changing these settings. Conversations and bounded report summaries are sent to the configured Ollama server; keep the URL local if data should remain on this machine.

Native development uses ports 15035 (API), 14200 (ERP), 14210 (license console), 14301 (storefront), and 14300 (POS) to avoid colliding with Docker's published ports. For platform license administration, configure an allowlisted email in API user secrets:

```sh
dotnet user-secrets set "Licensing:PlatformAdminEmails" "admin@example.com" --project src/Finora.Api
```

The allowlist accepts comma-separated email addresses. An allowlisted account must also have an active membership in a workspace to sign in and use the console. If you use different local URLs, override the email-link settings:

```sh
dotnet user-secrets set "Email:FrontendBaseUrl" "http://localhost:14200" --project src/Finora.Api
dotnet user-secrets set "Email:CommerceFrontendBaseUrl" "http://localhost:14301" --project src/Finora.Api
```

In Development, the default mailer logs messages to `src/Finora.Api/App_Data/logs/mail.log`; SMTP is not required for testing customer account flows. To send real email instead, set the mailer to SMTP and provide valid SMTP settings:

```sh
dotnet user-secrets set "Email:Mailer" "smtp" --project src/Finora.Api
dotnet user-secrets set "Email:SmtpHost" "<smtp-host>" --project src/Finora.Api
dotnet user-secrets set "Email:SmtpPort" "587" --project src/Finora.Api
dotnet user-secrets set "Email:SmtpUsername" "<smtp-username>" --project src/Finora.Api
dotnet user-secrets set "Email:SmtpPassword" "<smtp-password>" --project src/Finora.Api
dotnet user-secrets set "Email:FromAddress" "<verified-sender-address>" --project src/Finora.Api
```

Guest checkout remains available when email is not configured.

For POS or storefront online payments, configure SSLCOMMERZ sandbox values as API user secrets. `Payments:SSLCOMMERZ:CallbackBaseUrl` must be a publicly reachable HTTPS API origin; `App:PosUrl` and `App:CommerceUrl` are where POS and storefront customers return after checkout:

```sh
dotnet user-secrets set "Payments:SSLCOMMERZ:StoreId" "<sandbox-store-id>" --project src/Finora.Api
dotnet user-secrets set "Payments:SSLCOMMERZ:StorePassword" "<sandbox-store-password>" --project src/Finora.Api
dotnet user-secrets set "Payments:SSLCOMMERZ:Sandbox" "true" --project src/Finora.Api
dotnet user-secrets set "Payments:SSLCOMMERZ:CallbackBaseUrl" "https://<public-api-host>" --project src/Finora.Api
dotnet user-secrets set "App:PosUrl" "https://<public-pos-host>" --project src/Finora.Api
dotnet user-secrets set "App:CommerceUrl" "https://<public-storefront-host>" --project src/Finora.Api
```

The credentials stay server-side. The POS redirects to the hosted SSLCOMMERZ checkout and the API verifies the transaction before posting its invoice and payment. For storefront orders, verification marks the order paid but does not post accounting or deduct stock; an admin does that by fulfilling the order in Finora Commerce. Production mode should only be enabled with production merchant credentials and a production HTTPS deployment.

To use Stripe with a locally launched API, configure API user secrets instead of `.env`:

```sh
dotnet user-secrets set "Payments:Stripe:SecretKey" "<stripe-secret-key>" --project src/Finora.Api
dotnet user-secrets set "Payments:Stripe:WebhookSecret" "<stripe-webhook-signing-secret>" --project src/Finora.Api
dotnet user-secrets set "Payments:Stripe:ApiBaseUrl" "https://<public-api-host>" --project src/Finora.Api
```

In Stripe, register `https://<public-api-host>/api/v1/payments/stripe/webhook` for checkout session completion, async success/failure, and expiration events. Use Stripe test credentials before production.

The AI assistant retries transient Ollama 502/503/504 responses up to twice with a short backoff. If the local Ollama server is unreachable or the configured model is missing, the assistant displays an actionable error.

### 3. Initialize the database

Install the EF Core CLI tool if it is not already installed, then apply the consolidated baseline migration:

```sh
dotnet tool install --global dotnet-ef --version 10.0.14
dotnet ef database update \
  --context AppDbContext \
  --project src/Finora.Infrastructure \
  --startup-project src/Finora.Api
```

The `InitialBaseline` migration establishes the complete schema and reference data for a **new, empty database**. The migration chain is squashed into this baseline. Existing databases that already have the baseline schema should be preserved; do not reset them just to adopt the squashed migration history. Back up and reconcile migration history for databases created from earlier migration IDs before applying this baseline. Afterward, apply future additive migrations normally.

On API startup, missing default ledger accounts and journals are seeded for existing companies as well as newly created ones. Existing account codes and custom accounts are preserved.

### 4. Start the API

In the first terminal, from the repository root:

```sh
dotnet run --project src/Finora.Api --launch-profile http
```

The API listens at `http://localhost:15035`. Check that it is running:

```sh
curl http://localhost:15035/health
```

### 5. Start the ERP frontend

In a second terminal, start the ERP frontend:

```sh
cd erp-frontend
npm ci
npm start
```

The ERP dev server listens on all network interfaces. Open `http://<LAN-IP>:14200` from another device on your network; ensure the machine firewall allows port 14200. API requests are proxied to the local API at `localhost:15035`.

In another terminal, start the storefront app on port 14301. The base URL opens the store configured by `STOREFRONT_STORE_SLUG` in the repository-root `.env` file (default `apple`):

```sh
cd storefront-frontend
npm ci
npm start
```

In a fourth terminal, start the independent POS project on port 14300:

```sh
cd pos-frontend
npm ci
npm start
```

```sh
cd license-frontend
npm ci
npm start
```

Commerce administration is available at [http://localhost:14200/commerce](http://localhost:14200/commerce) after signing in to the main app. In Store settings, choose a unique URL slug, configure delivery methods and coupons, and publish the store. Set `STOREFRONT_STORE_SLUG` in the repository-root `.env` to select the shop shown at `http://localhost:14301`; customers can also browse any store at `http://localhost:14301/shop/<store-slug>` and check out as guests or optionally register/sign in with email and password. Product variants, delivery choice, coupons, and a price breakdown are available at checkout. Customer accounts require email verification, include password reset and show recent orders placed while signed in; they are store-scoped and separate from workspace staff accounts. Orders start as pending payment. COD orders must be marked paid by staff before processing; SSLCOMMERZ and Stripe orders become confirmed only after verified gateway payment. Staff then advances confirmed orders through Processing, Packed, Shipped, and Delivered; processing posts the sale to Finora and updates inventory. For online payments, the API needs gateway credentials and a publicly reachable HTTPS callback URL; local gateway testing requires a public tunnel or deployed API.

## Tests and production build

Run backend tests from the repository root:

```sh
dotnet test Finora.slnx --configuration Release
```

Run the ERP frontend tests and build from `erp-frontend/`:

```sh
npm test -- --watch=false
npm run build
```

Build the standalone POS project from `pos-frontend/`:

```sh
npm ci
npm test
npm run build
```

The ERP frontend includes Commerce administration. ERP, storefront, and POS are independent Angular projects with their own dependencies and build commands. Build the storefront from `storefront-frontend/` with `npm run build`. The ERP production build checks the compressed initial asset budget. To run the Playwright smoke test, install Chromium once and run the test script from `erp-frontend/`:

```sh
npx playwright install chromium
npm run test:e2e
```

The complete stack is running in docker:

ERP: http://10.77.77.22:4200
License console: http://10.77.77.22:4400
Storefront: http://10.77.77.22:4301
POS: http://10.77.77.22:4300
API: http://10.77.77.22:5036

Added a native, non-Docker runner:

```sh
npm run start:local
```

It starts the API and all four Angular apps. Press Ctrl+C to stop them.

Native URLs:

API: http://10.77.77.22:15035
ERP: http://10.77.77.22:14200
License: http://10.77.77.22:14210
Storefront: http://10.77.77.22:14301
POS: http://10.77.77.22:14300

Platform license administrators can manage workspaces and the plan catalog from the License console. Open **Plans** at `http://localhost:14210/plans` and select **Edit plan** to update a plan's display name, company/member limits, trial duration, or availability; select **Configure pricing** to update its prices. Plan limits apply to all workspaces using that plan. Plan codes and billing types are fixed, and the Trial plan must stay available for workspace registration.
