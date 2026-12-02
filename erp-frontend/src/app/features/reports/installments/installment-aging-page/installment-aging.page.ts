import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { take } from 'rxjs';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { InstallmentAgingReport } from '../../data-access/report.model';
import { FinancialReportService } from '../../data-access/report.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { InputComponent } from '../../../../shared/components/input/input.component';

@Component({
  selector: 'app-installment-aging-page',
  imports: [FormsModule, InputComponent],
  templateUrl: './installment-aging.page.html',
  styleUrls: [
    '../../../../shared/styles/feature-page.css',
    '../../aging/aging-report-page/aging-report.page.css',
  ],
})
export class InstallmentAgingPageComponent implements OnInit {
  readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);
  asOfDate = '';
  report: InstallmentAgingReport | null = null;
  loading = false;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly reports: FinancialReportService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      const asOfDate = params.get('asOfDate');
      this.asOfDate = asOfDate && /^\d{4}-\d{2}-\d{2}$/.test(asOfDate)
        ? asOfDate
        : new Date().toISOString().slice(0, 10);
      this.loadReport();
    });
  }

  formatAmount(amount: number, currencyCode: string): string {
    if (!Number.isFinite(amount)) return '—';
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: currencyCode,
      maximumFractionDigits: 2,
    }).format(amount);
  }

  onDateChange(): void {
    this.loadReport();
  }

  private loadReport(): void {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(this.asOfDate)) return;
    this.loading = true;
    this.reports.getInstallmentAging(this.asOfDate).pipe(
      take(1),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe({
      next: report => {
        this.report = report;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.notifications.error(errorMessage(error, 'Could not load installment aging.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }
}
