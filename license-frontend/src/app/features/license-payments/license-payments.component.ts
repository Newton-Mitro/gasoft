import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { debounceTime, Subject } from 'rxjs';
import { LicenseAdminService, PagedResult, PlatformLicensePayment } from '../../core/license-admin.service';

const PAYMENT_STATUSES = ['Initiated', 'Completed', 'Failed', 'Cancelled', 'RequiresReview'] as const;

@Component({
  standalone: true,
  imports: [FormsModule],
  templateUrl: './license-payments.component.html',
  styleUrl: './license-payments.component.css',
})
export class LicensePaymentsComponent implements OnInit {
  private readonly licensing = inject(LicenseAdminService);
  private readonly searchChanges = new Subject<string>();
  private requestSequence = 0;

  readonly statuses = PAYMENT_STATUSES;
  readonly payments = signal<PlatformLicensePayment[]>([]);
  readonly page = signal(1);
  readonly pageSize = signal(25);
  readonly totalCount = signal(0);
  readonly totalPages = signal(0);
  readonly loading = signal(true);
  readonly loadError = signal('');
  searchTerm = '';
  selectedStatus = '';

  constructor() {
    this.searchChanges.pipe(
      debounceTime(300),
      takeUntilDestroyed(),
    ).subscribe(() => {
      this.page.set(1);
      this.refresh();
    });
  }

  ngOnInit(): void {
    this.refresh();
  }

  get rangeStart(): number {
    return this.totalCount() === 0 ? 0 : (this.page() - 1) * this.pageSize() + 1;
  }

  get rangeEnd(): number {
    return Math.min(this.page() * this.pageSize(), this.totalCount());
  }

  refresh(): void {
    const requestId = ++this.requestSequence;
    this.loading.set(true);
    this.loadError.set('');
    this.licensing.getPaymentsPage(
      this.page(),
      this.pageSize(),
      this.searchTerm.trim(),
      this.selectedStatus,
    ).subscribe({
      next: (result: PagedResult<PlatformLicensePayment>) => {
        if (requestId !== this.requestSequence) return;
        this.payments.set(result.items);
        this.page.set(result.page);
        this.pageSize.set(result.pageSize);
        this.totalCount.set(result.totalCount);
        this.totalPages.set(result.totalPages);
        this.loading.set(false);
      },
      error: error => {
        if (requestId !== this.requestSequence) return;
        this.loadError.set(this.errorMessage(error));
        this.loading.set(false);
      },
    });
  }

  onSearchChanged(value: string): void {
    this.searchTerm = value;
    this.requestSequence++;
    this.loading.set(true);
    this.loadError.set('');
    this.searchChanges.next(value);
  }

  onStatusChanged(value: string): void {
    if (value && !PAYMENT_STATUSES.some(status => status === value)) return;
    this.selectedStatus = value;
    this.page.set(1);
    this.refresh();
  }

  onPageSizeChanged(value: string): void {
    const size = Number(value);
    if (![10, 25, 50, 100].includes(size)) return;
    this.pageSize.set(size);
    this.page.set(1);
    this.refresh();
  }

  goToPage(page: number): void {
    if (page < 1 || page > this.totalPages() || page === this.page()) return;
    this.page.set(page);
    this.refresh();
  }

  statusClass(status: string): string {
    return `status-${status.toLowerCase().replace(/[^a-z0-9-]/g, '-')}`;
  }

  amountLabel(payment: PlatformLicensePayment): string {
    return `${payment.currencyCode} ${payment.amount.toLocaleString(undefined, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    })}`;
  }

  dateTimeLabel(value: string): string {
    const date = new Date(value);
    return Number.isNaN(date.getTime())
      ? '—'
      : new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' }).format(date);
  }

  private errorMessage(error: unknown): string {
    if (error instanceof HttpErrorResponse && error.status === 403) {
      return 'Access denied. Confirm this account is authorized for platform license administration.';
    }
    return 'Could not load license payment records.';
  }
}
