import { ChangeDetectorRef, Component, HostListener, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { errorMessage } from '../../shared/utils/page-utils';
import { ThemeService } from '../../shared/theme/theme.service';
import { AuthenticatedImageComponent } from '../../shared/components/authenticated-image/authenticated-image.component';
import { NotificationService } from '../../shared/services/notification.service';
import { SearchableSelectDirective } from '../../shared/directives/searchable-select.directive';
import { NotificationInboxComponent } from './notification-inbox.component';
import { AiAssistantComponent } from '../../shared/components/ai-assistant/ai-assistant.component';
import { appBrandingConfig } from '../../app-branding.config';
import { ApplicationSwitcherComponent } from '../../shared/components/application-switcher/application-switcher.component';

interface CompanyOption {
  id: number;
  code: string;
  legalName: string;
  functionalCurrencyCode: string;
  logoUrl: string | null;
}

interface NavLink {
  label: string;
  path: string;
  icon: string;
  adminOnly?: boolean;
}

interface NavSection {
  label: string;
  links: NavLink[];
}

@Component({
  selector: 'app-shell',
  imports: [
    FormsModule,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    AuthenticatedImageComponent,
    SearchableSelectDirective,
    NotificationInboxComponent,
    AiAssistantComponent,
    ApplicationSwitcherComponent,
  ],
  styleUrl: './shell.css',
  templateUrl: './shell.html',
})
export class Shell {
  readonly notifications = inject(NotificationService);
  readonly appName = appBrandingConfig.appName;

  mobileNavOpen = false;
  topbarProfileMenuOpen = false;
  readonly companies = signal<CompanyOption[]>([]);
  readonly companyLoadError = signal('');
  readonly sections: NavSection[] = [
    { label: 'WORKSPACE', links: [{ label: 'Overview', path: '/dashboard', icon: 'fa-house' }] },
    {
      label: 'SALES & RECEIVABLES',
      links: [
        { label: 'Customer directory', path: '/customers', icon: 'fa-users' },
        { label: 'Sales quotes', path: '/sales-quotes', icon: 'fa-file-signature' },
        { label: 'Sales invoices', path: '/sales-invoices', icon: 'fa-file-invoice-dollar' },
        { label: 'Installment sales', path: '/installment-sales', icon: 'fa-calendar-check' },
        { label: 'Credit notes', path: '/sales-credit-notes', icon: 'fa-file-circle-minus' },
      ],
    },
    {
      label: 'PURCHASING & PAYABLES',
      links: [
        { label: 'Supplier directory', path: '/suppliers', icon: 'fa-truck' },
        { label: 'Purchase orders', path: '/purchase-orders', icon: 'fa-cart-shopping' },
        { label: 'Purchase bills', path: '/purchase-bills', icon: 'fa-receipt' },
      ],
    },
    {
      label: 'INVENTORY',
      links: [
        { label: 'Item categories', path: '/inventory/categories', icon: 'fa-tags' },
        { label: 'Items', path: '/inventory/items', icon: 'fa-box' },
        { label: 'Warehouses', path: '/inventory/warehouses', icon: 'fa-warehouse' },
        {
          label: 'Stock movements',
          path: '/inventory/movements',
          icon: 'fa-arrow-right-arrow-left',
        },
        { label: 'Inventory counts', path: '/inventory/counts', icon: 'fa-clipboard-check' },
        { label: 'Stock balances', path: '/inventory/balances', icon: 'fa-scale-balanced' },
      ],
    },
    {
      label: 'COMMERCE',
      links: [
        { label: 'Commerce overview', path: '/commerce/overview', icon: 'fa-store', adminOnly: true },
        { label: 'Store orders', path: '/commerce/orders', icon: 'fa-bag-shopping', adminOnly: true },
        { label: 'Sales activity', path: '/commerce/sales', icon: 'fa-chart-line', adminOnly: true },
        { label: 'Store profile', path: '/commerce/store-settings/profile', icon: 'fa-gear', adminOnly: true },
        { label: 'Features', path: '/commerce/store-settings/features', icon: 'fa-sliders', adminOnly: true },
        { label: 'Payment methods', path: '/commerce/store-settings/payments', icon: 'fa-credit-card', adminOnly: true },
        { label: 'Delivery methods', path: '/commerce/store-settings/delivery', icon: 'fa-truck-fast', adminOnly: true },
        { label: 'Coupons', path: '/commerce/store-settings/coupons', icon: 'fa-ticket', adminOnly: true },
      ],
    },
    {
      label: 'ACCOUNTING',
      links: [
        { label: 'Chart of accounts', path: '/general-ledger/accounts', icon: 'fa-book-open' },
        { label: 'Fiscal years', path: '/general-ledger/fiscal-years', icon: 'fa-calendar-days' },
        { label: 'Accounting periods', path: '/general-ledger/periods', icon: 'fa-calendar' },
        { label: 'Journals', path: '/general-ledger/journals', icon: 'fa-book' },
        {
          label: 'Journal entries',
          path: '/general-ledger/journal-entries',
          icon: 'fa-right-left',
        },
        { label: 'Fixed assets', path: '/fixed-assets', icon: 'fa-landmark' },
      ],
    },
    {
      label: 'CASH & BANKING',
      links: [
        { label: 'Payments', path: '/payments', icon: 'fa-credit-card' },
        { label: 'Expense reports', path: '/expenses', icon: 'fa-file-invoice' },
        {
          label: 'Bank reconciliation',
          path: '/banking/reconciliation',
          icon: 'fa-building-columns',
        },
      ],
    },
    {
      label: 'REPORTS',
      links: [
        { label: 'Trial balance', path: '/reports/trial-balance', icon: 'fa-scale-balanced' },
        { label: 'Retained earnings', path: '/reports/retained-earnings', icon: 'fa-chart-pie' },
        { label: 'Income statement', path: '/reports/income-statement', icon: 'fa-chart-line' },
        { label: 'Balance sheet', path: '/reports/balance-sheet', icon: 'fa-table-cells-large' },
        { label: 'Budgets', path: '/reports/budget-vs-actual', icon: 'fa-coins' },
        { label: 'Cash flow', path: '/reports/cash-flow', icon: 'fa-money-bill-transfer' },
        { label: 'Inventory valuation', path: '/reports/inventory-valuation', icon: 'fa-scale-balanced' },
        { label: 'Inventory movements', path: '/reports/inventory-movements', icon: 'fa-arrow-right-arrow-left' },
        { label: 'Tax summary', path: '/reports/tax-summary', icon: 'fa-percent' },
        { label: 'Sales analysis', path: '/reports/sales-analysis', icon: 'fa-chart-column' },
        { label: 'Purchasing analysis', path: '/reports/purchasing-analysis', icon: 'fa-chart-column' },
        { label: 'Customer statement', path: '/reports/customer-statement', icon: 'fa-file-invoice-dollar' },
        {
          label: 'Receivables aging',
          path: '/reports/receivables-aging',
          icon: 'fa-hourglass-half',
        },
        { label: 'Payables aging', path: '/reports/payables-aging', icon: 'fa-hourglass-half' },
        { label: 'Installment aging', path: '/reports/installment-aging', icon: 'fa-calendar-days' },
        { label: 'Fixed asset depreciation', path: '/reports/fixed-asset-depreciation', icon: 'fa-landmark' },
        {
          label: 'Consolidated trial balance',
          path: '/reports/consolidation',
          icon: 'fa-chart-pie',
        },
      ],
    },
    {
      label: 'ADMINISTRATION',
      links: [
        { label: 'Company settings', path: '/settings/company', icon: 'fa-gears' },
        { label: 'Plan & billing', path: '/settings/license', icon: 'fa-credit-card', adminOnly: true },
        {
          label: 'POS register settings',
          path: '/settings/pos-register',
          icon: 'fa-cash-register',
          adminOnly: true,
        },
        { label: 'Backup & restore', path: '/settings/backup-restore', icon: 'fa-box-archive' },
        { label: 'Notification settings', path: '/settings/notifications', icon: 'fa-bell' },
        { label: 'Email configuration', path: '/settings/email', icon: 'fa-envelope' },
        { label: 'Tax codes & rates', path: '/settings/tax-codes', icon: 'fa-percent' },
        {
          label: 'Tax registrations',
          path: '/settings/tax-registrations',
          icon: 'fa-file-circle-check',
        },
        { label: 'Team members', path: '/users', icon: 'fa-users' },
        { label: 'Audit history', path: '/settings/audit-history', icon: 'fa-clock-rotate-left' },
      ],
    },
  ];
  constructor(
    readonly auth: AuthService,
    readonly theme: ThemeService,
    private readonly api: ApiService,
    private readonly router: Router,
    private readonly changeDetector: ChangeDetectorRef,
  ) {
    this.api.get<CompanyOption[]>('/api/v1/tenant/companies', false).subscribe({
      next: (companies) => this.companies.set(companies),
      error: (error) => {
        this.companyLoadError.set('');
        this.notifications.error(errorMessage(error, 'Could not load your companies.'));
        this.changeDetector.markForCheck();
      },
    });
    this.auth.getProfile().subscribe({
      error: () => this.auth.profile.set(null),
    });
  }

  get currentCompany(): CompanyOption | undefined {
    return this.companies().find((company) => company.id === this.auth.companyId());
  }

  get profileInitial(): string {
    return this.auth.profile()?.displayName.trim().charAt(0).toUpperCase() || 'U';
  }

  isLinkVisible(link: NavLink): boolean {
    if (this.auth.isAdministrator()) return true;
    if (link.adminOnly) return false;
    return ![
      '/settings/audit-history',
      '/settings/email',
      '/settings/backup-restore',
    ].includes(link.path);
  }

  @HostListener('document:keydown.escape')
  closeMobileNavigation(): void {
    this.mobileNavOpen = false;
    this.topbarProfileMenuOpen = false;
  }

  @HostListener('document:click', ['$event'])
  closeTopbarProfileMenu(event: MouseEvent): void {
    const target = event.target;
    if (target instanceof Element && !target.closest('.topbar-profile-menu')) {
      this.topbarProfileMenuOpen = false;
    }
  }

  toggleTopbarProfileMenu(): void {
    this.topbarProfileMenuOpen = !this.topbarProfileMenuOpen;
  }

  setThemeMode(value: string): void {
    if (value === 'light' || value === 'dark' || value === 'system') {
      this.theme.setMode(value);
    }
  }

  setThemeColor(value: string): void {
    const color = this.theme.colors.find((option) => option.id === value);
    if (color) this.theme.setColor(color.id);
  }

  selectCompany(value: string | number): void {
    const companyId = Number(value);
    if (!this.companies().some((company) => company.id === companyId)) return;
    this.auth.updateCompanyId(companyId);
    window.location.reload();
  }

  logout(): void {
    this.auth.logout();
    void this.router.navigate(['/login']);
  }
}
