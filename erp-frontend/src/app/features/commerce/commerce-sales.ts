import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PageChange, PaginationComponent } from '../../shared/components/pagination/pagination.component';
import { PagedResult } from '../../shared/models/paged-result.model';
import { apiErrorMessage } from './api-error';
import { CommercePageBase } from './commerce-page-base';
import { Invoice } from './commerce-api.service';

@Component({
  selector: 'commerce-sales',
  imports: [CommonModule, PaginationComponent, RouterLink],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css', './commerce-sales.css'],
  templateUrl: './commerce-sales.html',
})
export class CommerceSales extends CommercePageBase implements OnInit {
  invoices: Invoice[] = [];
  invoicePage = 1;
  invoicePageSize = 25;
  totalInvoiceCount = 0;
  invoiceTotalPages = 0;
  invoicesLoading = false;
  invoicesError = '';

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loadPageData(
      company => this.api.getInvoicesPage(company.id, this.invoicePage, this.invoicePageSize),
      result => {
        this.setInvoicePage(result);
      },
      'Could not load sales activity.',
    );
  }

  onInvoicePageChange(change: PageChange): void {
    if (!this.company) return;
    this.invoicePage = change.page;
    this.invoicePageSize = change.pageSize;
    this.invoicesLoading = true;
    this.invoicesError = '';
    this.api.getInvoicesPage(this.company.id, this.invoicePage, this.invoicePageSize).subscribe({
      next: result => {
        this.setInvoicePage(result);
        this.invoicesLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.invoicesLoading = false;
        this.invoicesError = apiErrorMessage(error, 'Could not load sales invoices.');
        this.changeDetector.markForCheck();
      },
    });
  }

  statusClass(status: string): string {
    return status.toLowerCase().replace(/[^a-z0-9]+/g, '-');
  }

  private setInvoicePage(result: PagedResult<Invoice>): void {
    this.invoices = result.items;
    this.invoicePage = result.page;
    this.invoicePageSize = result.pageSize;
    this.totalInvoiceCount = result.totalCount;
    this.invoiceTotalPages = result.totalPages;
  }
}
