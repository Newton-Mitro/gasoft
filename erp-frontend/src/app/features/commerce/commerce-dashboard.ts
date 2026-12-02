import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, DestroyRef, inject, OnInit } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { HotToastService } from '@ngxpert/hot-toast';
import { appBrandingConfig } from '../../app-branding.config';
import { apiErrorMessage } from './api-error';
import { AuthService } from '../../core/auth.service';
import { InputComponent } from '../../shared/components/input/input.component';
import { PageChange, PaginationComponent } from '../../shared/components/pagination/pagination.component';
import {
  CommerceApiService,
  CommerceOrder,
  CommerceStoreSettings,
  Company,
  CreateCustomer,
  Invoice,
  Party,
  Product,
} from './commerce-api.service';

type View = 'overview' | 'orders' | 'sales' | 'customers' | 'storeSettings';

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

const viewByRoute: Record<string, View> = {
  overview: 'overview',
  orders: 'orders',
  sales: 'sales',
  customers: 'customers',
  'store-settings': 'storeSettings',
};

@Component({
  selector: 'commerce-dashboard',
  imports: [CommonModule, FormsModule, RouterLink, InputComponent, PaginationComponent],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrl: '../../shared/styles/feature-page.css',
  templateUrl: './commerce-dashboard.html',
})
export class CommerceDashboard implements OnInit {
  readonly auth = inject(AuthService);
  private readonly api = inject(CommerceApiService);
  private readonly toast = inject(HotToastService);
  private readonly changeDetector = inject(ChangeDetectorRef);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  view: View = 'overview';
  company: Company | null = null;
  products: Product[] = [];
  parties: Party[] = [];
  invoices: Invoice[] = [];
  orders: CommerceOrder[] = [];
  totalOrderCount = 0;
  orderPage = 1;
  orderPageSize = 25;
  orderTotalPages = 0;
  storeSettings: CommerceStoreSettings | null = null;
  storeSettingsForm = {
    storeSlug: '',
    isEnabled: false,
    cashOnDeliveryEnabled: true,
    sslCommerzEnabled: false,
    stripeEnabled: false,
  };
  search = '';
  loading = true;
  ordersLoading = false;
  saving = false;
  error = '';
  customerDialog = false;
  customerForm = { displayName: '', email: '', phone: '' };

  ngOnInit(): void {
    this.route.paramMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(params => {
        const routeView = params.get('view');
        if (routeView && viewByRoute[routeView]) {
          const previousView = this.view;
          this.view = viewByRoute[routeView];
          this.search = '';
          this.changeDetector.markForCheck();
          if (this.company && previousView !== this.view) {
            this.error = '';
            this.orders = [];
            this.totalOrderCount = 0;
            this.orderTotalPages = 0;
            if (this.view === 'orders') this.loadOrdersPage(this.company.id);
            else if (this.view === 'overview') this.loadOverviewOrders(this.company.id);
          }
        } else {
          void this.router.navigate(['/commerce/overview']);
        }
      });

    this.api.getCompanies().subscribe({
      next: companies => {
        const selected = companies.find(company => company.id === this.auth.companyId()) ?? companies[0];
        if (!selected) {
          this.loading = false;
          this.error = 'Your workspace does not have a company set up yet.';
          this.changeDetector.markForCheck();
          return;
        }

        this.auth.updateCompanyId(selected.id);
        this.loadCompany(selected.id);
      },
      error: error => {
        this.loading = false;
        this.error = apiErrorMessage(error, 'Could not load your workspace companies.');
        this.changeDetector.markForCheck();
      },
    });
  }

  setView(view: View): void {
    this.search = '';
    const path = view === 'storeSettings' ? 'store-settings' : view;
    void this.router.navigate(['/commerce', path]);
  }

  get storefrontUrl(): string {
    const slug = this.storeSettings?.storeSlug ?? this.storeSettingsForm.storeSlug;
    return slug
      ? `${appBrandingConfig.commerceAppUrl.replace(/\/+$/, '')}/shop/${encodeURIComponent(slug)}`
      : '';
  }

  get customers(): Party[] {
    return this.parties.filter(party => party.isCustomer);
  }

  get filteredCustomers(): Party[] {
    const query = this.search.trim().toLowerCase();
    return this.customers.filter(customer =>
      `${customer.displayName} ${customer.email ?? ''} ${customer.partyNo}`.toLowerCase().includes(query),
    );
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
    const months = Array.from({ length: 6 }, (_, index) => new Date(now.getFullYear(), now.getMonth() - 5 + index, 1));
    const monthKeys = new Set(months.map(month => `${month.getFullYear()}-${String(month.getMonth() + 1).padStart(2, '0')}`));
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
        rightCount - leftCount || leftStatus.localeCompare(rightStatus),
      )
      .map(([status, count]) => ({
        status,
        label: status.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[_-]+/g, ' '),
        count,
        share: total ? (count / total) * 100 : 0,
      }));
  }

  saveCustomer(): void {
    const name = this.customerForm.displayName.trim();
    if (!name) return;
    const payload: CreateCustomer = {
      partyNo: `WEB-${Date.now()}`,
      displayName: name,
      isCustomer: true,
      isSupplier: false,
      email: this.customerForm.email.trim() || null,
      phone: this.customerForm.phone.trim() || null,
      defaultCurrencyCode: this.company?.functionalCurrencyCode ?? null,
    };
    this.saving = true;
    this.api.createCustomer(payload).subscribe({
      next: customer => {
        this.parties = [...this.parties, customer];
        this.saving = false;
        this.customerDialog = false;
        this.customerForm = { displayName: '', email: '', phone: '' };
        this.toast.success('Customer added to Gasoft.', {
          className: 'app-toast app-toast-success',
        });
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not create this customer.'), {
          className: 'app-toast app-toast-error',
        });
        this.changeDetector.markForCheck();
      },
    });
  }

  saveStoreSettings(): void {
    const companyId = this.company?.id;
    if (!companyId || !this.storeSettingsForm.storeSlug.trim()) return;
    this.saving = true;
    this.api.saveCommerceStoreSettings(companyId, this.storeSettingsForm).subscribe({
      next: settings => {
        this.storeSettings = settings;
        this.storeSettingsForm = {
          storeSlug: settings.storeSlug,
          isEnabled: settings.isEnabled,
          cashOnDeliveryEnabled: settings.cashOnDeliveryEnabled,
          sslCommerzEnabled: settings.sslCommerzEnabled,
          stripeEnabled: settings.stripeEnabled,
        };
        this.saving = false;
        this.toast.success(settings.isEnabled ? 'Your public store is published.' : 'Store settings saved.', {
          className: 'app-toast app-toast-success',
        });
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not save your store settings.'), {
          className: 'app-toast app-toast-error',
        });
        this.changeDetector.markForCheck();
      },
    });
  }

  fulfillOrder(order: CommerceOrder): void {
    const companyId = this.company?.id;
    if (!companyId || order.id === undefined || order.status !== 'AwaitingFulfillment') return;
    const isCashOnDelivery = order.paymentMethod === 'CashOnDelivery';
    const confirmation = isCashOnDelivery
      ? 'Confirm you collected the cash on delivery. Gasoft will post the sale and reduce inventory.'
      : 'Fulfill this paid order? Gasoft will post the sale and reduce inventory.';
    if (!window.confirm(confirmation)) return;
    this.saving = true;
    this.api.fulfillCommerceOrder(companyId, order.id, isCashOnDelivery).subscribe({
      next: () => {
        this.saving = false;
        this.toast.success('Order fulfilled and recorded in Gasoft.', {
          className: 'app-toast app-toast-success',
        });
        this.loadCompany(companyId);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not fulfill this order.'), {
          className: 'app-toast app-toast-error',
        });
        this.changeDetector.markForCheck();
      },
    });
  }

  onOrderPageChange(change: PageChange): void {
    const companyId = this.company?.id;
    if (!companyId) return;
    this.orderPage = change.page;
    this.orderPageSize = change.pageSize;
    this.loadOrdersPage(companyId);
  }

  closeDialogs(): void {
    if (this.saving) return;
    this.customerDialog = false;
  }

  statusClass(status: string): string {
    return status.toLowerCase().replace(/[^a-z0-9]+/g, '-');
  }

  initials(value: string): string {
    return value.trim().split(/\s+/).slice(0, 2).map(part => part[0] ?? '').join('').toUpperCase();
  }

  customerName(partyId: number): string {
    return this.parties.find(party => party.id === partyId)?.displayName ?? 'Customer';
  }

  loadCompany(companyId: number): void {
    this.loading = true;
    this.error = '';
    this.ordersLoading = this.view === 'orders' || this.view === 'overview';
    forkJoin({
      company: this.api.getCompany(companyId),
      products: this.api.getProducts(companyId),
      invoices: this.api.getInvoices(companyId),
      customers: this.api.getCustomers(),
      storeSettings: this.api.getCommerceStoreSettings(companyId),
    }).subscribe({
      next: result => {
        this.company = result.company;
        this.products = result.products;
        this.invoices = result.invoices;
        this.parties = result.customers;
        this.storeSettings = result.storeSettings;
        this.storeSettingsForm = {
          storeSlug: result.storeSettings.storeSlug,
          isEnabled: result.storeSettings.isEnabled,
          cashOnDeliveryEnabled: result.storeSettings.cashOnDeliveryEnabled,
          sslCommerzEnabled: result.storeSettings.sslCommerzEnabled,
          stripeEnabled: result.storeSettings.stripeEnabled,
        };
        this.loading = false;
        this.changeDetector.markForCheck();
        if (this.view === 'orders') this.loadOrdersPage(companyId);
        else if (this.view === 'overview') this.loadOverviewOrders(companyId);
        else {
          this.orders = [];
          this.ordersLoading = false;
        }
      },
      error: error => {
        this.loading = false;
        this.ordersLoading = false;
        this.error = apiErrorMessage(error, 'Could not load commerce data for this company.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadOrdersPage(companyId: number): void {
    this.ordersLoading = true;
    this.api.getCommerceOrdersPage(companyId, this.orderPage, this.orderPageSize).subscribe({
      next: result => {
        this.orders = result.items;
        this.orderPage = result.page;
        this.orderPageSize = result.pageSize;
        this.totalOrderCount = result.totalCount;
        this.orderTotalPages = result.totalPages;
        this.ordersLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.orders = [];
        this.totalOrderCount = 0;
        this.orderTotalPages = 0;
        this.ordersLoading = false;
        this.error = apiErrorMessage(error, 'Could not load store orders.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadOverviewOrders(companyId: number): void {
    this.ordersLoading = true;
    this.api.getCommerceOrders(companyId).subscribe({
      next: orders => {
        this.orders = orders;
        this.ordersLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.orders = [];
        this.ordersLoading = false;
        this.error = apiErrorMessage(error, 'Could not load commerce order activity.');
        this.changeDetector.markForCheck();
      },
    });
  }

}
