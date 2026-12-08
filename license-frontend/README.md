# Finora License Console

Standalone Angular console for authorized platform administrators. It uses the existing `/api/v1/platform/licenses` API for workspace assignments and plan pricing.

## Local development

```sh
npm install
npm start
```

Open `http://localhost:14210`. The development proxy forwards `/api` to the API at `http://localhost:15035`.

Use **Appearance settings** in the header or sign-in page to choose Light, Dark, or System mode and one of the Forest, Ocean, Violet, Amber, or Rose accent colors. Preferences are saved in the browser.

## Production

The root `compose.yaml` builds and serves this app on port `4400` by default (`LICENSE_WEB_PORT` can override the host port). Nginx serves the Angular app and proxies `/api` to the API service.

Configure `LICENSING_PLATFORM_ADMIN_EMAILS` for the API with a comma-separated allowlist. Sign-in also requires an active membership in at least one workspace. The API remains authoritative for both checks and for all license changes.

Prices are stored as minor currency units. Configure Starter and Business prices in BDT to offer those plans for one-time SSLCOMMERZ checkout from ERP > Administration > Plan & billing. A configured price alone does not collect payment or activate a license; workspace Owners and Admins complete checkout in ERP.
