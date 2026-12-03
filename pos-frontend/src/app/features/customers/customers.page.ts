import { ChangeDetectionStrategy, ChangeDetectorRef, Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { PosApiService, PosCustomer } from '../../core/pos-api.service';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosNotificationService } from '../../core/pos-notification.service';
import { PosWorkspaceHeaderComponent } from '../../shared/pos-workspace-header.component';

const CUSTOMER_PAGE_SIZE = 25;

@Component({
  selector: 'pos-customers-page',
  imports: [FormsModule, PosWorkspaceHeaderComponent],
  templateUrl: './customers.page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CustomersPage implements OnInit {
  private readonly api = inject(PosApiService);
  private readonly auth = inject(PosAuthService);
  private readonly notifications = inject(PosNotificationService);
  private readonly changeDetector = inject(ChangeDetectorRef);

  customers: PosCustomer[] = [];
  loading = false;
  saving = false;
  formOpen = false;
  editingCustomer: PosCustomer | null = null;
  error = '';
  search = '';
  page = 1;
  totalCount = 0;
  totalPages = 0;
  customerName = '';
  email = '';
  phone = '';

  ngOnInit(): void {
    this.loadPage(1);
  }

  get firstItem(): number {
    return this.totalCount === 0 ? 0 : (this.page - 1) * CUSTOMER_PAGE_SIZE + 1;
  }

  get lastItem(): number {
    return Math.min(this.page * CUSTOMER_PAGE_SIZE, this.totalCount);
  }

  loadPage(page: number): void {
    if (this.loading) return;
    const companyId = this.auth.companyId();
    if (!companyId) {
      this.error = 'An active company is required to load customer loyalty points.';
      this.changeDetector.markForCheck();
      return;
    }
    this.loading = true;
    this.error = '';
    this.api.loadCustomersPage(companyId, page, CUSTOMER_PAGE_SIZE, this.search).subscribe({
      next: result => {
        this.customers = result.items;
        this.page = result.page;
        this.totalCount = result.totalCount;
        this.totalPages = result.totalPages;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = error instanceof Error ? error.message : 'Customers could not be loaded.';
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  searchCustomers(): void {
    if (!this.loading) this.loadPage(1);
  }

  toggleForm(): void {
    if (this.formOpen) {
      this.resetForm();
    } else {
      this.editingCustomer = null;
      this.customerName = '';
      this.email = '';
      this.phone = '';
      this.formOpen = true;
    }
    this.error = '';
    this.changeDetector.markForCheck();
  }

  editCustomer(customer: PosCustomer): void {
    this.editingCustomer = customer;
    this.customerName = customer.displayName;
    this.email = customer.email ?? '';
    this.phone = customer.phone ?? '';
    this.formOpen = true;
    this.error = '';
    this.changeDetector.markForCheck();
  }

  saveCustomer(): void {
    const displayName = this.customerName.trim();
    if (this.saving || !displayName) return;

    const editingCustomer = this.editingCustomer;
    this.saving = true;
    this.error = '';
    const request = editingCustomer
      ? this.api.updateCustomer(editingCustomer.id, {
        partyNo: editingCustomer.partyNo,
        displayName,
        isCustomer: editingCustomer.isCustomer,
        isSupplier: editingCustomer.isSupplier ?? false,
        email: this.email.trim() || null,
        phone: this.phone.trim() || null,
        defaultCurrencyCode: editingCustomer.defaultCurrencyCode ?? null,
      })
      : this.api.createCustomer({
        partyNo: null,
        displayName,
        email: this.email.trim() || null,
        phone: this.phone.trim() || null,
      });

    request.subscribe({
      next: customer => {
        this.resetForm();
        this.saving = false;
        this.notifications.success(`Customer ${customer.partyNo} ${editingCustomer ? 'updated' : 'created'}.`);
        this.loadPage(1);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = error instanceof Error ? error.message : 'The customer could not be created.';
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private resetForm(): void {
    this.formOpen = false;
    this.editingCustomer = null;
    this.customerName = '';
    this.email = '';
    this.phone = '';
  }
}
