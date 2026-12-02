import { ChangeDetectorRef, Component, DestroyRef, OnDestroy, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { Observable, Subscription } from 'rxjs';
import { InputComponent } from '../../../shared/components/input/input.component';
import { FieldValidationDirective } from '../../../shared/directives/field-validation.directive';
import { NotificationService } from '../../../shared/services/notification.service';
import { errorMessage } from '../../../shared/utils/page-utils';
import { PartyService } from '../../business-operations/parties/party.service';
import { Party } from '../../business-operations/parties/party.model';
import { FiscalYear } from '../../general-ledger/fiscal-years/fiscal-year.model';
import { FiscalYearService } from '../../general-ledger/fiscal-years/fiscal-year.service';
import {
  CustomerStatementReport,
  FixedAssetDepreciationReport,
  InventoryMovementReport,
  InventoryValuationReport,
  ReportFilters,
  RetainedEarningsRollForwardReport,
  SalesPurchasingAnalysisReport,
  TaxSummaryReport,
} from '../data-access/report.model';
import { FinancialReportService } from '../data-access/report.service';

type AdditionalReportKind =
  | 'retained-earnings'
  | 'inventory-valuation'
  | 'inventory-movements'
  | 'tax-summary'
  | 'sales-analysis'
  | 'purchasing-analysis'
  | 'customer-statement'
  | 'fixed-asset-depreciation';

const REPORT_DETAILS: Record<AdditionalReportKind, { title: string; description: string }> = {
  'retained-earnings': {
    title: 'Retained earnings roll-forward',
    description: 'Reconcile beginning retained earnings, current-year income, distributions, and the closing balance.',
  },
  'inventory-valuation': {
    title: 'Inventory valuation',
    description: 'Review quantities and inventory value by item and warehouse as of a selected date.',
  },
  'inventory-movements': {
    title: 'Inventory movements',
    description: 'Inspect stock receipts and issues with their recorded movement costs.',
  },
  'tax-summary': {
    title: 'Tax summary',
    description: 'Compare taxable sales and purchases, output tax, and input tax by currency.',
  },
  'sales-analysis': {
    title: 'Sales analysis',
    description: 'Analyze posted sales and credit-note adjustments by customer and transaction currency.',
  },
  'purchasing-analysis': {
    title: 'Purchasing analysis',
    description: 'Analyze posted purchase bills by supplier and transaction currency.',
  },
  'customer-statement': {
    title: 'Customer statement',
    description: 'Review a customer’s opening balance, transactions, and closing balance by currency.',
  },
  'fixed-asset-depreciation': {
    title: 'Fixed asset depreciation',
    description: 'Review acquisition cost, accumulated depreciation, and net book value as of a selected date.',
  },
};

@Component({
  selector: 'app-additional-reports-page',
  imports: [FormsModule, FieldValidationDirective, InputComponent],
  templateUrl: './additional-reports.page.html',
  styleUrls: ['../../../shared/styles/feature-page.css', './additional-reports.page.css'],
})
export class AdditionalReportsPageComponent implements OnInit, OnDestroy {
  readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  kind: AdditionalReportKind | null = null;
  title = '';
  description = '';
  fromDate = `${new Date().getUTCFullYear()}-01-01`;
  toDate = new Date().toISOString().slice(0, 10);
  asOfDate = new Date().toISOString().slice(0, 10);
  fiscalYears: FiscalYear[] = [];
  customers: Party[] = [];
  selectedFiscalYearId: number | null = null;
  selectedCustomerId: number | null = null;
  retainedEarnings: RetainedEarningsRollForwardReport | null = null;
  inventoryValuation: InventoryValuationReport | null = null;
  inventoryMovements: InventoryMovementReport | null = null;
  taxSummary: TaxSummaryReport | null = null;
  tradingAnalysis: SalesPurchasingAnalysisReport | null = null;
  customerStatement: CustomerStatementReport | null = null;
  fixedAssetDepreciation: FixedAssetDepreciationReport | null = null;
  loading = false;
  error = '';
  private reportSubscription?: Subscription;
  private referencesLoaded = false;
  private routeFiscalYearId: number | null = null;
  private routeCustomerId: number | null = null;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly reports: FinancialReportService,
    private readonly fiscalYearService: FiscalYearService,
    private readonly partyService: PartyService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    const kind = this.route.snapshot.data['reportKind'];
    if (typeof kind !== 'string' || !isAdditionalReportKind(kind)) {
      this.error = 'This report is not configured correctly.';
      return;
    }

    this.kind = kind;
    this.title = REPORT_DETAILS[this.kind].title;
    this.description = REPORT_DETAILS[this.kind].description;
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      this.fromDate = validDate(params.get('fromDate')) ?? `${new Date().getUTCFullYear()}-01-01`;
      this.toDate = validDate(params.get('toDate')) ?? new Date().toISOString().slice(0, 10);
      this.asOfDate = validDate(params.get('asOfDate')) ?? new Date().toISOString().slice(0, 10);
      this.routeFiscalYearId = positiveId(params.get('fiscalYearId'));
      this.routeCustomerId = positiveId(params.get('customerId'));
      if (this.referencesLoaded) this.applyReferenceSelection();
      if (!this.requiresReferenceData()) this.loadReport();
    });

    if (this.kind === 'retained-earnings') {
      this.fiscalYearService.getAll().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: fiscalYears => {
          this.fiscalYears = fiscalYears;
          this.referencesLoaded = true;
          this.applyReferenceSelection();
          this.changeDetector.markForCheck();
        },
        error: error => this.showLoadError(error, 'Could not load fiscal years.'),
      });
    } else if (this.kind === 'customer-statement') {
      this.partyService.getAll().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: parties => {
          this.customers = parties.filter(party => party.isCustomer);
          this.referencesLoaded = true;
          this.applyReferenceSelection();
          this.changeDetector.markForCheck();
        },
        error: error => this.showLoadError(error, 'Could not load customers.'),
      });
    } else {
      this.loadReport();
    }
  }

  ngOnDestroy(): void {
    this.reportSubscription?.unsubscribe();
  }

  onFilterChange(): void {
    this.loadReport();
  }

  formatCurrency(value: number, currencyCode = this.currencyCode): string {
    if (!Number.isFinite(value)) return '—';
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: currencyCode,
      maximumFractionDigits: 2,
    }).format(value);
  }

  get currencyCode(): string {
    return this.retainedEarnings?.currencyCode
      ?? this.inventoryValuation?.currencyCode
      ?? this.inventoryMovements?.currencyCode
      ?? this.fixedAssetDepreciation?.currencyCode
      ?? 'USD';
  }

  private loadReport(): void {
    if (!this.kind) return;
    if (this.kind === 'retained-earnings') {
      if (this.selectedFiscalYearId === null) {
        this.cancelReport();
        return;
      }
      this.executeReport(
        this.reports.getRetainedEarningsRollForward(this.selectedFiscalYearId),
        report => this.retainedEarnings = report,
      );
      return;
    }
    if (this.kind === 'customer-statement') {
      if (this.selectedCustomerId === null) {
        this.cancelReport();
        return;
      }
      if (!this.validateDateRange()) return;
      this.executeReport(
        this.reports.getCustomerStatement(this.selectedCustomerId, this.dateFilters),
        report => this.customerStatement = report,
      );
      return;
    }
    if (this.kind === 'inventory-valuation' || this.kind === 'fixed-asset-depreciation') {
      if (!/^\d{4}-\d{2}-\d{2}$/.test(this.asOfDate)) {
        this.invalidateFilter('Choose a valid report date.');
        return;
      }
      if (this.kind === 'inventory-valuation') {
        this.executeReport(
          this.reports.getInventoryValuation(this.asOfDate),
          report => this.inventoryValuation = report,
        );
      } else {
        this.executeReport(
          this.reports.getFixedAssetDepreciation(this.asOfDate),
          report => this.fixedAssetDepreciation = report,
        );
      }
      return;
    }
    if (!this.validateDateRange()) return;

    const filters = this.dateFilters;
    if (this.kind === 'inventory-movements') {
      this.executeReport(this.reports.getInventoryMovements(filters), report => this.inventoryMovements = report);
    } else if (this.kind === 'tax-summary') {
      this.executeReport(this.reports.getTaxSummary(filters), report => this.taxSummary = report);
    } else if (this.kind === 'sales-analysis') {
      this.executeReport(this.reports.getSalesAnalysis(filters), report => this.tradingAnalysis = report);
    } else if (this.kind === 'purchasing-analysis') {
      this.executeReport(this.reports.getPurchasingAnalysis(filters), report => this.tradingAnalysis = report);
    }
  }

  private get dateFilters(): ReportFilters {
    return { fromDate: this.fromDate, toDate: this.toDate };
  }

  private validateDateRange(): boolean {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(this.fromDate) || !/^\d{4}-\d{2}-\d{2}$/.test(this.toDate)) {
      this.invalidateFilter('Choose a valid start and end date.');
      return false;
    }
    if (this.fromDate > this.toDate) {
      this.invalidateFilter('The end date must be on or after the start date.');
      return false;
    }
    return true;
  }

  private invalidateFilter(message: string): void {
    this.cancelReport();
    this.error = message;
  }

  private cancelReport(): void {
    this.reportSubscription?.unsubscribe();
    this.clearReports();
    this.loading = false;
    this.changeDetector.markForCheck();
  }

  private executeReport<T>(request: Observable<T>, update: (report: T) => void): void {
    this.reportSubscription?.unsubscribe();
    this.clearReports();
    this.loading = true;
    this.error = '';
    this.reportSubscription = request.subscribe({
      next: report => {
        update(report);
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => this.showLoadError(error, `Could not load the ${this.title.toLowerCase()}.`),
    });
  }

  private showLoadError(error: unknown, fallback: string): void {
    this.error = '';
    this.notifications.error(errorMessage(error, fallback));
    this.loading = false;
    this.changeDetector.markForCheck();
  }

  private clearReports(): void {
    this.retainedEarnings = null;
    this.inventoryValuation = null;
    this.inventoryMovements = null;
    this.taxSummary = null;
    this.tradingAnalysis = null;
    this.customerStatement = null;
    this.fixedAssetDepreciation = null;
  }

  private requiresReferenceData(): boolean {
    return this.kind === 'retained-earnings' || this.kind === 'customer-statement';
  }

  private applyReferenceSelection(): void {
    if (this.kind === 'retained-earnings') {
      if (this.routeFiscalYearId !== null &&
        !this.fiscalYears.some(year => year.id === this.routeFiscalYearId)) {
        this.error = 'The selected fiscal year is no longer available.';
        this.cancelReport();
        return;
      }
      this.selectedFiscalYearId = this.routeFiscalYearId ?? this.fiscalYears[0]?.id ?? null;
    } else if (this.kind === 'customer-statement') {
      if (this.routeCustomerId !== null &&
        !this.customers.some(customer => customer.id === this.routeCustomerId)) {
        this.error = 'The selected customer is no longer available.';
        this.cancelReport();
        return;
      }
      this.selectedCustomerId = this.routeCustomerId ?? this.customers[0]?.id ?? null;
    }

    if (this.referencesLoaded && this.selectedReferenceId() !== null) this.loadReport();
  }

  private selectedReferenceId(): number | null {
    return this.kind === 'retained-earnings'
      ? this.selectedFiscalYearId
      : this.kind === 'customer-statement'
        ? this.selectedCustomerId
        : null;
  }
}

function isAdditionalReportKind(value: string): value is AdditionalReportKind {
  return Object.hasOwn(REPORT_DETAILS, value);
}

function validDate(value: string | null): string | null {
  return value && /^\d{4}-\d{2}-\d{2}$/.test(value) ? value : null;
}

function positiveId(value: string | null): number | null {
  if (!value || !/^[1-9]\d*$/.test(value)) return null;
  const parsed = Number(value);
  return Number.isSafeInteger(parsed) ? parsed : null;
}
