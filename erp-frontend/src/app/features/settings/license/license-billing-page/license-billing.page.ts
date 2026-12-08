import { HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../../core/auth.service';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import { errorMessage } from '../../../../shared/utils/page-utils';
import {
  TenantLicensePayment,
  TenantLicensePlan,
  TenantLicensePurchaseRequest,
  TenantLicenseService,
  TenantLicenseSummary,
} from '../tenant-license.service';

@Component({
  selector: 'app-license-billing-page',
  imports: [DatePipe, FormsModule, InputComponent, SearchableSelectDirective],
  templateUrl: './license-billing.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './license-billing.page.css'],
})
export class LicenseBillingPageComponent implements OnInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly auth = inject(AuthService);
  private readonly licenses = inject(TenantLicenseService);
  private readonly changeDetector = inject(ChangeDetectorRef);
  private routeSubscription?: Subscription;

  plans: TenantLicensePlan[] = [];
  summary: TenantLicenseSummary | null = null;
  selectedPlanCode = '';
  term: 'Monthly' | 'Annual' = 'Monthly';
  customerName = '';
  customer = {
    email: '',
    phone: '',
    addressLine1: '',
    city: '',
    postalCode: '',
    country: 'Bangladesh',
  };
  payment: TenantLicensePayment | null = null;
  loading = true;
  submitting = false;
  statusLoading = false;
  error = '';
  plansError = '';

  ngOnInit(): void {
    this.auth.getProfile().subscribe({
      next: profile => {
        this.customerName = profile.displayName;
        this.customer.email = profile.email;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = errorMessage(error, 'Could not load billing contact details. Enter them before checkout.');
        this.changeDetector.markForCheck();
      },
    });
    this.licenses.getSummary().subscribe({
      next: summary => {
        this.summary = summary;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = errorMessage(error, 'Could not load the current license.');
        this.changeDetector.markForCheck();
      },
    });
    this.loadPlans();
    this.routeSubscription = this.route.queryParamMap.subscribe(params => {
      const transactionId = params.get('transactionId');
      if (transactionId) this.loadPaymentStatus(transactionId);
    });
  }

  ngOnDestroy(): void {
    this.routeSubscription?.unsubscribe();
  }

  get selectedPlan(): TenantLicensePlan | undefined {
    return this.plans.find(plan => plan.code === this.selectedPlanCode);
  }

  get selectedPrice(): number | null {
    return this.term === 'Monthly'
      ? this.selectedPlan?.monthlyPriceMinorUnits ?? null
      : this.selectedPlan?.annualPriceMinorUnits ?? null;
  }

  get canPurchase(): boolean {
    return this.selectedPrice !== null &&
      this.selectedPrice >= 1000 &&
      this.selectedPrice <= 50_000_000 &&
      this.selectedPlan?.priceCurrencyCode === 'BDT' &&
      !this.submitting;
  }

  get priceUnavailableMessage(): string | null {
    if (!this.selectedPlan) return null;
    if (this.selectedPlan.priceCurrencyCode !== 'BDT')
      return 'SSLCOMMERZ checkout is available for plans priced in BDT.';
    if (this.selectedPrice === null) return 'This billing term does not have a configured price.';
    if (this.selectedPrice < 1000 || this.selectedPrice > 50_000_000)
      return 'SSLCOMMERZ supports payment amounts from BDT 10.00 to BDT 500,000.00.';
    return null;
  }

  selectPlan(plan: TenantLicensePlan): void {
    if (!this.isCheckoutPlan(plan)) return;
    this.selectedPlanCode = plan.code;
    if (this.term === 'Monthly' && plan.monthlyPriceMinorUnits === null && plan.annualPriceMinorUnits !== null)
      this.term = 'Annual';
    else if (this.term === 'Annual' && plan.annualPriceMinorUnits === null && plan.monthlyPriceMinorUnits !== null)
      this.term = 'Monthly';
  }

  isCheckoutPlan(plan: TenantLicensePlan): boolean {
    return plan.code === 'STARTER' || plan.code === 'BUSINESS';
  }

  planCategoryLabel(plan: TenantLicensePlan): string {
    switch (plan.code) {
      case 'ENTERPRISE': return 'Contract plan';
      case 'FREE': return 'Free fallback plan';
      case 'TRIAL': return `${plan.trialDays ?? 14}-day trial`;
      case 'LEGACY': return 'Existing workspaces only';
      default: return 'Not available for online checkout';
    }
  }

  planAvailabilityDetails(plan: TenantLicensePlan): string {
    switch (plan.code) {
      case 'ENTERPRISE': return 'Contact your platform administrator to discuss a contract.';
      case 'FREE': return 'Used when a workspace has no active paid license.';
      case 'TRIAL': return 'The one-time trial is applied when a workspace is registered.';
      case 'LEGACY': return 'Retained for existing workspaces and not available for new purchases.';
      default: return 'Contact your platform administrator for details.';
    }
  }

  retryLoadPlans(): void {
    this.loadPlans();
  }

  priceLabel(priceMinorUnits: number | null, currencyCode: string | null): string {
    if (priceMinorUnits === null || !currencyCode) return 'Not configured';
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: currencyCode,
    }).format(priceMinorUnits / 100);
  }

  amountLabel(amount: number, currencyCode: string): string {
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: currencyCode,
    }).format(amount);
  }

  limitsLabel(value: number | null): string {
    return value === null ? 'Unlimited' : String(value);
  }

  purchase(): void {
    const plan = this.selectedPlan;
    if (!plan || !this.canPurchase) return;
    this.error = '';
    this.submitting = true;
    const request: TenantLicensePurchaseRequest = {
      planCode: plan.code,
      term: this.term,
      customerName: this.customerName.trim(),
      customer: {
        email: this.customer.email.trim(),
        phone: this.customer.phone.trim(),
        addressLine1: this.customer.addressLine1.trim(),
        city: this.customer.city.trim(),
        postalCode: this.customer.postalCode.trim(),
        country: this.customer.country.trim(),
      },
    };
    this.licenses.startPurchase(request).subscribe({
      next: result => {
        window.location.assign(result.gatewayUrl);
      },
      error: error => {
        this.error = this.validationMessage(error) ?? errorMessage(error, 'Could not start checkout.');
        this.submitting = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  refreshPaymentStatus(): void {
    if (this.payment) this.loadPaymentStatus(this.payment.transactionId);
  }

  private loadPaymentStatus(transactionId: string): void {
    this.statusLoading = true;
    this.licenses.getPaymentStatus(transactionId).subscribe({
      next: payment => {
        this.payment = payment;
        this.statusLoading = false;
        this.changeDetector.markForCheck();
        if (payment.status === 'Completed') {
          this.licenses.getSummary().subscribe({
            next: summary => {
              this.summary = summary;
              this.changeDetector.markForCheck();
            },
            error: error => {
              this.error = errorMessage(error, 'Payment succeeded, but the updated license could not be loaded.');
              this.changeDetector.markForCheck();
            },
          });
        }
      },
      error: error => {
        this.error = errorMessage(error, 'Could not load payment status.');
        this.statusLoading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadPlans(): void {
    this.loading = true;
    this.plansError = '';
    this.licenses.getPlans().subscribe({
      next: plans => {
        this.plans = plans;
        const initialPlan = plans.find(plan =>
          this.isCheckoutPlan(plan) &&
          (plan.monthlyPriceMinorUnits !== null || plan.annualPriceMinorUnits !== null),
        ) ?? plans.find(plan => this.isCheckoutPlan(plan));
        this.selectedPlanCode = initialPlan?.code ?? '';
        if (initialPlan?.monthlyPriceMinorUnits == null && initialPlan?.annualPriceMinorUnits != null)
          this.term = 'Annual';
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.plansError = errorMessage(error, 'Could not load available plans.');
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private validationMessage(error: unknown): string | null {
    if (!(error instanceof HttpErrorResponse) || !error.error?.errors) return null;
    const messages = Object.values(error.error.errors as Record<string, unknown>)
      .flatMap(value => Array.isArray(value) ? value : [])
      .filter((value): value is string => typeof value === 'string');
    return messages.length ? messages.join(' ') : null;
  }
}
