# Installment Sale Implementation Plan

## Goal

Let a company sell to a customer on an agreed payment schedule, track each due date and collection, and preserve the existing invoice, payment, and general-ledger records as the accounting source of truth.

## Confirmed release scope

- Support installment plans in both ERP and POS, linked to posted sales invoices.
- Treat the full invoice total as the sale principal. Do not create a second invoice or a second revenue journal for the plan.
- Support monthly and weekly schedules, an optional down payment, and currency-rounded installments with any remainder on the final installment.
- Record collections through the existing customer payment and allocation workflow, then post them to the cash and receivable accounts.
- Show upcoming, partially paid, overdue, and completed installments.
- Exclude interest and fees. A down payment is the only amount collected at POS checkout; an unpaid balance is not represented as a tender.
- Require a named customer for POS installment sales. A zero down payment is supported without creating a zero-value payment.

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

### 1. Confirmed business rules

- ERP and POS integration are in scope.
- Cadence is monthly or weekly. The first due date is the sale/invoice date; monthly dates stay anchored to the original day, or to month-end when the original date is month-end.
- A down payment is optional and due immediately. It counts as one payment in the total installment count; when no down payment is specified, the first equal installment is due on the invoice date.
- Partial collections and early payoff are allowed. No interest or fees are charged.
- Do not create a plan on an invoice that already has credits or refunds. If a credit or refund is posted after plan creation, preserve posted receipts and reconcile the remaining unpaid schedule to the adjusted invoice balance.
- Rescheduling changes unpaid due dates only and preserves posted collection history. Cancelling stops future dues without deleting the plan, schedule, or posted receipts.
- POS installment sales require a named customer. Checkout posts the invoice and inventory issue atomically with the optional down payment; the remaining receivable is tracked by the plan, never by a fake tender.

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
- Extend the existing POS transaction to create the plan and optional down-payment receipt atomically with the posted invoice and inventory issue.
- Reuse existing currency, payment, invoice-balance, journal, accounting-period, and authorization validations rather than duplicating their rules.
- Return explicit validation/conflict errors for overpayments, mismatched customers/currencies, closed periods, duplicate plan creation, and stale revisions.
- Suggested routes: `/api/v1/companies/{companyId}/installment-sales/page`, `/installment-sales/{id}`, and `/installment-sales/{id}/collections`.

### 4. ERP experience

- Add an **Installment sales** index with server-side pagination, customer/invoice search, and status filters.
- Add a create flow from an eligible posted invoice with down payment, cadence, and total payment count. The first due date follows the invoice-date rule above.
- Add a detail view showing invoice summary, schedule, paid/remaining totals, next due date, and overdue state.
- Add a collection form that captures amount, payment date/method, journal, accounting period, and cash account; allow partial payment only if business rules permit it.
- Reuse shared pagination, validation, notification, and option-data components. Do not expose editing of posted financial history.

### 5. Reporting and customer communication

- Add installment due/overdue summaries without double-counting the invoice in receivables or sales reports.
- Reconcile plan outstanding totals with the invoice balance and posted payment allocations.
- Add reminder emails only after the schedule rules and email delivery configuration are agreed; reminders must not initiate payments.

## Acceptance criteria

- A plan can be created only for an eligible posted invoice in the caller's tenant/company.
- Scheduled amounts sum exactly to the invoice balance covered by the plan, with currency rounding handled deterministically.
- A collection creates one posted receipt, one invoice allocation, and one balanced journal entry; retries cannot duplicate a collection.
- An installment becomes paid only from posted collection allocations. Partial collections and overpayment attempts behave according to the agreed rules.
- Invoice/plan totals remain consistent after credits, refunds, cancellations, and completed plans.
- Tenant isolation, company isolation, concurrency, month-end dates, leap years, rounding, and invalid schedule inputs have focused tests.
- The ERP index uses server-side pagination and the detail view shows accurate upcoming and overdue states.
- POS installment checkout posts the invoice and inventory issue, creates a schedule, and collects only the optional down payment for a named customer.
- Existing invoice, payment, POS, and reporting behavior remains unchanged for transactions without installment plans.

