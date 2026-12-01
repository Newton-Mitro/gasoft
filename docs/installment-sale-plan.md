# Installment Sale Implementation Plan

## Goal

Let a company sell to a customer on an agreed payment schedule, track each due date and collection, and preserve the existing invoice, payment, and general-ledger records as the accounting source of truth.

## Recommended MVP scope

- Start in ERP with installment plans linked to posted sales invoices.
- Treat the full invoice total as the sale principal. Do not create a second invoice or a second revenue journal for the plan.
- Support an optional down payment and fixed monthly installments, with the final installment adjusted for currency rounding.
- Record collections through the existing customer payment and allocation workflow, then post them to the cash and receivable accounts.
- Show upcoming, partially paid, overdue, and completed installments.
- Exclude interest, late fees, automatic bank/card debits, and POS checkout from the first release.

The POS checkout currently requires tenders to equal the full amount due and posts the invoice, payment, and inventory issue together. Installment checkout should be a later phase rather than weakening that paid-in-full flow.

## Existing foundation

- [`SalesInvoice`](../src/Gasoft.Domain/Entities/SalesInvoice.cs) already stores the customer, invoice total, due date, allocated amount, credits, refunds, and posting status.
- [`BillingService.Invoices`](../src/Gasoft.Infrastructure/Persistence/BillingService.Invoices.cs) posts the invoice total to receivables and its revenue/tax accounts.
- [`Payment`](../src/Gasoft.Domain/Entities/Payment.cs) and [`PaymentAllocation`](../src/Gasoft.Domain/Entities/PaymentAllocation.cs) represent customer receipts and their invoice allocations.
- [`BillingService.Payments`](../src/Gasoft.Infrastructure/Persistence/BillingService.Payments.cs) validates invoice/customer/currency compatibility and posts receipts to cash and receivables.
- The ERP has shared paginated index patterns, reusable form controls, account/currency lookups, and existing invoice/payment screens.

There are no installment-plan entities or endpoints today.

## Proposed accounting and domain design

### Source of truth

Keep the posted sales invoice as the receivable and revenue record. The installment plan describes how the customer is expected to settle that invoice; it must not increase the invoice total or create additional revenue.

Each installment collection should use the existing `Payment` and `PaymentAllocation` path. A plan-specific collection operation should create, allocate, and post the receipt in one transaction so an installment is not marked paid while its receipt remains an unposted draft.

### Data model

Add:

1. **InstallmentSale**
   - Tenant and company ownership.
   - Unique link to one sales invoice, plan number, status, schedule settings, revision, and audit timestamps.
   - Status values such as `Active`, `Completed`, and `Cancelled`; derive delinquency from due dates and remaining amounts instead of storing an `Overdue` plan status.
2. **Installment**
   - Tenant/company ownership, plan ID, sequence, due date, and scheduled amount.
   - Unique sequence per plan.
3. **PaymentAllocation link**
   - Optional installment ID on an invoice payment allocation so a collection can be attributed to the installment it settles.
   - Validate that the installment belongs to the same plan, invoice, tenant, and company. Keep the existing invoice-versus-bill allocation constraint intact.

Calculate paid amounts from allocations belonging to **posted** payments. Do not treat a draft allocation as a completed collection. Keep payment history immutable; do not delete or rewrite posted payments when a plan changes.

### Schedule rules

- Validate that the invoice is posted, belongs to the selected company/customer, and has a positive outstanding balance.
- Require the down payment to be between zero and the outstanding invoice balance.
- Generate due dates using a documented calendar rule (including month-end and leap-year cases).
- Round schedule amounts to the invoice currency's supported precision. Put any remainder on the final installment so scheduled amounts exactly equal the invoice balance.
- Show each installment's scheduled amount, posted amount paid, remaining amount, due date, and derived state (`Upcoming`, `Due`, `Partially paid`, `Paid`, or `Overdue`).
- Define how credit notes and refunds affect unpaid installments before enabling plans on invoices that can be adjusted. Preserve paid history and never let the scheduled outstanding amount exceed the invoice's valid outstanding balance.

## Implementation phases

### 1. Confirm business rules

Before schema work, confirm:

- Whether installment sales are ERP-only initially or required at POS launch.
- Supported cadence (monthly only for MVP, or weekly/other intervals too).
- Whether the first due date is the sale date or a separately selected date.
- Whether a down payment is optional and whether it is due immediately.
- How to handle credit notes, refunds, cancellations, early payoff, and rescheduling.
- Whether interest or fees are ever required. If yes, determine their accounting treatment before adding them.

Recommended MVP: ERP-only, no interest/fees, optional down payment, monthly schedule, no automatic debit.

### 2. Domain, persistence, and migration

- Add plan and installment entities, tenant/company-scoped relationships, indexes, uniqueness constraints, decimal precision, status constraints, and revision/concurrency support.
- Add the optional installment reference to payment allocations and enforce same-plan/same-invoice relationships in application validation.
- Add `DbSet` configuration and an EF Core migration.
- Ensure tenant query filters and company-scoped foreign keys prevent cross-tenant or cross-company links.

### 3. Application services and API

- Add request/response models and an installment-sale service abstraction.
- Implement server-side paged listing and plan detail/schedule retrieval.
- Create plans only for eligible posted invoices; make schedule creation transactional and idempotent.
- Add a plan-specific collection operation that records a customer payment, attributes it to one or more installments, posts the journal entry, and updates plan status atomically.
- Reuse existing currency, payment, invoice-balance, journal, accounting-period, and authorization validations rather than duplicating their rules.
- Return explicit validation/conflict errors for overpayments, mismatched customers/currencies, closed periods, duplicate plan creation, and stale revisions.
- Suggested routes: `/api/v1/companies/{companyId}/installment-sales/page`, `/installment-sales/{id}`, and `/installment-sales/{id}/collections`.

### 4. ERP experience

- Add an **Installment sales** index with server-side pagination, customer/invoice search, and status filters.
- Add a create flow from an eligible posted invoice with down payment, cadence, installment count, and first due date.
- Add a detail view showing invoice summary, schedule, paid/remaining totals, next due date, and overdue state.
- Add a collection form that captures amount, payment date/method, journal, accounting period, and cash account; allow partial payment only if business rules permit it.
- Reuse shared pagination, validation, notification, and option-data components. Do not expose editing of posted financial history.

### 5. Reporting and customer communication

- Add installment due/overdue summaries without double-counting the invoice in receivables or sales reports.
- Reconcile plan outstanding totals with the invoice balance and posted payment allocations.
- Add reminder emails only after the schedule rules and email delivery configuration are agreed; reminders must not initiate payments.

### 6. POS integration (follow-up)

- Design a separate POS workflow for a down payment plus receivable balance.
- Update checkout validation and the atomic invoice/payment/inventory transaction together; do not represent the unpaid balance as a fake tender.
- Define inventory handoff, receipt wording, customer eligibility, and installment plan creation before exposing this in the cashier flow.

## Acceptance criteria

- A plan can be created only for an eligible posted invoice in the caller's tenant/company.
- Scheduled amounts sum exactly to the invoice balance covered by the plan, with currency rounding handled deterministically.
- A collection creates one posted receipt, one invoice allocation, and one balanced journal entry; retries cannot duplicate a collection.
- An installment becomes paid only from posted collection allocations. Partial collections and overpayment attempts behave according to the agreed rules.
- Invoice/plan totals remain consistent after credits, refunds, cancellations, and completed plans.
- Tenant isolation, company isolation, concurrency, month-end dates, leap years, rounding, and invalid schedule inputs have focused tests.
- The ERP index uses server-side pagination and the detail view shows accurate upcoming and overdue states.
- Existing invoice, payment, POS, and reporting behavior remains unchanged for transactions without installment plans.

