import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, input, OnChanges, OnInit, signal, SimpleChanges } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { debounceTime, forkJoin, map, of, Subject } from 'rxjs';
import {
  AssignLicenseRequest,
  LicenseAdminService,
  LicensePlan,
  PagedResult,
  PlatformTenantLicense,
  UpdatePlanRequest,
  UpdatePricingRequest,
} from '../../core/license-admin.service';

type AdminPage = 'overview' | 'workspaces' | 'plans';

interface DistributionBar {
  label: string;
  count: number;
  percentage: number;
}

@Component({
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './admin-dashboard.component.html',
})
export class AdminDashboardComponent implements OnInit, OnChanges {
  private readonly licensing = inject(LicenseAdminService);
  private readonly workspaceSearchChanges = new Subject<string>();
  private refreshSequence = 0;
  private initialized = false;

  page = input<AdminPage>('overview');
  tenants = signal<PlatformTenantLicense[]>([]);
  plans = signal<LicensePlan[]>([]);
  workspacePage = signal(1);
  workspacePageSize = signal(25);
  workspaceTotalCount = signal(0);
  workspaceTotalPages = signal(0);
  loading = signal(true);
  loadError = signal('');
  actionError = signal('');
  notice = signal('');
  searchTerm = '';
  selectedTenant = signal<PlatformTenantLicense | null>(null);
  pricingPlan = signal<LicensePlan | null>(null);
  editingPlan = signal<LicensePlan | null>(null);
  savingAssignment = signal(false);
  savingPricing = signal(false);
  savingPlan = signal(false);
  assignment = this.emptyAssignment();
  pricing = this.emptyPricing();
  planForm = this.emptyPlanForm();

  constructor() {
    this.workspaceSearchChanges.pipe(
      debounceTime(300),
      takeUntilDestroyed(),
    ).subscribe(search => {
      if (this.page() !== 'workspaces') return;
      this.workspacePage.set(1);
      this.refresh(search);
    });
  }

  ngOnInit(): void {
    this.initialized = true;
    this.refresh();
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (this.initialized && changes['page']) this.refresh();
  }

  get trialCount(): number {
    return this.tenants().filter(tenant => tenant.license.planCode === 'TRIAL').length;
  }

  get pastDueCount(): number {
    return this.tenants().filter(tenant => tenant.license.status === 'PastDue').length;
  }

  get overQuotaCount(): number {
    return this.tenants().filter(tenant => tenant.license.isOverQuota).length;
  }

  get planDistribution(): DistributionBar[] {
    const counts = new Map<string, number>();
    for (const tenant of this.tenants()) {
      const label = tenant.license.planName;
      counts.set(label, (counts.get(label) ?? 0) + 1);
    }
    return this.distributionBars(counts);
  }

  get statusDistribution(): DistributionBar[] {
    const counts = new Map<string, number>();
    for (const tenant of this.tenants()) {
      const label = tenant.license.status;
      counts.set(label, (counts.get(label) ?? 0) + 1);
    }
    return this.distributionBars(counts);
  }

  get workspaceRangeStart(): number {
    return this.workspaceTotalCount() === 0
      ? 0
      : (this.workspacePage() - 1) * this.workspacePageSize() + 1;
  }

  get workspaceRangeEnd(): number {
    return Math.min(this.workspacePage() * this.workspacePageSize(), this.workspaceTotalCount());
  }

  refresh(search = this.searchTerm.trim()): void {
    const activePage = this.page();
    const requestId = ++this.refreshSequence;
    this.loading.set(true);
    this.loadError.set('');
    const tenantsRequest = activePage === 'overview'
      ? this.licensing.getTenants().pipe(map(items => this.localPage(items)))
      : activePage === 'workspaces'
        ? this.licensing.getTenantsPage(this.workspacePage(), this.workspacePageSize(), search)
        : of(null);

    forkJoin({
      tenants: tenantsRequest,
      plans: this.licensing.getPlans(),
    }).subscribe({
      next: result => {
        if (requestId !== this.refreshSequence) return;
        if (result.tenants) {
          this.tenants.set(result.tenants.items);
          if (activePage === 'workspaces') {
            this.workspacePage.set(result.tenants.page);
            this.workspacePageSize.set(result.tenants.pageSize);
            this.workspaceTotalCount.set(result.tenants.totalCount);
            this.workspaceTotalPages.set(result.tenants.totalPages);
          }
        }
        this.plans.set(result.plans);
        this.loading.set(false);
      },
      error: error => {
        if (requestId !== this.refreshSequence) return;
        this.loadError.set(this.errorMessage(error, 'Could not load license administration data.'));
        this.loading.set(false);
      },
    });
  }

  onWorkspaceSearchChanged(search: string): void {
    this.searchTerm = search;
    this.loading.set(true);
    this.loadError.set('');
    this.workspaceSearchChanges.next(search.trim());
  }

  onWorkspacePageSizeChanged(value: string | number): void {
    const pageSize = Number(value);
    if (![10, 25, 50, 100].includes(pageSize)) return;
    this.workspacePageSize.set(pageSize);
    this.workspacePage.set(1);
    this.refresh();
  }

  goToWorkspacePage(page: number): void {
    if (page < 1 || page > this.workspaceTotalPages() || page === this.workspacePage()) return;
    this.workspacePage.set(page);
    this.refresh();
  }

  openAssignment(tenant: PlatformTenantLicense): void {
    this.selectedTenant.set(tenant);
    this.assignment = this.emptyAssignment();
    this.actionError.set('');
    this.notice.set('');
  }

  closeAssignment(): void {
    if (!this.savingAssignment()) this.selectedTenant.set(null);
  }

  onPlanChange(planCode: string): void {
    this.assignment.planCode = planCode;
    this.assignment.term = planCode === 'STARTER' || planCode === 'BUSINESS' ? 'Monthly' : null;
    this.assignment.expiresAt = '';
    this.assignment.companyLimitOverride = null;
    this.assignment.activeMemberLimitOverride = null;
  }

  saveAssignment(): void {
    const tenant = this.selectedTenant();
    const planCode = this.assignment.planCode;
    if (!tenant || !planCode) return;

    let expiresAt: string | null = null;
    if (planCode === 'ENTERPRISE' && this.assignment.expiresAt) {
      const expiry = new Date(this.assignment.expiresAt);
      if (Number.isNaN(expiry.getTime())) {
        this.actionError.set('Enter a valid contract expiry date and time.');
        return;
      }
      expiresAt = expiry.toISOString();
    }

    const request: AssignLicenseRequest = {
      planCode,
      term: planCode === 'STARTER' || planCode === 'BUSINESS'
        ? this.assignment.term
        : planCode === 'ENTERPRISE'
          ? 'Contract'
          : planCode === 'FREE'
            ? 'Perpetual'
            : null,
      expiresAt,
      companyLimitOverride: planCode === 'TRIAL' ? null : this.assignment.companyLimitOverride,
      activeMemberLimitOverride: planCode === 'TRIAL' ? null : this.assignment.activeMemberLimitOverride,
      suspended: this.assignment.suspended,
    };

    this.savingAssignment.set(true);
    this.actionError.set('');
    this.licensing.assignLicense(tenant.tenantId, request).subscribe({
      next: updated => {
        this.tenants.update(items => items.map(item => item.tenantId === updated.tenantId ? updated : item));
        this.selectedTenant.set(null);
        this.savingAssignment.set(false);
        this.notice.set(`License updated for ${updated.tenantName}.`);
      },
      error: error => {
        this.actionError.set(this.errorMessage(error, 'Could not update this license.'));
        this.savingAssignment.set(false);
      },
    });
  }

  openPricing(plan: LicensePlan): void {
    this.pricingPlan.set(plan);
    this.pricing = {
      monthlyPriceMinorUnits: plan.monthlyPriceMinorUnits,
      annualPriceMinorUnits: plan.annualPriceMinorUnits,
      priceCurrencyCode: plan.priceCurrencyCode ?? '',
    };
    this.actionError.set('');
    this.notice.set('');
  }

  closePricing(): void {
    if (!this.savingPricing()) this.pricingPlan.set(null);
  }

  savePricing(): void {
    const plan = this.pricingPlan();
    if (!plan) return;
    const currency = this.pricing.priceCurrencyCode.trim().toUpperCase();
    const request: UpdatePricingRequest = {
      monthlyPriceMinorUnits: this.pricing.monthlyPriceMinorUnits,
      annualPriceMinorUnits: this.pricing.annualPriceMinorUnits,
      priceCurrencyCode: currency || null,
    };

    this.savingPricing.set(true);
    this.actionError.set('');
    this.licensing.updatePricing(plan.code, request).subscribe({
      next: updated => {
        this.plans.update(items => items.map(item => item.code === updated.code ? updated : item));
        this.pricingPlan.set(null);
        this.savingPricing.set(false);
        this.notice.set(`${updated.name} pricing updated.`);
      },
      error: error => {
        this.actionError.set(this.errorMessage(error, 'Could not update plan pricing.'));
        this.savingPricing.set(false);
      },
    });
  }

  openPlanEditor(plan: LicensePlan): void {
    this.editingPlan.set(plan);
    this.planForm = {
      name: plan.name,
      maxCompanies: plan.maxCompanies,
      maxActiveMembers: plan.maxActiveMembers,
      trialDays: plan.trialDays,
      isAvailable: plan.isAvailable,
    };
    this.actionError.set('');
    this.notice.set('');
  }

  closePlanEditor(): void {
    if (!this.savingPlan()) this.editingPlan.set(null);
  }

  savePlan(): void {
    const plan = this.editingPlan();
    if (!plan) return;
    const request: UpdatePlanRequest = {
      name: this.planForm.name.trim(),
      maxCompanies: this.planForm.maxCompanies,
      maxActiveMembers: this.planForm.maxActiveMembers,
      trialDays: plan.code === 'TRIAL' ? this.planForm.trialDays : null,
      isAvailable: this.planForm.isAvailable,
    };

    this.savingPlan.set(true);
    this.actionError.set('');
    this.licensing.updatePlan(plan.code, request).subscribe({
      next: updated => {
        this.plans.update(items => items.map(item => item.code === updated.code ? updated : item));
        this.editingPlan.set(null);
        this.savingPlan.set(false);
        this.notice.set(`${updated.name} plan updated.`);
      },
      error: error => {
        this.actionError.set(this.errorMessage(error, 'Could not update this plan.'));
        this.savingPlan.set(false);
      },
    });
  }

  usage(value: number, limit: number | null): string {
    return `${value} / ${limit === null ? 'Unlimited' : limit}`;
  }

  dateLabel(value: string | null): string {
    if (!value) return 'No expiry';
    const date = new Date(value);
    return Number.isNaN(date.getTime())
      ? '—'
      : new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' }).format(date);
  }

  statusClass(status: string): string {
    return `status-${status.toLowerCase().replace(/[^a-z0-9-]/g, '-')}`;
  }

  planLimit(value: number | null): string {
    return value === null ? 'Custom / unlimited' : String(value);
  }

  private distributionBars(counts: Map<string, number>): DistributionBar[] {
    const total = [...counts.values()].reduce((sum, count) => sum + count, 0);
    return [...counts.entries()]
      .map(([label, count]) => ({
        label,
        count,
        percentage: total === 0 ? 0 : Math.round((count / total) * 100),
      }))
      .sort((left, right) => right.count - left.count || left.label.localeCompare(right.label));
  }

  private localPage(items: PlatformTenantLicense[]): PagedResult<PlatformTenantLicense> {
    return {
      items,
      page: 1,
      pageSize: items.length || this.workspacePageSize(),
      totalCount: items.length,
      totalPages: items.length === 0 ? 0 : 1,
    };
  }

  priceLabel(amount: number | null, currency: string | null): string {
    return amount === null ? 'Not configured' : `${currency ?? '—'} ${amount.toLocaleString()} minor units`;
  }

  private errorMessage(error: unknown, fallback: string): string {
    if (!(error instanceof HttpErrorResponse)) return fallback;
    if (error.status === 403) {
      return 'Access denied. Confirm this account is in LICENSING_PLATFORM_ADMIN_EMAILS and belongs to an active workspace.';
    }
    if (error.status === 409) {
      const body = error.error as { error?: string };
      return body?.error ?? 'This license change conflicts with the workspace licensing history.';
    }
    if (error.status === 400) {
      const body = error.error as { errors?: Record<string, string[]>; title?: string };
      const validation = Object.values(body?.errors ?? {}).flat().join(' ');
      return validation || body?.title || 'Review the submitted license values.';
    }
    return fallback;
  }

  private emptyAssignment(): {
    planCode: string;
    term: string | null;
    expiresAt: string;
    companyLimitOverride: number | null;
    activeMemberLimitOverride: number | null;
    suspended: boolean;
  } {
    return {
      planCode: '',
      term: null,
      expiresAt: '',
      companyLimitOverride: null,
      activeMemberLimitOverride: null,
      suspended: false,
    };
  }

  private emptyPricing(): {
    monthlyPriceMinorUnits: number | null;
    annualPriceMinorUnits: number | null;
    priceCurrencyCode: string;
  } {
    return {
      monthlyPriceMinorUnits: null,
      annualPriceMinorUnits: null,
      priceCurrencyCode: '',
    };
  }

  private emptyPlanForm(): {
    name: string;
    maxCompanies: number | null;
    maxActiveMembers: number | null;
    trialDays: number | null;
    isAvailable: boolean;
  } {
    return {
      name: '',
      maxCompanies: null,
      maxActiveMembers: null,
      trialDays: null,
      isAvailable: false,
    };
  }
}
