import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { CommercePageBase } from './commerce-page-base';
import { CommerceOrder, Invoice, Party, Product } from './commerce-api.service';

interface InvoiceActivityPoint {
  key: string;
  label: string;
  count: number;
  x: number;
  y: number;
  height: number;
}

interface OrderStatusPoint {
  status: string;
  label: string;
  count: number;
  share: number;
}

@Component({
  selector: 'commerce-overview',
  imports: [CommonModule, RouterLink],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css'],
  templateUrl: './commerce-overview.html',
})
export class CommerceOverview extends CommercePageBase implements OnInit {
  products: Product[] = [];
  invoices: Invoice[] = [];
  orders: CommerceOrder[] = [];
  parties: Party[] = [];

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loadPageData(
      company => forkJoin({
        products: this.api.getProducts(company.id),
        invoices: this.api.getInvoices(company.id),
        orders: this.api.getCommerceOrders(company.id),
        customers: this.api.getCustomers(),
      }),
      result => {
        this.products = result.products;
        this.invoices = result.invoices;
        this.orders = result.orders;
        this.parties = result.customers;
      },
      'Could not load commerce overview data.',
    );
  }

  get customerCount(): number {
    return this.parties.filter(party => party.isCustomer).length;
  }

  get recentInvoices(): Invoice[] {
    return [...this.invoices]
      .sort((left, right) => right.invoiceDate.localeCompare(left.invoiceDate))
      .slice(0, 5);
  }

  get totalSales(): number {
    return this.invoices.reduce((total, invoice) => total + invoice.grandTotal, 0);
  }

  get invoiceActivity(): InvoiceActivityPoint[] {
    const now = new Date();
    const months = Array.from({ length: 6 }, (_, index) =>
      new Date(now.getFullYear(), now.getMonth() - 5 + index, 1));
    const monthKeys = new Set(months.map(month =>
      `${month.getFullYear()}-${String(month.getMonth() + 1).padStart(2, '0')}`));
    const counts = new Map<string, number>();

    for (const invoice of this.invoices) {
      const match = /^(\d{4})-(\d{2})/.exec(invoice.invoiceDate);
      if (!match) continue;
      const month = Number(match[2]);
      if (month < 1 || month > 12) continue;
      const key = `${match[1]}-${match[2]}`;
      if (monthKeys.has(key)) counts.set(key, (counts.get(key) ?? 0) + 1);
    }

    const maxCount = Math.max(0, ...counts.values());
    return months.map((month, index) => {
      const key = `${month.getFullYear()}-${String(month.getMonth() + 1).padStart(2, '0')}`;
      const count = counts.get(key) ?? 0;
      const height = maxCount ? Math.round((count / maxCount) * 116) : 0;
      return {
        key,
        label: month.toLocaleDateString(undefined, { month: 'short' }),
        count,
        x: 50 + index * 96,
        y: 170 - height,
        height,
      };
    });
  }

  get invoiceActivityTotal(): number {
    return this.invoiceActivity.reduce((total, month) => total + month.count, 0);
  }

  get orderStatusActivity(): OrderStatusPoint[] {
    const counts = new Map<string, number>();
    for (const order of this.orders) {
      const status = order.status.trim() || 'Unknown';
      counts.set(status, (counts.get(status) ?? 0) + 1);
    }

    const total = this.orders.length;
    return [...counts.entries()]
      .sort(([leftStatus, leftCount], [rightStatus, rightCount]) =>
        rightCount - leftCount || leftStatus.localeCompare(rightStatus))
      .map(([status, count]) => ({
        status,
        label: status.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[_-]+/g, ' '),
        count,
        share: total ? (count / total) * 100 : 0,
      }));
  }

  statusClass(status: string): string {
    return status.toLowerCase().replace(/[^a-z0-9]+/g, '-');
  }

  initials(value: string): string {
    return value.trim().split(/\s+/).slice(0, 2).map(part => part[0] ?? '').join('').toUpperCase();
  }
}
