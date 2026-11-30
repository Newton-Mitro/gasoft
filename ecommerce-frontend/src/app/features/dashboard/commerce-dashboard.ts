import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, inject, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { HotToastService } from '@ngxpert/hot-toast';
import { apiErrorMessage } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import {
  Category,
  CommerceApiService,
  CommerceOrder,
  CommerceStoreSettings,
  Company,
  CreateCustomer,
  CreateProduct,
  Invoice,
  Party,
  Product,
  UnitOfMeasure,
} from '../../core/commerce-api.service';

type View = 'overview' | 'products' | 'orders' | 'sales' | 'customers' | 'storeSettings';

@Component({
  selector: 'commerce-dashboard',
  imports: [CommonModule, FormsModule],
  templateUrl: './commerce-dashboard.html',
})
export class CommerceDashboard implements OnInit {
  readonly auth = inject(AuthService);
  private readonly api = inject(CommerceApiService);
  private readonly toast = inject(HotToastService);
  private readonly changeDetector = inject(ChangeDetectorRef);

  view: View = 'overview';
  companies: Company[] = [];
  company: Company | null = null;
  categories: Category[] = [];
  units: UnitOfMeasure[] = [];
  products: Product[] = [];
  parties: Party[] = [];
  invoices: Invoice[] = [];
  orders: CommerceOrder[] = [];
  storeSettings: CommerceStoreSettings | null = null;
  storeSettingsForm = {
    storeSlug: '',
    isEnabled: false,
    cashOnDeliveryEnabled: true,
    sslCommerzEnabled: false,
  };
  search = '';
  loading = true;
  saving = false;
  error = '';
  productDialog = false;
  customerDialog = false;
  editingProductId: number | null = null;
  productForm = this.emptyProductForm();
  customerForm = { displayName: '', email: '', phone: '' };

  ngOnInit(): void {
    this.api.getCompanies().subscribe({
      next: companies => {
        this.companies = companies;
        const selected = companies.find(company => company.id === this.auth.companyId()) ?? companies[0];
        if (!selected) {
          this.loading = false;
          this.error = 'Your workspace does not have a company set up yet.';
          this.changeDetector.markForCheck();
          return;
        }
        this.auth.setCompany(selected.id);
        this.loadCompany(selected.id);
      },
      error: error => {
        this.loading = false;
        this.error = apiErrorMessage(error, 'Could not load your workspace companies.');
        this.changeDetector.markForCheck();
      },
    });
  }

  selectCompany(companyId: number): void {
    if (!companyId || companyId === this.company?.id) return;
    this.auth.setCompany(companyId);
    this.loadCompany(companyId);
  }

  setView(view: View): void {
    this.view = view;
    this.search = '';
  }

  get storefrontUrl(): string {
    const slug = this.storeSettings?.storeSlug ?? this.storeSettingsForm.storeSlug;
    return slug ? `${window.location.origin}/shop/${encodeURIComponent(slug)}` : '';
  }

  get filteredProducts(): Product[] {
    const query = this.search.trim().toLowerCase();
    return query
      ? this.products.filter(product => `${product.name} ${product.sku}`.toLowerCase().includes(query))
      : this.products;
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

  openNewProduct(): void {
    this.editingProductId = null;
    this.productForm = this.emptyProductForm();
    this.productDialog = true;
  }

  editProduct(product: Product): void {
    this.editingProductId = product.id;
    this.productForm = {
      categoryId: product.categoryId,
      sku: product.sku,
      name: product.name,
      baseUnitCode: product.baseUnitCode,
      costingMethod: product.costingMethod === 'FIFO' ? 'FIFO' : 'AVCO',
      unitSellingPrice: product.unitSellingPrice,
    };
    this.productDialog = true;
  }

  saveProduct(): void {
    const companyId = this.company?.id;
    if (!companyId || !this.productForm.categoryId || !this.productForm.baseUnitCode) {
      this.toast.error('Choose a product category and unit.');
      return;
    }
    this.saving = true;
    const payload: CreateProduct = {
      ...this.productForm,
      categoryId: Number(this.productForm.categoryId),
      unitSellingPrice: this.productForm.unitSellingPrice === null ? null : Number(this.productForm.unitSellingPrice),
    };
    const request = this.editingProductId
      ? this.api.updateProduct(companyId, this.editingProductId, payload)
      : this.api.createProduct(companyId, payload);
    request.subscribe({
      next: () => {
        this.saving = false;
        this.productDialog = false;
        this.toast.success(this.editingProductId ? 'Product updated.' : 'Product added to the catalog.');
        this.loadCompany(companyId);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not save this product.'));
        this.changeDetector.markForCheck();
      },
    });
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
        this.toast.success('Customer added to Gasoft.');
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not create this customer.'));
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
        };
        this.saving = false;
        this.toast.success(settings.isEnabled ? 'Your public store is published.' : 'Store settings saved.');
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not save your store settings.'));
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
        this.toast.success('Order fulfilled and recorded in Gasoft.');
        this.loadCompany(companyId);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not fulfill this order.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  closeDialogs(): void {
    if (this.saving) return;
    this.productDialog = false;
    this.customerDialog = false;
  }

  signOut(): void {
    this.auth.logout();
  }

  statusClass(status: string): string {
    return status.toLowerCase().replace(/[^a-z0-9]+/g, '-');
  }

  initials(value: string): string {
    return value.trim().split(/\s+/).slice(0, 2).map(part => part[0] ?? '').join('').toUpperCase();
  }

  categoryName(categoryId: number): string {
    return this.categories.find(category => category.id === categoryId)?.name ?? '—';
  }

  customerName(partyId: number): string {
    return this.parties.find(party => party.id === partyId)?.displayName ?? 'Customer';
  }

  loadCompany(companyId: number): void {
    this.loading = true;
    this.error = '';
    forkJoin({
      company: this.api.getCompany(companyId),
      products: this.api.getProducts(companyId),
      invoices: this.api.getInvoices(companyId),
      orders: this.api.getCommerceOrders(companyId),
      customers: this.api.getCustomers(),
      categories: this.api.getCategories(),
      units: this.api.getUnits(),
      storeSettings: this.api.getCommerceStoreSettings(companyId),
    }).subscribe({
      next: result => {
        this.company = result.company;
        this.products = result.products;
        this.invoices = result.invoices;
        this.orders = result.orders;
        this.parties = result.customers;
        this.categories = result.categories;
        this.units = result.units;
        this.storeSettings = result.storeSettings;
        this.storeSettingsForm = {
          storeSlug: result.storeSettings.storeSlug,
          isEnabled: result.storeSettings.isEnabled,
          cashOnDeliveryEnabled: result.storeSettings.cashOnDeliveryEnabled,
          sslCommerzEnabled: result.storeSettings.sslCommerzEnabled,
        };
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.loading = false;
        this.error = apiErrorMessage(error, 'Could not load commerce data for this company.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private emptyProductForm(): CreateProduct {
    return {
      categoryId: 0,
      sku: '',
      name: '',
      baseUnitCode: '',
      costingMethod: 'FIFO',
      unitSellingPrice: null,
    };
  }
}
