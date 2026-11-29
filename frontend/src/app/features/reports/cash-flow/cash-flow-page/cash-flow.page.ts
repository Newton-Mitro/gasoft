import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { forkJoin } from 'rxjs';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { CashFlowClassification, CashFlowReport } from '../../data-access/report.model';
import { FinancialReportService } from '../../data-access/report.service';
import { NotificationService } from '../../../../shared/services/notification.service';

interface CashFlowVisual {
  label: string;
  amount: number;
  width: number;
}

@Component({
  selector: 'app-cash-flow-page',
  imports: [FormsModule, FieldValidationDirective, SearchableSelectDirective, InputComponent],
  templateUrl: './cash-flow.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './cash-flow.page.css'],
})
export class CashFlowPageComponent implements OnInit {
  readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);
  fromDate = `${new Date().getUTCFullYear()}-01-01`;
  toDate = new Date().toISOString().slice(0, 10);
  report: CashFlowReport | null = null;
  classifications: CashFlowClassification[] = [];
  method: 'direct' | 'indirect' = 'direct';
  activeView: 'overview' | 'statement' | 'cash-accounts' | 'classifications' = 'overview';
  loading = false;
  classificationsLoading = false;
  error = '';

  constructor(
    private readonly route: ActivatedRoute,
    private readonly reports: FinancialReportService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      const fromDate = params.get('fromDate');
      const toDate = params.get('toDate');
      if (fromDate && toDate && /^\d{4}-\d{2}-\d{2}$/.test(fromDate) && /^\d{4}-\d{2}-\d{2}$/.test(toDate)) {
        this.fromDate = fromDate;
        this.toDate = toDate;
      } else {
        this.fromDate = `${new Date().getUTCFullYear()}-01-01`;
        this.toDate = new Date().toISOString().slice(0, 10);
      }
      this.loadReport();
    });
  }

  onDateChange(): void {
    this.loadReport();
  }

  formatAmount(amount: number): string {
    if (!Number.isFinite(amount)) return '—';
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: this.report?.currencyCode ?? 'USD',
      maximumFractionDigits: 2,
    }).format(amount);
  }

  get selectedNetCashIncrease(): number {
    if (!this.report) return 0;
    return this.method === 'direct'
      ? this.report.direct.netCashIncrease
      : this.report.indirect.netCashIncrease;
  }

  get cashFlowVisuals(): CashFlowVisual[] {
    if (!this.report) return [];
    const values = this.method === 'direct'
      ? [
        { label: 'Operating', amount: this.report.direct.operating.net },
        { label: 'Investing', amount: this.report.direct.investing.net },
        { label: 'Financing', amount: this.report.direct.financing.net },
        { label: 'Unclassified', amount: this.report.direct.unclassified.net },
      ]
      : [
        { label: 'Operating', amount: this.report.indirect.operatingCashFlow },
        { label: 'Investing', amount: this.report.indirect.investingCashFlow },
        { label: 'Financing', amount: this.report.indirect.financingCashFlow },
        { label: 'Unclassified', amount: this.report.indirect.unclassifiedCashFlow },
      ];
    const maximum = Math.max(1, ...values.map(value => Math.abs(value.amount)));
    return values.map(value => ({
      ...value,
      width: value.amount === 0 ? 0 : Math.max(3, Math.abs(value.amount) / maximum * 100),
    }));
  }

  updateClassification(account: CashFlowClassification, category: string): void {
    const selectedCategory = category || null;
    this.classificationsLoading = true;
    this.error = '';
    this.reports.updateCashFlowClassification(account.accountId, selectedCategory).subscribe({
      next: () => {
        this.classifications = this.classifications.map(item =>
          item.accountId === account.accountId ? { ...item, cashFlowCategory: selectedCategory } : item);
        this.classificationsLoading = false;
        this.notifications.success(`Cash flow classification updated for ${account.name}.`);
        this.loadReport();
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not save this account classification.'));
        this.classificationsLoading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadReport(): void {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(this.fromDate) ||
      !/^\d{4}-\d{2}-\d{2}$/.test(this.toDate)) return;
    if (this.fromDate > this.toDate) {
      this.error = 'The end date must be on or after the start date.';
      return;
    }
    this.loading = true;
    this.error = '';
    forkJoin({
      report: this.reports.getCashFlow({ fromDate: this.fromDate, toDate: this.toDate }),
      classifications: this.reports.getCashFlowClassifications(),
    }).subscribe({
      next: result => {
        this.report = result.report;
        this.classifications = result.classifications;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load the cash flow report.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }
}
