import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, Input, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HotToastService } from '@ngxpert/hot-toast';
import {
  CommerceApiService,
  CommerceOrder,
  CreateCommerceOrder,
  PublicStore,
  StoreCustomerOrder,
  StoreCustomerSession,
  StoreProduct,
} from './commerce-api.service';
import { apiErrorMessage } from './api-error';
import { InputComponent } from '../../shared/components/input/input.component';
import { ActivatedRoute } from '@angular/router';

interface CartLine {
  product: StoreProduct;
  quantity: number;
}

type CustomerAccountMode = 'login' | 'register' | 'forgot' | 'reset' | 'orders';

@Component({
  selector: 'commerce-storefront',
  imports: [CommonModule, FormsModule, InputComponent],
  host: { class: 'commerce-scope' },
  styleUrl: './commerce-storefront.css',
  templateUrl: './commerce-storefront.html',
})
export class CommerceStorefront implements OnInit {
  @Input({ required: true }) storeSlug!: string;
  @Input() orderNumber: string | null = null;
  store: PublicStore | null = null;
  order: CommerceOrder | null = null;
  cart = new Map<number, number>();
  search = '';
  loading = true;
  submitting = false;
  accountSubmitting = false;
  error = '';
  accountMessage = '';
  checkoutOpen = false;
  accountOpen = false;
  accountMode: CustomerAccountMode = 'login';
  customerSession: StoreCustomerSession | null = null;
  customerOrders: StoreCustomerOrder[] = [];
  accountForm = {
    displayName: '',
    email: '',
    password: '',
    newPassword: '',
    token: '',
  };
  selectedPaymentMethod = '';
  customer = {
    customerName: '',
    email: '',
    phone: '',
    addressLine1: '',
    addressLine2: '',
    city: '',
    region: '',
    postalCode: '',
    countryCode: 'BD',
  };

  constructor(
    private readonly api: CommerceApiService,
    private readonly toast: HotToastService,
    private readonly changeDetector: ChangeDetectorRef,
    private readonly route: ActivatedRoute,
  ) {}

  ngOnInit(): void {
    this.restoreCustomerSession();
    const params = this.route.snapshot.queryParamMap;
    const verificationToken = params.get('verifyEmail');
    const email = params.get('email') ?? '';
    const resetToken = params.get('resetPassword');
    if (verificationToken && email) {
      this.verifyEmailFromLink(email, verificationToken);
    } else if (resetToken && email) {
      this.accountMode = 'reset';
      this.accountOpen = true;
      this.accountForm.email = email;
      this.accountForm.token = resetToken;
      this.clearAccountLinkFromAddress();
    }

    if (this.orderNumber) {
      this.loadOrder();
      return;
    }

    this.loadStore();
  }

  get filteredProducts(): StoreProduct[] {
    const query = this.search.trim().toLowerCase();
    return (this.store?.products ?? []).filter(product =>
      `${product.name} ${product.sku}`.toLowerCase().includes(query),
    );
  }

  get storeBrandInitial(): string {
    const storeName = this.store?.storeName ?? this.order?.storeSlug ?? 'Store';
    return storeName.trim().charAt(0).toUpperCase() || 'S';
  }

  get cartLines(): CartLine[] {
    const products = this.store?.products ?? [];
    return [...this.cart.entries()].flatMap(([productId, quantity]) => {
      const product = products.find(item => item.id === productId);
      return product ? [{ product, quantity }] : [];
    });
  }

  get cartCount(): number {
    return [...this.cart.values()].reduce((total, quantity) => total + quantity, 0);
  }

  get cartSubtotal(): number {
    return this.cartLines.reduce((total, line) => total + line.product.unitPrice * line.quantity, 0);
  }

  setQuantity(product: StoreProduct, quantity: number): void {
    const boundedQuantity = Math.min(1000, Math.max(0, quantity));
    if (boundedQuantity === 0) this.cart.delete(product.id);
    else this.cart.set(product.id, boundedQuantity);
  }

  addToCart(product: StoreProduct): void {
    this.setQuantity(product, (this.cart.get(product.id) ?? 0) + 1);
    this.toast.success(`${product.name} added to bag.`);
  }

  beginCheckout(): void {
    if (!this.cartCount || !this.store) return;
    if (this.customerSession) {
      this.customer.customerName = this.customerSession.displayName;
      this.customer.email = this.customerSession.email;
    }
    this.selectedPaymentMethod = this.store.cashOnDeliveryEnabled ? 'CashOnDelivery' : 'SslCommerz';
    this.checkoutOpen = true;
  }

  openCustomerAccount(): void {
    this.accountOpen = true;
    this.accountMessage = '';
    this.accountMode = this.customerSession ? 'orders' : 'login';
    if (this.customerSession) this.loadCustomerOrders();
  }

  setAccountMode(mode: CustomerAccountMode): void {
    this.accountMode = mode;
    this.accountMessage = '';
  }

  submitAccount(): void {
    if (this.accountSubmitting) return;
    this.accountSubmitting = true;
    this.accountMessage = '';
    if (this.accountMode === 'login') {
      this.api.loginStoreCustomer(this.storeSlug, {
        email: this.accountForm.email.trim(),
        password: this.accountForm.password,
      }).subscribe({
        next: session => {
          this.accountSubmitting = false;
          this.setCustomerSession(session);
          this.accountMode = 'orders';
          this.accountMessage = 'You are signed in.';
          this.loadCustomerOrders();
          this.changeDetector.markForCheck();
        },
        error: error => this.accountRequestFailed(error, 'We could not sign you in. Check your email and password.'),
      });
      return;
    }

    if (this.accountMode === 'register') {
      this.api.registerStoreCustomer(this.storeSlug, {
        displayName: this.accountForm.displayName.trim(),
        email: this.accountForm.email.trim(),
        password: this.accountForm.password,
      }).subscribe({
        next: result => {
          this.accountSubmitting = false;
          this.accountMessage = result.message;
          if (result.session) {
            this.setCustomerSession(result.session);
            this.accountMode = 'orders';
            this.loadCustomerOrders();
          }
          this.changeDetector.markForCheck();
        },
        error: error => this.accountRequestFailed(error, 'We could not create your account. Review the details and try again.'),
      });
      return;
    }

    if (this.accountMode === 'forgot') {
      this.api.requestStoreCustomerPasswordReset(this.storeSlug, this.accountForm.email.trim()).subscribe({
        next: result => {
          this.accountSubmitting = false;
          this.accountMessage = result.message;
          this.changeDetector.markForCheck();
        },
        error: error => this.accountRequestFailed(error, 'We could not send a password reset email. Try again later.'),
      });
      return;
    }

    if (this.accountMode === 'reset') {
      this.api.resetStoreCustomerPassword(this.storeSlug, {
        email: this.accountForm.email.trim(),
        token: this.accountForm.token,
        newPassword: this.accountForm.newPassword,
      }).subscribe({
        next: () => {
          this.accountSubmitting = false;
          this.accountMode = 'login';
          this.accountForm.password = '';
          this.accountForm.newPassword = '';
          this.accountMessage = 'Your password has been updated. Sign in with your new password.';
          this.changeDetector.markForCheck();
        },
        error: error => this.accountRequestFailed(error, 'We could not reset your password. Request a new link and try again.'),
      });
    }
  }

  logoutCustomer(): void {
    this.clearCustomerSession();
    this.customerOrders = [];
    this.accountMode = 'login';
    this.accountMessage = 'You have signed out.';
    this.changeDetector.markForCheck();
  }

  placeOrder(): void {
    if (!this.store || !this.cartLines.length) return;
    const request: CreateCommerceOrder = {
      customerName: this.customer.customerName.trim(),
      email: this.customerSession?.email ?? this.customer.email.trim(),
      phone: this.customer.phone.trim(),
      addressLine1: this.customer.addressLine1.trim(),
      addressLine2: this.customer.addressLine2.trim() || null,
      city: this.customer.city.trim(),
      region: this.customer.region.trim() || null,
      postalCode: this.customer.postalCode.trim() || null,
      countryCode: this.customer.countryCode.trim().toUpperCase(),
      paymentMethod: this.selectedPaymentMethod,
      lines: this.cartLines.map(line => ({
        productId: line.product.id,
        quantity: line.quantity,
      })),
    };
    this.submitting = true;
    const orderRequest = this.customerSession
      ? this.api.createStoreCustomerOrder(this.storeSlug, request, this.customerSession.accessToken)
      : this.api.createPublicOrder(this.storeSlug, request);
    orderRequest.subscribe({
      next: order => {
        this.submitting = false;
        if (order.gatewayUrl) {
          window.location.assign(order.gatewayUrl);
          return;
        }
        this.order = order;
        this.orderNumber = order.orderNumber;
        this.checkoutOpen = false;
        this.cart.clear();
        window.history.replaceState(
          {},
          '',
          `/shop/${encodeURIComponent(this.storeSlug)}/order/${encodeURIComponent(order.orderNumber)}`,
        );
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.submitting = false;
        this.toast.error(apiErrorMessage(error, 'We could not submit your order. Please review the details and try again.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  returnToStore(): void {
    this.order = null;
    this.orderNumber = null;
    this.loading = false;
    this.cart.clear();
    window.history.replaceState({}, '', `/shop/${encodeURIComponent(this.storeSlug)}`);
    this.loadStore();
  }

  orderStatusText(order: CommerceOrder): string {
    if (order.status === 'Fulfilled') return 'Your order has been fulfilled.';
    if (order.paymentStatus === 'Paid') return 'Payment confirmed. The store is preparing your order.';
    if (order.paymentStatus === 'Due') return 'Your order is reserved. Payment will be collected on delivery.';
    if (order.status === 'PaymentFailed') return 'The online payment did not complete. Please contact the store.';
    if (order.status === 'PaymentCancelled') return 'The online payment was cancelled.';
    if (order.status === 'PaymentReview') return 'The payment is being reviewed. Please contact the store if you need help.';
    return 'Your order was received and is awaiting payment.';
  }

  paymentMethodLabel(method: string): string {
    return method === 'SslCommerz' ? 'SSLCOMMERZ online payment' : 'Cash on delivery';
  }

  private loadStore(): void {
    this.loading = true;
    this.error = '';
    this.api.getPublicStore(this.storeSlug).subscribe({
      next: store => {
        this.store = store;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.loading = false;
        this.error = apiErrorMessage(error, 'This shop could not be found.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadOrder(): void {
    this.loading = true;
    this.error = '';
    this.api.getPublicOrder(this.storeSlug, this.orderNumber!).subscribe({
      next: order => {
        this.order = order;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.loading = false;
        this.error = apiErrorMessage(error, 'We could not find this order.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadCustomerOrders(): void {
    if (!this.customerSession) return;
    this.api.getStoreCustomerOrders(this.storeSlug, this.customerSession.accessToken).subscribe({
      next: orders => {
        this.customerOrders = orders;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.accountMessage = apiErrorMessage(error, 'We could not load your order history.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private verifyEmailFromLink(email: string, token: string): void {
    this.accountOpen = true;
    this.accountSubmitting = true;
    this.accountMode = 'login';
    this.api.verifyStoreCustomerEmail(this.storeSlug, { email, token }).subscribe({
      next: session => {
        this.accountSubmitting = false;
        this.setCustomerSession(session);
        this.accountMode = 'orders';
        this.accountMessage = 'Your email is verified. You are now signed in.';
        this.clearAccountLinkFromAddress();
        this.loadCustomerOrders();
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.accountSubmitting = false;
        this.accountMessage = apiErrorMessage(error, 'This verification link is invalid or has expired.');
        this.clearAccountLinkFromAddress();
        this.changeDetector.markForCheck();
      },
    });
  }

  private restoreCustomerSession(): void {
    const key = this.customerSessionKey();
    const accessToken = sessionStorage.getItem(`${key}.token`);
    const email = sessionStorage.getItem(`${key}.email`);
    const displayName = sessionStorage.getItem(`${key}.displayName`);
    if (accessToken && email && displayName) this.customerSession = { accessToken, email, displayName };
  }

  private setCustomerSession(session: StoreCustomerSession): void {
    this.customerSession = session;
    const key = this.customerSessionKey();
    sessionStorage.setItem(`${key}.token`, session.accessToken);
    sessionStorage.setItem(`${key}.email`, session.email);
    sessionStorage.setItem(`${key}.displayName`, session.displayName);
  }

  private clearCustomerSession(): void {
    const key = this.customerSessionKey();
    sessionStorage.removeItem(`${key}.token`);
    sessionStorage.removeItem(`${key}.email`);
    sessionStorage.removeItem(`${key}.displayName`);
    this.customerSession = null;
  }

  private customerSessionKey(): string {
    return `gasoft.storeCustomer.${this.storeSlug}`;
  }

  private clearAccountLinkFromAddress(): void {
    window.history.replaceState({}, '', `/shop/${encodeURIComponent(this.storeSlug)}`);
  }

  private accountRequestFailed(error: unknown, fallback: string): void {
    this.accountSubmitting = false;
    this.accountMessage = apiErrorMessage(error, fallback);
    this.changeDetector.markForCheck();
  }
}
