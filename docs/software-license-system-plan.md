# Software Licensing System Plan

## Goal

Add tenant-level software licenses that control how many companies a workspace can create and how many active team members it can have. Enforce those limits in the API, show usage to workspace managers, and preserve existing tenant data and access when licenses change.

## Current foundation

- [`Tenant`](../src/Finora.Domain/Entities/Tenant.cs) is the workspace boundary; [`Company`](../src/Finora.Domain/Entities/Company.cs) belongs to a tenant.
- [`TenantUser`](../src/Finora.Infrastructure/Authentication/TenantUser.cs) represents a tenant membership and has an `IsActive` flag and role.
- Company creation is owner-only through [`CompanyAdministrationEndpoints`](../src/Finora.Api/Endpoints/CompanyAdministrationEndpoints.cs) and [`CompanyAdministrationService`](../src/Finora.Infrastructure/Persistence/CompanyAdministrationService.cs). Registration creates the initial company and owner in [`TenantRegistrationService`](../src/Finora.Infrastructure/Authentication/TenantRegistrationService.cs).
- Team membership is managed through [`TenantUserEndpoints`](../src/Finora.Api/Endpoints/TenantUserEndpoints.cs) and [`TenantUserService`](../src/Finora.Infrastructure/Authentication/TenantUserService.cs). Both new-account creation and adding an existing account create a tenant membership.
- There is no license, subscription, plan catalog, or company/member quota enforcement today.

## Initial quota catalog

The following values and lifecycle rules are confirmed for implementation. Prices remain unconfigured until supplied; checkout and payment collection are out of scope until a provider is selected.

| Plan | Companies per workspace | Active team members | License term |
|---|---:|---:|---|
| Trial | 2 | 2 | 14 days, automatically started at registration, once per workspace |
| Free | 1 | 2 | No expiry |
| Starter | 3 | 5 | Monthly or annual |
| Business | 10 | 25 | Monthly or annual |
| Enterprise | Custom | Custom | Contract-defined |

Keep limits configurable as plan data rather than hard-coding quota numbers into company or user services. Support a custom limit for Enterprise and approved per-workspace overrides. Existing workspaces receive a non-expiring Legacy plan with company and active-member limits equal to their usage at migration time; they keep all existing data and access but need an upgrade to grow.

## Quota definitions and behavior

- A license belongs to a **tenant/workspace**, not an individual company.
- Company usage is the number of company records belonging to that tenant. The first company created during registration counts, so every new plan must allow at least one company.
- A team-member seat is one active `TenantUser` membership. Count the Owner and Admin roles as seats. Inactive memberships do not consume seats; reactivating one must pass the same capacity check as adding a member.
- A user who belongs to two workspaces consumes one seat in each workspace. Do not count global identity accounts; count tenant memberships.
- Apply the member limit to both new-account creation and adding an existing account. If invitation flows are added later, reserve a seat for each pending invitation and release it when the invite expires or is revoked.
- Reaching a limit blocks only the operation that would exceed it. Do not automatically delete companies, deactivate members, or block existing records and normal work.
- If an owner downgrades below current usage, recommend making the downgrade effective only once usage is within the new limits. If immediate downgrades are required, mark the workspace over-limit, preserve all existing access, and block only further company or member additions/reactivations until usage is within quota or the plan is upgraded.
- Company deletion and member deactivation release their respective capacity. Existing protections such as preventing deletion of the last company and requiring an active owner remain in force.

## License lifecycle

For the first release, implement license entitlements separately from payment collection:

- A workspace has one current license with a plan, status, effective date, expiry date, and optional grace-period end. `expiresAt = null` means the license does not expire and is reserved for Free and grandfathered legacy licenses.
- A Trial lasts 14 days from registration and may be used once per workspace. At trial end, fall back to Free unless a paid license has already been assigned; do not extend the trial automatically.
- Starter and Business licenses are sold for calendar-month or calendar-year terms. Enterprise uses its contract dates. Calculate and compare times in UTC, treat the expiry instant as exclusive, and preserve the original renewal day (clamp to the final day for short months and leap years).
- A renewal made before expiry extends from the current expiry, not from the payment date, so early renewal does not discard remaining term. A renewal after expiry starts from the new activation date.
- Show 30-, 7-, and 1-day expiry reminders in the UI where contact email is available. The UI must always show the exact expiry date and renewal state.
- States are `Active`, `Trial`, `PastDue`, `Expired`, and `Suspended`. A missed paid renewal enters a 7-day `PastDue` grace period; trials do not receive a grace period. After the grace period, fall back to Free unless renewed or assigned another plan. A manual suspension immediately applies Free quotas while preserving current data and access.
- During `Active`, `Trial`, and the paid-renewal grace period, enforce the assigned plan's company and member quotas. After fallback to Free, retain all existing companies, members, and normal access, but block additions/reactivations that exceed Free quotas. Never automatically delete data or deactivate members.
- Keep date checks authoritative in the API on every entitlement decision; background jobs may send reminders and record transitions but must not be required for expiry enforcement.
- Do not add a billing gateway or self-service checkout until a provider is selected and prices are provided. Keep nullable plan price fields configurable for later use. Provide a secure internal API workflow for assigning, changing, renewing, and suspending licenses.
- Do not put mutable quota values only in JWT claims; read current entitlements server-side so plan changes take effect without waiting for token expiry.

## Data model proposal

Add tenant-owned licensing records, with tenant isolation and audit history:

1. **LicensePlan**
   - Stable code and display name.
   - `MaxCompanies` and `MaxActiveMembers`, with an explicit representation for custom/unlimited limits.
   - Supported billing term (perpetual, monthly, annual, or custom) and trial eligibility/duration where applicable.
   - Active/available flag and timestamps.
2. **TenantLicense**
   - Tenant ID, plan ID, status, effective and expiry dates.
   - Optional grace-period end, renewal term, and next renewal date; store timestamps in UTC and make expiry semantics explicit.
   - Optional per-tenant company/member limit overrides for custom contracts.
   - Created/updated actor and timestamps; concurrency/version field.
3. **License history/audit**
   - Record assignments, upgrades, downgrades, renewals, suspensions, and overrides.
   - Reuse the existing audit conventions where practical; retain enough before/after details to explain quota decisions.

Use the repository's EF Core configuration and migration pattern. Enforce one current license per tenant and foreign-key ownership. Derive usage from tenant-scoped company and membership rows initially; avoid a denormalized counter unless profiling proves it is needed.

## API and server enforcement

1. Add an entitlement service that loads the tenant's current plan, status, and limits and returns current usage plus remaining capacity.
2. Enforce limits in the domain/application service paths, not only in the UI:
   - Before company creation in `CompanyAdministrationService`.
   - Before creating a new membership or adding an existing account in `TenantUserService`.
   - Before reactivating an inactive membership.
   - During registration, assign the default plan and confirm its limits cover the initial company and owner seat.
   - Restoring a workspace as a copy creates a new Trial license. If the backup contains more companies than the Trial permits, reject the restore without altering source or target data and record the denial in the source workspace audit log.
3. Make the quota check and create operation atomic. Serialize per-tenant limit-changing operations (for example with a transaction and tenant-scoped lock) so simultaneous requests cannot both pass a stale count and exceed the cap.
4. Return a consistent conflict response when a limit is reached, such as a stable error code plus `resource`, `current`, and `limit`. Preserve existing validation and authorization behavior.
5. Add an authenticated tenant endpoint such as `GET /api/v1/tenant/license` returning plan name, status, company usage/limit, active-member usage/limit, and any upgrade/renewal guidance. Only authorized workspace managers may change license assignments.
6. Never accept tenant ID, plan, or limit values from an ordinary user's request as authoritative; derive tenant identity from the authenticated request and restrict license administration to a trusted platform role or internal tool.
7. The internal API is `/api/v1/platform/licenses`: list plans and tenants, assign a plan to a tenant, and configure optional plan prices. Access is fail-closed and controlled by the comma-separated `LICENSING_PLATFORM_ADMIN_EMAILS` environment variable. Because tenant membership middleware still applies, an operator must also have an active membership in the selected workspace.
8. License assignment is audited. Starter/Business assignments accept monthly or annual terms; early renewal extends from the current expiry. Enterprise requires contract expiry and can use custom per-workspace limits. Plan pricing is nullable and initially empty; these endpoints do not create checkout sessions.

## ERP experience

- Show company usage and the company limit near the **Add company** action in Company settings.
- Show active-member usage and the seat limit near **Add team member** in Team members.
- Disable add actions at the limit for clear feedback, but treat the API response as authoritative in case of stale UI state or concurrent changes.
- On a rejected operation, explain which limit was reached and show the current usage/limit and next action (upgrade/contact administrator).
- Add an owner-facing license summary page or account panel for plan, status, limits, and renewal/expiry information.
- Show trial days remaining, upcoming expiry reminders, grace-period status, and the post-expiry Free limits. Explain that existing data remains available and which additions are blocked after expiry.
- Company and team settings show workspace usage, plan, status, expiry, and grace-period dates. The UI displays reminders at 30, 7, and 1 UTC calendar days before expiry and on the expiry date; email reminders are not sent by this release.
- Add an internal-only license administration flow for support staff to assign plans and overrides, with audit logging. Do not expose platform license administration through normal tenant roles.

## Existing-workspace migration and rollout

- Backfill every existing tenant to a non-expiring Legacy license whose limits equal its current company and active-member counts. Do not unexpectedly remove access or records during deployment; new quota-consuming actions require an upgrade.
- Tell owners what plan and usage were assigned. If a tenant is over a future plan's caps, preserve existing data and membership and block only additional quota-consuming actions until resolved.
- Roll out by applying the schema/backfill migration, verifying legacy limits against current usage, and configuring the platform-admin email allowlist. Quota enforcement is enabled immediately for new company/member additions and reactivations; the migration preserves all existing records and access.
- Log limit denials and license changes without logging unnecessary personal data.

## Implementation phases

1. **Product rules:** confirmed quota figures, plan terms, Trial policy, expiry/grace behavior, and post-expiry access are defined above. Prices/provider and invitation-seat reservation remain out of scope.
2. **Persistence and migration:** add plan/license entities, indexes, tenant scoping, migration, seed plan catalog, and safe legacy-license backfill.
3. **Entitlements and enforcement:** implement the entitlement service and atomic checks across registration, company creation, membership creation/addition, and reactivation.
4. **API and admin workflow:** add quota/status read API, explicit limit errors, and a restricted audited license assignment workflow.
5. **ERP surfaces:** add usage/limit indicators and clear upgrade or administrator guidance at company and team-member creation points.
6. **Rollout and monitoring:** deploy in report-only mode first, compare computed usage against plans, then enable enforcement for new additions.

## Acceptance criteria

- A tenant cannot create more companies or active memberships than its current license permits, including under concurrent requests.
- The Owner consumes a seat; inactive memberships do not, and reactivation is capacity-checked.
- Both member-creation routes enforce the same tenant seat limit.
- Registration assigns a license that permits the initial company and owner.
- Trial start/end, paid renewal, grace-period end, and Free fallback use consistent UTC boundaries and are enforced without relying on a background job.
- Expired licenses preserve existing data and access; only explicitly defined quota-consuming actions are blocked after the grace period.
- Quota checks cannot read or modify another tenant's usage or license.
- Existing tenants retain all companies, memberships, and access through migration; over-limit tenants are never silently truncated.
- License changes and denied quota operations return clear, stable API responses and auditable outcomes.
- ERP screens display accurate usage and limits and handle a server-side limit conflict without losing form data.
- Focused tests cover exact-limit success/failure, inactive membership, reactivation, registration, upgrades/downgrades, tenant isolation, concurrent additions, and legacy backfill.
