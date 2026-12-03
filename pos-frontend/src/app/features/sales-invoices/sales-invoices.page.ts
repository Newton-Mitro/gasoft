import { ChangeDetectionStrategy, ChangeDetectorRef, Component, OnInit, inject } from '@angular/core';
import { PosApiService, PosSalesInvoice, PosSalesInvoiceDetails } from '../../core/pos-api.service';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosWorkspaceHeaderComponent } from '../../shared/pos-workspace-header.component';

const INVOICE_PAGE_SIZE = 25;

@Component({
  selector: 'pos-sales-invoices-page',
  imports: [PosWorkspaceHeaderComponent],
  templateUrl: './sales-invoices.page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SalesInvoicesPage implements OnInit {
  private readonly api = inject(PosApiService);
  private readonly auth = inject(PosAuthService);
  private readonly changeDetector = inject(ChangeDetectorRef);

  invoices: PosSalesInvoice[] = [];
  viewingInvoice: PosSalesInvoice | null = null;
  invoiceDetails: PosSalesInvoiceDetails | null = null;
  detailsLoading = false;
  detailsError = '';
  loading = false;
  error = '';
  page = 1;
  totalCount = 0;
  totalPages = 0;
  private detailsRequestId = 0;

  ngOnInit(): void {
    this.loadPage(1);
  }

  get firstItem(): number {
    return this.totalCount === 0 ? 0 : (this.page - 1) * INVOICE_PAGE_SIZE + 1;
  }

  get lastItem(): number {
    return Math.min(this.page * INVOICE_PAGE_SIZE, this.totalCount);
  }

  formattedDate(value: string): string {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? value : new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' }).format(date);
  }

  formattedAmount(amount: number, currencyCode: string): string {
    return new Intl.NumberFormat(undefined, { style: 'currency', currency: currencyCode }).format(amount);
  }

  showInvoice(invoice: PosSalesInvoice): void {
    this.viewingInvoice = invoice;
    this.invoiceDetails = null;
    this.detailsError = '';
    this.loadInvoiceDetails(invoice);
  }

  closeInvoice(): void {
    this.detailsRequestId++;
    this.viewingInvoice = null;
    this.invoiceDetails = null;
    this.detailsLoading = false;
    this.detailsError = '';
  }

  retryInvoiceDetails(): void {
    if (this.viewingInvoice) this.loadInvoiceDetails(this.viewingInvoice);
  }

  loadPage(page: number): void {
    const companyId = this.auth.companyId();
    if (!companyId || this.loading) return;
    this.loading = true;
    this.error = '';
    this.api.loadSalesInvoicesPage(companyId, page, INVOICE_PAGE_SIZE).subscribe({
      next: result => {
        this.invoices = result.items;
        this.page = result.page;
        this.totalCount = result.totalCount;
        this.totalPages = result.totalPages;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = error instanceof Error ? error.message : 'Sales invoices could not be loaded.';
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadInvoiceDetails(invoice: PosSalesInvoice): void {
    const companyId = this.auth.companyId();
    const requestId = ++this.detailsRequestId;
    if (!companyId) {
      this.detailsLoading = false;
      this.detailsError = 'An active company is required to view invoice details.';
      this.changeDetector.markForCheck();
      return;
    }

    this.detailsLoading = true;
    this.detailsError = '';
    this.api.loadSalesInvoice(companyId, invoice.id).subscribe({
      next: result => {
        if (requestId !== this.detailsRequestId) return;
        this.invoiceDetails = {
          ...result,
          customerName: invoice.customerName,
          customerNumber: invoice.customerNumber,
        };
        this.detailsLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        if (requestId !== this.detailsRequestId) return;
        this.detailsError = error instanceof Error ? error.message : 'Invoice details could not be loaded.';
        this.detailsLoading = false;
        this.changeDetector.markForCheck();
      },
    });
  }
}
