import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { combineLatest, forkJoin, Subscription } from 'rxjs';
import { AccountingPeriodOption, OptionDataService } from '../../../../shared/data/option-data.service';
import { PageChange, PaginationComponent } from '../../../../shared/components/pagination/pagination.component';
import { Choice } from '../../../../shared/models/shared.models';
import { NotificationService } from '../../../../shared/services/notification.service';
import { errorMessage } from '../../../../shared/utils/page-utils';
import {
  Installment,
  InstallmentEligibleInvoice,
  InstallmentSale,
  InstallmentSaleSummary,
} from '../installment-sale.model';
import { InstallmentSaleService } from '../installment-sale.service';

type DetailAction = 'collection' | 'reschedule' | null;

@Component({
  selector: 'app-installment-sales-page',
  imports: [FormsModule, RouterLink, PaginationComponent],
  templateUrl: './installment-sales.page.html',
  styleUrls: [
    '../../../../shared/styles/feature-page.css',
    './installment-sales.page.css',
  ],
})
export class InstallmentSalesPageComponent implements OnInit, OnDestroy {
  readonly notifications = inject(NotificationService);
  readonly indexPath = '/installment-sales';
  pageSize = 25;
  eligiblePageSize = 10;

  rows: InstallmentSaleSummary[] = [];
  eligibleInvoices: InstallmentEligibleInvoice[] = [];
  selectedInvoice: InstallmentEligibleInvoice | null = null;
  detail: InstallmentSale | null = null;
  page = 1;
  totalCount = 0;
  totalPages = 0;
  eligiblePage = 1;
  eligibleTotalCount = 0;
  eligibleTotalPages = 0;
  search = '';
  appliedSearch = '';
  statusFilter = '';
  eligibleSearch = '';
  eligibleAppliedSearch = '';
  downPaymentAmount = '0';
  installmentCount = 4;
  cadence: 'Monthly' | 'Weekly' = 'Monthly';
  showCreate = false;
  detailAction: DetailAction = null;
  collectionAmounts: Record<number, string> = {};
  rescheduleDates: Record<number, string> = {};
  paymentNumber = '';
  paymentDate = todayDate();
  paymentMethod = 'Cash';
  journals: Choice[] = [];
  periods: AccountingPeriodOption[] = [];
  assetAccounts: Choice[] = [];
  journalId = '';
  accountingPeriodId = '';
  cashAccountId = '';
  controlAccountId = '';
  loading = false;
  eligibleLoading = false;
  optionsLoading = false;
  saving = false;
  error = '';
  detailId: number | null = null;
  private routeSubscription?: Subscription;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly router: Router,
    private readonly installmentSales: InstallmentSaleService,
    private readonly optionData: OptionDataService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.routeSubscription = combineLatest([
      this.route.paramMap,
      this.route.queryParamMap,
    ]).subscribe(([params, query]) => {
      const id = Number(params.get('recordId'));
      this.detailId = Number.isSafeInteger(id) && id > 0 ? id : null;
      this.error = '';
      if (this.detailId !== null) {
        this.showCreate = false;
        this.loadDetail();
      } else {
        this.detail = null;
        this.loadRows();
        if (query.get('create') === '1') this.openCreate(query.get('invoiceNumber') ?? '');
      }
    });
  }

  ngOnDestroy(): void {
    this.routeSubscription?.unsubscribe();
  }

  applyFilters(): void {
    this.page = 1;
    this.appliedSearch = this.search.trim();
    this.loadRows();
  }

  onPageChange(change: PageChange): void {
    this.page = change.page;
    this.pageSize = change.pageSize;
    this.loadRows();
  }

  openCreate(search = ''): void {
    this.showCreate = true;
    this.selectedInvoice = null;
    this.eligiblePage = 1;
    this.eligibleSearch = search;
    this.eligibleAppliedSearch = search.trim();
    this.downPaymentAmount = '0';
    this.installmentCount = 4;
    this.cadence = 'Monthly';
    this.loadEligibleInvoices();
  }

  closeCreate(): void {
    this.showCreate = false;
    this.selectedInvoice = null;
  }

  applyEligibleSearch(): void {
    this.eligiblePage = 1;
    this.eligibleAppliedSearch = this.eligibleSearch.trim();
    this.loadEligibleInvoices();
  }

  onEligiblePageChange(change: PageChange): void {
    this.eligiblePage = change.page;
    this.eligiblePageSize = change.pageSize;
    this.loadEligibleInvoices();
  }

  selectInvoice(invoice: InstallmentEligibleInvoice): void {
    this.selectedInvoice = invoice;
  }

  createPlan(): void {
    if (!this.selectedInvoice || this.saving) return;
    const downPayment = Number(this.downPaymentAmount);
    if (!Number.isFinite(downPayment) || downPayment < 0 ||
      downPayment >= this.selectedInvoice.outstandingAmount ||
      !Number.isSafeInteger(this.installmentCount) || this.installmentCount < 2 ||
      this.installmentCount > 120) {
      this.error = 'Use a down payment from zero up to (but not including) the outstanding balance, and choose 2–120 payments.';
      return;
    }

    this.saving = true;
    this.error = '';
    this.installmentSales.create({
      salesInvoiceId: this.selectedInvoice.id,
      invoiceRevision: this.selectedInvoice.revision,
      downPaymentAmount: downPayment,
      installmentCount: this.installmentCount,
      cadence: this.cadence,
    }).subscribe({
      next: plan => {
        this.saving = false;
        this.notifications.success('Installment plan created.');
        this.closeCreate();
        void this.router.navigate([this.indexPath, plan.id]);
      },
      error: error => this.handleError(error, 'Could not create the installment plan.'),
    });
  }

  openCollection(): void {
    if (!this.detail || this.detail.status !== 'Active') return;
    this.detailAction = 'collection';
    this.collectionAmounts = Object.fromEntries(
      this.detail.installments
        .filter(row => row.remainingAmount > 0)
        .map(row => [row.id, '']),
    );
    this.paymentDate = todayDate();
    this.paymentNumber = `INS-${this.detail.id}-${Date.now()}`;
    this.paymentMethod = 'Cash';
    this.loadPostingOptions();
  }

  collectPayment(): void {
    if (!this.detail || this.saving) return;
    const allocations = Object.entries(this.collectionAmounts)
      .map(([installmentId, amount]) => ({
        installmentId: Number(installmentId),
        amount: Number(amount),
      }))
      .filter(allocation => Number.isFinite(allocation.amount) && allocation.amount > 0);
    if (!allocations.length ||
      allocations.some(allocation => {
        const row = this.detail?.installments.find(item => item.id === allocation.installmentId);
        return !row || allocation.amount > row.remainingAmount;
      }) ||
      !isPositiveId(Number(this.journalId)) ||
      !isPositiveId(Number(this.accountingPeriodId)) ||
      !isPositiveId(Number(this.cashAccountId)) ||
      !isPositiveId(Number(this.controlAccountId)) ||
      !this.paymentNumber.trim() ||
      !isDateOnly(this.paymentDate)) {
      this.error = 'Choose a positive amount no greater than each installment balance, a valid date, and all posting accounts.';
      return;
    }

    this.saving = true;
    this.error = '';
    this.installmentSales.collect(this.detail.id, {
      expectedRevision: this.detail.revision,
      paymentNumber: this.paymentNumber.trim(),
      paymentDate: this.paymentDate,
      paymentMethod: this.paymentMethod,
      journalId: Number(this.journalId),
      accountingPeriodId: Number(this.accountingPeriodId),
      cashAccountId: Number(this.cashAccountId),
      controlAccountId: Number(this.controlAccountId),
      allocations,
    }).subscribe({
      next: result => {
        this.detail = result.plan;
        this.saving = false;
        this.detailAction = null;
        this.notifications.success(`Collection ${result.payment.paymentNumber} posted.`);
        this.changeDetector.markForCheck();
      },
      error: error => this.handleError(error, 'Could not post this installment collection.'),
    });
  }

  openReschedule(): void {
    if (!this.detail || this.detail.status !== 'Active') return;
    this.detailAction = 'reschedule';
    this.rescheduleDates = Object.fromEntries(
      this.detail.installments
        .filter(row => row.paidAmount === 0 && row.remainingAmount > 0)
        .map(row => [row.id, row.dueDate]),
    );
  }

  saveSchedule(): void {
    if (!this.detail || this.saving) return;
    const dueDates = Object.entries(this.rescheduleDates)
      .filter(([id, dueDate]) =>
        this.detail?.installments.find(row => row.id === Number(id))?.dueDate !== dueDate)
      .map(([installmentId, dueDate]) => ({
        installmentId: Number(installmentId),
        dueDate,
      }));
    if (!dueDates.length || dueDates.some(change => !isDateOnly(change.dueDate))) {
      this.error = 'Change at least one unpaid due date and enter valid dates.';
      return;
    }

    this.saving = true;
    this.error = '';
    this.installmentSales.reschedule(this.detail.id, {
      expectedRevision: this.detail.revision,
      dueDates,
    }).subscribe({
      next: plan => {
        this.detail = plan;
        this.saving = false;
        this.detailAction = null;
        this.notifications.success('Installment schedule updated.');
        this.changeDetector.markForCheck();
      },
      error: error => this.handleError(error, 'Could not reschedule the installments.'),
    });
  }

  async cancelPlan(): Promise<void> {
    if (!this.detail || this.detail.status !== 'Active' || this.saving) return;
    const confirmed = await this.notifications.confirm({
      title: 'Cancel this installment plan?',
      text: 'Posted receipts and schedule history will be preserved. Future dues will stop.',
      confirmButtonText: 'Cancel plan',
      confirmButtonVariant: 'danger',
    });
    if (!confirmed || !this.detail) return;
    this.saving = true;
    this.error = '';
    this.installmentSales.cancel(this.detail.id, this.detail.revision).subscribe({
      next: plan => {
        this.detail = plan;
        this.saving = false;
        this.detailAction = null;
        this.notifications.success('Installment plan cancelled.');
        this.changeDetector.markForCheck();
      },
      error: error => this.handleError(error, 'Could not cancel the installment plan.'),
    });
  }

  formatAmount(value: number, currencyCode: string): string {
    return `${currencyCode} ${new Intl.NumberFormat(undefined, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value)}`;
  }

  formatDate(value: string | null): string {
    if (!value) return '—';
    const date = new Date(`${value}T00:00:00`);
    return Number.isNaN(date.valueOf())
      ? value
      : new Intl.DateTimeFormat(undefined, { year: 'numeric', month: 'short', day: 'numeric' }).format(date);
  }

  canReschedule(installment: Installment): boolean {
    return installment.paidAmount === 0 && installment.remainingAmount > 0;
  }

  get nextDueDate(): string | null {
    return this.detail?.installments
      .filter(item => item.remainingAmount > 0)
      .sort((left, right) => left.dueDate.localeCompare(right.dueDate))[0]?.dueDate ?? null;
  }

  private loadRows(): void {
    this.loading = true;
    this.installmentSales.getPage(this.page, this.pageSize, this.appliedSearch, this.statusFilter).subscribe({
      next: result => {
        this.rows = result.items;
        this.page = result.page;
        this.totalCount = result.totalCount;
        this.totalPages = result.totalPages;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => this.handleError(error, 'Could not load installment plans.'),
    });
  }

  private loadEligibleInvoices(): void {
    this.eligibleLoading = true;
    this.installmentSales.getEligibleInvoices(
      this.eligiblePage,
      this.eligiblePageSize,
      this.eligibleAppliedSearch,
    ).subscribe({
      next: result => {
        this.eligibleInvoices = result.items;
        this.eligiblePage = result.page;
        this.eligibleTotalCount = result.totalCount;
        this.eligibleTotalPages = result.totalPages;
        this.eligibleLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => this.handleError(error, 'Could not load eligible invoices.'),
    });
  }

  private loadDetail(): void {
    if (this.detailId === null) return;
    this.loading = true;
    this.detail = null;
    this.installmentSales.getById(this.detailId).subscribe({
      next: plan => {
        this.detail = plan;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => this.handleError(error, 'Could not load this installment plan.'),
    });
  }

  private loadPostingOptions(): void {
    this.optionsLoading = true;
    this.error = '';
    forkJoin({
      journals: this.optionData.getOptions('journals'),
      periods: this.optionData.getAccountingPeriodOptions(),
      assetAccounts: this.optionData.getAccountOptionsByType('Asset'),
    }).subscribe({
      next: options => {
        this.journals = options.journals;
        this.periods = options.periods.filter(period => period.status === 'Open');
        this.assetAccounts = options.assetAccounts;
        this.optionsLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.optionsLoading = false;
        this.handleError(error, 'Could not load journal, period, and asset account options.');
      },
    });
  }

  private handleError(error: unknown, fallback: string): void {
    const message = errorMessage(error, fallback);
    this.error = message;
    this.notifications.error(message);
    this.loading = false;
    this.eligibleLoading = false;
    this.optionsLoading = false;
    this.saving = false;
    this.changeDetector.markForCheck();
  }
}

function isPositiveId(value: number): boolean {
  return Number.isSafeInteger(value) && value > 0;
}

function isDateOnly(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const date = new Date(`${value}T00:00:00.000Z`);
  return !Number.isNaN(date.valueOf()) && date.toISOString().slice(0, 10) === value;
}

function todayDate(): string {
  return new Date().toISOString().slice(0, 10);
}
