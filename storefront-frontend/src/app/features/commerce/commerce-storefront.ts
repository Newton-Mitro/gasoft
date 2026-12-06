import { CommonModule, DOCUMENT } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectorRef,
  Component,
  ElementRef,
  Input,
  NgZone,
  OnDestroy,
  OnInit,
  ViewChild,
  inject,
} from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HotToastService } from '@ngxpert/hot-toast';
import {
  CommerceApiService,
  CommerceCheckoutQuote,
  CommerceOrder,
  CreateCommerceOrder,
  PublicStore,
  StoreCustomerOrder,
  StoreCustomerSession,
  StoreProduct,
} from './commerce-api.service';
import { CommerceCartEntry, CommerceCartService } from './commerce-cart.service';
import { apiErrorMessage } from './api-error';
import { InputComponent } from '../../shared/components/input/input.component';
import { StoreNotificationService } from '../../shared/services/store-notification.service';
import { ThemeService } from '../../shared/theme/theme.service';

interface CartLine {
  key: string;
  product: StoreProduct;
  quantity: number;
  variantOptions: Record<string, string>;
}

interface PendingPaymentCart {
  orderNumber: string;
  lines: Array<{ productId: number; quantity: number; variantOptions?: Record<string, string> }>;
}

const HOME_PRODUCTS_BATCH_SIZE = 4;
const HOME_PRODUCTS_INITIAL_COUNT = 3;
const COLLECTION_PRODUCTS_BATCH_SIZE = 8;
const COLLECTION_PRODUCTS_INITIAL_COUNT = 8;
const CUSTOMER_ORDERS_PAGE_SIZE = 25;
const STRIPE_STATUS_POLL_INTERVAL_MS = 1500;
const STRIPE_STATUS_POLL_MAX_ATTEMPTS = 20;

type CustomerAccountMode = 'login' | 'register' | 'forgot' | 'reset';
type CheckoutStep = 1 | 2 | 3;
type StorefrontPage = 'home' | 'collection' | 'about' | 'cart' | 'checkout' | 'product' | 'account' | 'profile' | 'orders';

@Component({
  selector: 'commerce-storefront',
  imports: [CommonModule, FormsModule, InputComponent, RouterLink],
  host: { class: 'commerce-scope' },
  styleUrl: './commerce-storefront.css',
  templateUrl: './commerce-storefront.html',
})
export class CommerceStorefront implements OnInit, OnDestroy {
  readonly theme = inject(ThemeService);
  private readonly notifications = inject(StoreNotificationService);
  private readonly document = inject(DOCUMENT);
  private readonly zone = inject(NgZone);
  @Input() storeSlug = '';
  @Input() orderNumber: string | null = null;
  @Input() productId: string | null = null;
  private currentPage: StorefrontPage = 'home';
  @Input() set page(value: StorefrontPage) {
    this.currentPage = value;
    if (value === 'cart') this.cartDrawerOpen = true;
    if (value === 'checkout') {
      this.cartDrawerOpen = false;
      this.checkoutStep = 2;
    } else if (value !== 'cart') this.cartDrawerOpen = false;
  }
  get page(): StorefrontPage {
    return this.currentPage;
  }
  store: PublicStore | null = null;
  order: CommerceOrder | null = null;
  cart = new Map<string, CommerceCartEntry>();
  search = '';
  selectedCategoryId: number | null = null;
  loading = true;
  submitting = false;
  accountSubmitting = false;
  ordersLoading = false;
  loyaltyPoints: number | null = null;
  loyaltyPointsLoading = false;
  loyaltyPointsError = '';
  pointsToRedeem = 0;
  error = '';
  accountMessage = '';
  profileMessage = '';
  profileSaving = false;
  profilePhone = '';
  customerProfileImageUrl: string | null = null;
  profileImagePreviewUrl: string | null = null;
  selectedProfileImage: File | null = null;
  profileImageSaving = false;
  profileImageMessage = '';
  private profileImageObjectUrl: string | null = null;
  private profileImagePreviewObjectUrl: string | null = null;
  private profileImageRequestId = 0;
  cartDrawerOpen = false;
  checkoutStep: CheckoutStep = 1;
  checkoutMessage = '';
  readonly checkoutSteps: { id: CheckoutStep; label: string }[] = [
    { id: 1, label: 'Bag' },
    { id: 2, label: 'Delivery' },
    { id: 3, label: 'Payment' },
  ];
  accountMode: CustomerAccountMode = 'login';
  customerSession: StoreCustomerSession | null = null;
  customerOrders: StoreCustomerOrder[] = [];
  customerOrdersPage = 1;
  customerOrdersPageSize = CUSTOMER_ORDERS_PAGE_SIZE;
  customerOrdersTotalCount = 0;
  customerOrdersTotalPages = 0;
  homeProductsVisibleCount = HOME_PRODUCTS_INITIAL_COUNT;
  collectionProductsVisibleCount = COLLECTION_PRODUCTS_INITIAL_COUNT;
  private productsObserver: IntersectionObserver | null = null;
  private stripeStatusPollTimer: number | undefined;
  checkingStripePayment = false;
  private paymentReturnInProgress = false;
  accountForm = {
    displayName: '',
    email: '',
    password: '',
    newPassword: '',
    token: '',
  };
  selectedPaymentMethod = '';
  selectedDeliveryMethod = '';
  couponCode = '';
  couponMessage = '';
  couponAppliedCode: string | null = null;
  couponDiscount = 0;
  checkingCoupon = false;
  checkoutQuote: CommerceCheckoutQuote | null = null;
  checkoutQuoteLoading = false;
  checkoutQuoteError = false;
  private checkoutQuoteRequestId = 0;
  variantProduct: StoreProduct | null = null;
  variantSelection: Record<string, string> = {};
  customer = {
    customerName: '',
    email: '',
    phone: '',
    addressLine1: '',
    addressLine2: '',
    city: '',
    region: '',
    postalCode: '',
    countryCode: '',
  };

  constructor(
    private readonly api: CommerceApiService,
    private readonly toast: HotToastService,
    private readonly changeDetector: ChangeDetectorRef,
    private readonly route: ActivatedRoute,
    private readonly http: HttpClient,
    private readonly cartState: CommerceCartService,
    private readonly router: Router,
  ) {}

  @ViewChild('productsScrollSentinel')
  set productsScrollSentinel(element: ElementRef<HTMLElement> | undefined) {
    this.productsObserver?.disconnect();
    this.productsObserver = null;
    if (!element || !['home', 'collection'].includes(this.page) || typeof IntersectionObserver === 'undefined') return;

    const sentinel = element.nativeElement;
    const observer = new IntersectionObserver(entries => {
      if (entries.some(entry => entry.isIntersecting)) {
        this.zone.run(() => {
          if (this.page === 'home') this.loadNextHomeProducts();
          else this.loadNextCollectionProducts();
        });
        observer.unobserve(sentinel);
        observer.observe(sentinel);
      }
    }, { rootMargin: '400px 0px' });
    this.productsObserver = observer;
    observer.observe(sentinel);
  }

  ngOnInit(): void {
    if (!this.storeSlug) {
      this.loadConfiguredStore();
      return;
    }

    this.initializeStorefront();
  }

  ngOnDestroy(): void {
    this.productsObserver?.disconnect();
    if (this.stripeStatusPollTimer !== undefined) window.clearTimeout(this.stripeStatusPollTimer);
    this.profileImageRequestId++;
    this.revokeProfileImageObjectUrl();
    this.revokeProfileImagePreviewObjectUrl();
  }

  private initializeStorefront(): void {
    this.cart = this.cartState.forStore(this.storeSlug);
    this.restoreCustomerSession();
    if (this.customerSession) this.loadCustomerLoyaltyPoints();
    const params = this.route.snapshot.queryParamMap;
    const verificationToken = params.get('verifyEmail');
    const email = params.get('email') ?? '';
    const resetToken = params.get('resetPassword');
    if ((verificationToken || resetToken) && this.page !== 'account') {
      void this.router.navigate(this.accountRoute, {
        queryParams: {
          verifyEmail: verificationToken,
          resetPassword: resetToken,
          email: email || null,
        },
        replaceUrl: true,
      });
      return;
    }

    if (verificationToken && email) {
      this.verifyEmailFromLink(email, verificationToken);
    } else if (resetToken && email) {
      this.accountMode = 'reset';
      this.accountForm.email = email;
      this.accountForm.token = resetToken;
      this.clearAccountLinkFromAddress();
    }

    if (this.orderNumber) {
      const stripeReturn = params.has('stripe_transaction');
      this.paymentReturnInProgress = stripeReturn || params.has('payment');
      this.loadOrder(stripeReturn);
      return;
    }

    if (this.page === 'orders' && this.customerSession) this.loadCustomerOrders();
    this.loadStore();
  }

  private loadConfiguredStore(): void {
    this.http.get<unknown>('/storefront-config.json').subscribe({
      next: configuration => {
        const configuredSlug = storefrontConfigSlug(configuration);
        if (!configuredSlug) {
          this.loading = false;
          this.error = 'The configured store slug is missing or invalid. Set STOREFRONT_STORE_SLUG in the root .env file.';
          this.changeDetector.markForCheck();
          return;
        }

        this.storeSlug = configuredSlug;
        this.initializeStorefront();
      },
      error: error => {
        this.loading = false;
        this.error = apiErrorMessage(error, 'Could not load the configured storefront. Check STOREFRONT_STORE_SLUG and restart the storefront.');
        this.changeDetector.markForCheck();
      },
    });
  }

  get filteredProducts(): StoreProduct[] {
    const query = this.search.trim().toLowerCase();
    return (this.store?.products ?? []).filter(product =>
      (this.selectedCategoryId === null || product.categoryId === this.selectedCategoryId) &&
      `${product.name} ${product.sku} ${product.categoryName} ${product.description ?? ''}`
        .toLowerCase().includes(query),
    );
  }

  get productCategories(): Array<{ id: number; name: string }> {
    const categories = new Map<number, string>();
    for (const product of this.store?.products ?? []) {
      categories.set(product.categoryId, product.categoryName);
    }
    return [...categories.entries()]
      .map(([id, name]) => ({ id, name }))
      .sort((left, right) => left.name.localeCompare(right.name));
  }

  clearCatalogFilters(): void {
    this.search = '';
    this.selectedCategoryId = null;
    this.resetCollectionPaging();
  }

  get selectedProduct(): StoreProduct | null {
    const id = Number(this.productId);
    if (!Number.isSafeInteger(id) || id < 1) return null;
    return this.store?.products.find(product => product.id === id) ?? null;
  }

  get isStoreScopedRoute(): boolean {
    return this.route.snapshot.routeConfig?.path?.startsWith('shop/:storeSlug') ?? false;
  }

  get storeRoute(): string[] {
    return this.isStoreScopedRoute ? ['/shop', this.storeSlug] : ['/'];
  }

  get collectionRoute(): string[] {
    return this.isStoreScopedRoute
      ? ['/shop', this.storeSlug, 'collection']
      : ['/collection'];
  }

  get aboutRoute(): string[] {
    return this.isStoreScopedRoute ? ['/shop', this.storeSlug, 'about'] : ['/about'];
  }

  get checkoutRoute(): string[] {
    return this.isStoreScopedRoute ? ['/shop', this.storeSlug, 'checkout'] : ['/checkout'];
  }

  get accountRoute(): string[] {
    return this.isStoreScopedRoute ? ['/shop', this.storeSlug, 'account'] : ['/account'];
  }

  get profileRoute(): string[] {
    return [...this.accountRoute, 'profile'];
  }

  get ordersRoute(): string[] {
    return [...this.accountRoute, 'orders'];
  }

  get featuredProducts(): StoreProduct[] {
    return (this.store?.products ?? []).slice(0, 4);
  }

  get popularProducts(): StoreProduct[] {
    const products = this.store?.products ?? [];
    if (!this.hasPopularityData) {
      const picks = products.slice(this.featuredProducts.length, this.featuredProducts.length + 4);
      return picks.length ? picks : products.slice(0, 4);
    }

    return [...products]
      .sort((left, right) =>
        (right.popularity ?? 0) - (left.popularity ?? 0) ||
        left.name.localeCompare(right.name) ||
        left.id - right.id)
      .slice(0, 4);
  }

  get hasPopularityData(): boolean {
    return (this.store?.products ?? []).some(product => (product.popularity ?? 0) > 0);
  }

  get homeFeedProducts(): StoreProduct[] {
    const promotedIds = new Set(
      [...this.featuredProducts, ...this.popularProducts].map(product => product.id),
    );
    return (this.store?.products ?? []).filter(product => !promotedIds.has(product.id));
  }

  get visibleHomeProducts(): StoreProduct[] {
    return this.homeFeedProducts.slice(0, this.homeProductsVisibleCount);
  }

  get visibleCollectionProducts(): StoreProduct[] {
    return this.filteredProducts.slice(0, this.collectionProductsVisibleCount);
  }

  loadNextHomeProducts(): void {
    this.homeProductsVisibleCount = Math.min(
      this.homeProductsVisibleCount + HOME_PRODUCTS_BATCH_SIZE,
      this.homeFeedProducts.length,
    );
    this.changeDetector.markForCheck();
  }

  loadNextCollectionProducts(): void {
    this.collectionProductsVisibleCount = Math.min(
      this.collectionProductsVisibleCount + COLLECTION_PRODUCTS_BATCH_SIZE,
      this.filteredProducts.length,
    );
    this.changeDetector.markForCheck();
  }

  resetCollectionPaging(): void {
    this.collectionProductsVisibleCount = COLLECTION_PRODUCTS_INITIAL_COUNT;
  }

  selectCategory(categoryId: number | null): void {
    this.selectedCategoryId = categoryId;
    this.resetCollectionPaging();
  }

  setThemeMode(value: string): void {
    if (value === 'light' || value === 'dark' || value === 'system') {
      this.theme.setMode(value);
    }
  }

  setThemeColor(value: string): void {
    const color = this.theme.colors.find(option => option.id === value);
    if (color) this.theme.setColor(color.id);
  }

  productRoute(productId: number): string[] {
    return this.isStoreScopedRoute
      ? ['/shop', this.storeSlug, 'product', String(productId)]
      : ['/product', String(productId)];
  }

  get storeBrandInitial(): string {
    const storeName = this.store?.storeName ?? this.order?.storeSlug ?? 'Store';
    return storeName.trim().charAt(0).toUpperCase() || 'S';
  }

  get cartLines(): CartLine[] {
    const products = this.store?.products ?? [];
    return [...this.cart.entries()].flatMap(([key, entry]) => {
      const product = products.find(item => item.id === entry.productId);
      return product ? [{ key, product, quantity: entry.quantity, variantOptions: entry.variantOptions }] : [];
    });
  }

  get cartCount(): number {
    return [...this.cart.values()].reduce((total, entry) => total + entry.quantity, 0);
  }

  cartQuantityForProduct(product: StoreProduct): number {
    return [...this.cart.values()].reduce(
      (total, entry) => total + (entry.productId === product.id ? entry.quantity : 0),
      0,
    );
  }

  get cartSubtotal(): number {
    return this.cartLines.reduce((total, line) => total + line.product.unitPrice * line.quantity, 0);
  }

  setQuantity(line: CartLine, quantity: number): void {
    const boundedQuantity = Math.min(1000, Math.max(0, quantity));
    if (boundedQuantity === 0) this.cart.delete(line.key);
    else {
      const entry = this.cart.get(line.key);
      if (entry) this.cart.set(line.key, { ...entry, quantity: boundedQuantity });
    }
    this.invalidateCoupon();
    this.closeCheckoutIfCartEmpty();
  }

  decreaseQuantity(line: CartLine): void {
    this.setQuantity(line, line.quantity - 1);
  }

  removeFromCart(line: CartLine): void {
    this.cart.delete(line.key);
    this.invalidateCoupon();
    this.closeCheckoutIfCartEmpty();
  }

  async clearCart(): Promise<void> {
    if (!this.cartCount || !await this.confirmClearBag()) return;
    this.zone.run(() => {
      this.clearCartState();
      this.closeCheckoutIfCartEmpty();
      this.changeDetector.detectChanges();
    });
  }

  async clearCartFromDrawer(): Promise<void> {
    if (!this.cartCount || !await this.confirmClearBag()) return;
    this.zone.run(() => {
      this.clearCartState();
      this.changeDetector.detectChanges();
    });
  }

  private confirmClearBag(): Promise<boolean> {
    return this.notifications.confirm({
      title: 'Clear your bag?',
      text: 'All items will be removed from your bag.',
      confirmButtonText: 'Clear bag',
      cancelButtonText: 'Keep shopping',
      confirmButtonVariant: 'danger',
    });
  }

  private clearCartState(): void {
    this.cart.clear();
    this.pointsToRedeem = 0;
    this.invalidateCoupon();
  }

  openCartDrawer(): void {
    this.cartDrawerOpen = true;
  }

  closeCartDrawer(): void {
    this.cartDrawerOpen = false;
  }

  private closeCheckoutIfCartEmpty(): void {
    if (this.cartCount) return;
    this.cartDrawerOpen = false;
    if (this.page === 'checkout') void this.router.navigate(this.storeRoute);
  }

  adjustCartQuantity(product: StoreProduct, adjustment: number): void {
    if (adjustment > 0) {
      this.addToCart(product);
      return;
    }

    if (adjustment >= 0) return;
    const matchingEntries = [...this.cart.entries()].filter(([, entry]) => entry.productId === product.id);
    const lastEntry = matchingEntries[matchingEntries.length - 1];
    if (!lastEntry) return;

    const [key, entry] = lastEntry;
    if (entry.quantity <= 1) this.cart.delete(key);
    else this.cart.set(key, { ...entry, quantity: entry.quantity - 1 });
    this.invalidateCoupon();
    this.closeCheckoutIfCartEmpty();
  }

  addToCart(product: StoreProduct): void {
    if (product.variantOptions?.length) {
      this.variantProduct = product;
      this.variantSelection = Object.fromEntries(
        product.variantOptions.map(option => [option.name, option.values[0] ?? '']),
      );
      return;
    }
    this.addVariantToCart(product, {});
  }

  confirmVariantSelection(): void {
    if (!this.variantProduct) return;
    const options = this.variantProduct.variantOptions ?? [];
    if (Object.keys(this.variantSelection).length !== options.length ||
        options.some(option => !option.values.includes(this.variantSelection[option.name] ?? ''))) {
      this.toast.error('Choose an option for each product variant.', {
        className: 'store-toast store-toast-error',
      });
      return;
    }
    this.addVariantToCart(this.variantProduct, this.variantSelection);
    this.variantProduct = null;
  }

  cancelVariantSelection(): void {
    this.variantProduct = null;
    this.variantSelection = {};
  }

  private addVariantToCart(product: StoreProduct, variantOptions: Record<string, string>): void {
    const key = cartLineKey(product.id, variantOptions);
    const previous = this.cart.get(key);
    this.cart.set(key, {
      productId: product.id,
      quantity: Math.min(1000, (previous?.quantity ?? 0) + 1),
      variantOptions: { ...variantOptions },
    });
    this.invalidateCoupon();
    this.toast.success(`${product.name} added to bag.`, {
      className: 'store-toast store-toast-success',
    });
  }

  beginCheckout(): void {
    if (!this.cartCount || !this.store) return;
    this.initializeCheckout();
    this.cartDrawerOpen = false;
    void this.router.navigate(this.checkoutRoute);
  }

  private initializeCheckout(): void {
    const store = this.store;
    if (!store) return;
    this.invalidateCheckoutQuote();
    this.checkoutStep = 2;
    this.checkoutMessage = '';
    this.couponMessage = '';
    if (!this.availableDeliveryMethods.some(method => method.name === this.selectedDeliveryMethod)) {
      this.selectedDeliveryMethod = this.availableDeliveryMethods[0]?.name ?? '';
    }
    if (this.customerSession) {
      this.customer.customerName = this.customerSession.displayName;
      this.customer.email = this.customerSession.email;
      if (this.customerSession.phone) this.customer.phone = this.customerSession.phone;
    }
    const availablePaymentMethods = [
      store.cashOnDeliveryEnabled ? 'CashOnDelivery' : null,
      store.sslCommerzEnabled ? 'SslCommerz' : null,
      store.stripeEnabled ? 'Stripe' : null,
    ].filter((method): method is string => method !== null);
    if (!availablePaymentMethods.includes(this.selectedPaymentMethod)) {
      this.selectedPaymentMethod = availablePaymentMethods[0] ?? '';
    }
  }

  closeCheckout(): void {
    void this.router.navigate(this.storeRoute);
  }

  get availableDeliveryMethods(): Array<{ name: string; charge: number }> {
    if (this.store?.deliveryMethodsEnabled === false)
      return [{ name: 'Standard delivery', charge: 0 }];
    return this.store?.deliveryMethods?.length
      ? this.store.deliveryMethods
      : [{ name: 'Standard delivery', charge: 0 }];
  }

  applyCoupon(): void {
    if (!this.store || !this.couponCode.trim() || !this.selectedDeliveryMethod || this.checkingCoupon) return;
    this.checkingCoupon = true;
    this.couponMessage = '';
    this.invalidateCheckoutQuote();
    this.api.validateCoupon(this.storeSlug, {
      code: this.couponCode.trim(),
      subtotal: this.cartSubtotal,
      deliveryMethod: this.selectedDeliveryMethod,
    }).subscribe({
      next: result => {
        this.checkingCoupon = false;
        if (!result.isValid) {
          this.couponAppliedCode = null;
          this.couponDiscount = 0;
          this.couponMessage = result.error ?? 'This coupon cannot be used.';
        } else {
          this.couponAppliedCode = result.code;
          this.couponDiscount = result.discountAmount;
          this.couponMessage = `${result.code} applied.`;
        }
        this.refreshCheckoutQuote();
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.checkingCoupon = false;
        this.couponAppliedCode = null;
        this.couponDiscount = 0;
        this.couponMessage = apiErrorMessage(error, 'Could not validate this coupon.');
        this.refreshCheckoutQuote();
        this.changeDetector.markForCheck();
      },
    });
  }

  private invalidateCoupon(): void {
    this.couponAppliedCode = null;
    this.couponDiscount = 0;
    this.couponMessage = '';
    this.invalidateCheckoutQuote();
  }

  private invalidateCheckoutQuote(): void {
    this.checkoutQuoteRequestId++;
    this.checkoutQuote = null;
    this.checkoutQuoteLoading = false;
    this.checkoutQuoteError = false;
  }

  refreshCheckoutQuote(): void {
    if (!this.store || !this.cartLines.length || !this.selectedDeliveryMethod) return;
    const requestId = ++this.checkoutQuoteRequestId;
    this.checkoutQuote = null;
    this.checkoutQuoteLoading = true;
    this.checkoutQuoteError = false;
    this.checkoutMessage = '';
    const request = {
      countryCode: this.customer.countryCode.trim().toUpperCase(),
      region: this.customer.region.trim() || null,
      deliveryMethod: this.selectedDeliveryMethod,
      couponCode: this.couponAppliedCode,
      pointsToRedeem: this.customerSession ? this.pointsToRedeem : 0,
      lines: this.cartLines.map(line => ({
        productId: line.product.id,
        quantity: line.quantity,
        variantOptions: line.variantOptions,
      })),
    };
    const quoteRequest = this.customerSession
      ? this.api.getCheckoutQuote(this.storeSlug, request, this.customerSession.accessToken)
      : this.api.getCheckoutQuote(this.storeSlug, request);
    quoteRequest.subscribe({
      next: quote => {
        if (requestId !== this.checkoutQuoteRequestId) return;
        this.checkoutQuoteLoading = false;
        this.checkoutQuoteError = false;
        this.checkoutQuote = quote;
        this.changeDetector.markForCheck();
      },
      error: error => {
        if (requestId !== this.checkoutQuoteRequestId) return;
        if (this.handleExpiredCustomerSession(error)) return;
        this.checkoutQuoteLoading = false;
        this.checkoutQuoteError = true;
        this.checkoutMessage = apiErrorMessage(error, 'We could not calculate tax and delivery for this address.');
        this.changeDetector.markForCheck();
      },
    });
  }

  applyLoyaltyPoints(): void {
    if (!Number.isSafeInteger(this.pointsToRedeem) || this.pointsToRedeem < 0) {
      this.checkoutMessage = 'Enter a whole number of loyalty points to redeem.';
      return;
    }
    this.refreshCheckoutQuote();
  }

  redeemMaximumLoyaltyPoints(maximum: number): void {
    this.pointsToRedeem = Math.max(0, Math.floor(maximum));
    this.refreshCheckoutQuote();
  }

  goToCheckoutStep(step: CheckoutStep): void {
    if (step !== 3) this.invalidateCheckoutQuote();
    this.checkoutStep = step;
    this.checkoutMessage = '';
  }

  onDeliveryMethodChange(method: string): void {
    this.selectedDeliveryMethod = method;
    this.invalidateCoupon();
  }

  continueToPayment(form: NgForm): void {
    if (!form.valid) {
      form.control.markAllAsTouched();
      this.checkoutMessage = 'Please complete the required delivery details to continue.';
      return;
    }

    this.goToCheckoutStep(3);
    this.refreshCheckoutQuote();
  }

  submitCheckout(form: NgForm): void {
    if (this.checkoutStep === 1) {
      this.goToCheckoutStep(2);
      return;
    }
    if (this.checkoutStep === 2) {
      this.continueToPayment(form);
      return;
    }

    if (!form.valid) {
      form.control.markAllAsTouched();
      this.checkoutMessage = 'Please review the checkout details and try again.';
      return;
    }
    if (!this.selectedPaymentMethod) {
      this.checkoutMessage = 'Please choose a payment method.';
      return;
    }
    if (!this.isPaymentMethodEnabled(this.selectedPaymentMethod)) {
      this.checkoutMessage = 'That payment method is no longer available. Choose another option.';
      return;
    }
    if (this.selectedPaymentMethod === 'SslCommerz' && !this.customer.postalCode.trim()) {
      this.checkoutMessage = 'A postal code is required for online payment. Go back to delivery to add it.';
      return;
    }
    if (this.checkoutQuoteLoading) {
      this.checkoutMessage = 'Please wait while we confirm tax and delivery for your address.';
      return;
    }
    if (!this.checkoutQuote) {
      this.checkoutMessage = 'Calculate the tax and delivery total before placing your order.';
      this.refreshCheckoutQuote();
      return;
    }

    this.checkoutMessage = '';
    this.placeOrder();
  }

  setAccountMode(mode: CustomerAccountMode): void {
    this.accountMode = mode;
    this.accountMessage = '';
  }

  onProfileImageSelected(event: Event): void {
    const input = event.currentTarget as HTMLInputElement;
    const image = input.files?.[0];
    input.value = '';
    if (!image) return;

    this.selectedProfileImage = null;
    this.revokeProfileImagePreviewObjectUrl();
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(image.type)) {
      this.profileImageMessage = 'Choose a JPEG, PNG, or WebP image.';
      this.changeDetector.markForCheck();
      return;
    }
    if (image.size <= 0 || image.size > 5 * 1024 * 1024) {
      this.profileImageMessage = 'Choose an image no larger than 5 MB.';
      this.changeDetector.markForCheck();
      return;
    }

    this.selectedProfileImage = image;
    this.profileImageMessage = '';
    this.profileImagePreviewObjectUrl = URL.createObjectURL(image);
    this.profileImagePreviewUrl = this.profileImagePreviewObjectUrl;
    this.changeDetector.markForCheck();
  }

  uploadCustomerProfileImage(): void {
    const session = this.customerSession;
    const image = this.selectedProfileImage;
    if (!session || !image || this.profileImageSaving) return;

    this.profileImageSaving = true;
    this.profileImageMessage = '';
    this.api.uploadStoreCustomerProfileImage(
      this.storeSlug,
      image,
      session.accessToken,
    ).subscribe({
      next: profile => {
        this.profileImageSaving = false;
        this.profileImageRequestId++;
        const previewUrl = this.profileImagePreviewUrl;
        const previewObjectUrl = this.profileImagePreviewObjectUrl;
        this.setCustomerSession({ ...session, profileImageUrl: profile.profileImageUrl }, false, false);
        this.selectedProfileImage = null;
        this.profileImagePreviewUrl = null;
        this.profileImagePreviewObjectUrl = null;
        if (previewUrl && previewObjectUrl) {
          this.revokeProfileImageObjectUrl();
          this.customerProfileImageUrl = previewUrl;
          this.profileImageObjectUrl = previewObjectUrl;
        } else if (profile.profileImageUrl) {
          this.loadCustomerProfileImage(profile.profileImageUrl, session.accessToken);
        }
        this.profileImageMessage = 'Your profile photo has been updated.';
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.profileImageSaving = false;
        if (this.handleExpiredCustomerSession(error)) return;
        this.profileImageMessage = apiErrorMessage(error, 'We could not upload your profile photo. Try again.');
        this.changeDetector.markForCheck();
      },
    });
  }

  saveCustomerProfile(): void {
    const session = this.customerSession;
    if (!session || this.profileSaving) return;

    const phone = this.profilePhone.trim();
    if (!phone) {
      this.profileMessage = 'Enter a mobile number.';
      return;
    }
    if (phone.length > 40) {
      this.profileMessage = 'Mobile number must be 40 characters or fewer.';
      return;
    }

    this.profileSaving = true;
    this.profileMessage = '';
    this.api.updateStoreCustomerProfile(
      this.storeSlug,
      { phone },
      session.accessToken,
    ).subscribe({
      next: updatedSession => {
        this.profileSaving = false;
        this.setCustomerSession(updatedSession, true, false);
        this.customer.phone = updatedSession.phone;
        this.profileMessage = 'Mobile number saved. It will be filled in at checkout.';
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.profileSaving = false;
        if (this.handleExpiredCustomerSession(error)) return;
        this.profileMessage = apiErrorMessage(error, 'We could not save your mobile number. Try again.');
        this.changeDetector.markForCheck();
      },
    });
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
          this.accountMessage = '';
          void this.router.navigate(this.profileRoute);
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
            void this.router.navigate(this.profileRoute);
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
    this.pointsToRedeem = 0;
    this.invalidateCheckoutQuote();
    this.accountMode = 'login';
    this.accountMessage = '';
    this.toast.success('You have signed out.', {
      className: 'store-toast store-toast-success',
    });
    void this.router.navigate(this.accountRoute);
    this.changeDetector.markForCheck();
  }

  placeOrder(): void {
    if (!this.store || !this.cartLines.length || this.submitting) return;
    const checkoutQuote = this.checkoutQuote;
    if (!checkoutQuote) {
      this.checkoutMessage = 'Calculate the tax and delivery total before placing your order.';
      this.refreshCheckoutQuote();
      return;
    }
    if (this.customerSession && checkoutQuote.pointsRedeemed !== this.pointsToRedeem) {
      this.checkoutMessage = 'Apply your loyalty points to refresh the checkout total.';
      this.refreshCheckoutQuote();
      return;
    }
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
      deliveryMethod: this.selectedDeliveryMethod,
      couponCode: this.couponAppliedCode,
      expectedGrandTotal: checkoutQuote.grandTotal,
      pointsToRedeem: this.customerSession ? this.pointsToRedeem : 0,
      lines: this.cartLines.map(line => ({
        productId: line.product.id,
        quantity: line.quantity,
        variantOptions: line.variantOptions,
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
          try {
            sessionStorage.setItem(
              this.pendingPaymentCartKey(),
              JSON.stringify({
                orderNumber: order.orderNumber,
                lines: this.cartLines.map(line => ({
                  productId: line.product.id,
                  quantity: line.quantity,
                  variantOptions: line.variantOptions,
                })),
              } satisfies PendingPaymentCart),
            );
          } catch {
            this.checkoutMessage = 'We could not save your bag for the payment redirect. Please try again.';
            this.toast.error(this.checkoutMessage, { className: 'store-toast store-toast-error' });
            this.changeDetector.markForCheck();
            return;
          }
          window.location.assign(order.gatewayUrl);
          return;
        }
        this.order = order;
        this.orderNumber = order.orderNumber;
        this.cart.clear();
        this.pointsToRedeem = 0;
        window.history.replaceState(
          {},
          '',
          `/shop/${encodeURIComponent(this.storeSlug)}/order/${encodeURIComponent(order.orderNumber)}`,
        );
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.submitting = false;
        if (this.handleExpiredCustomerSession(error)) {
          this.checkoutQuote = null;
          this.checkoutQuoteError = true;
          this.toast.error(this.checkoutMessage, { className: 'store-toast store-toast-error' });
          this.changeDetector.markForCheck();
          return;
        }
        this.checkoutMessage = apiErrorMessage(
          error,
          'We could not submit your order. Please review the details and try again.',
        );
        this.checkoutQuote = null;
        this.checkoutQuoteError = true;
        this.toast.error(this.checkoutMessage, { className: 'store-toast store-toast-error' });
        this.changeDetector.markForCheck();
      },
    });
  }

  returnToStore(): void {
    if (this.stripeStatusPollTimer !== undefined) {
      window.clearTimeout(this.stripeStatusPollTimer);
      this.stripeStatusPollTimer = undefined;
    }
    this.checkingStripePayment = false;
    this.order = null;
    this.orderNumber = null;
    this.loading = false;
    this.paymentReturnInProgress = false;
    window.history.replaceState({}, '', `/shop/${encodeURIComponent(this.storeSlug)}`);
    this.loadStore();
  }

  orderStatusText(order: CommerceOrder): string {
    if (order.status === 'Delivered') return 'Your order has been delivered.';
    if (order.status === 'Shipped') return 'Your order is on its way.';
    if (order.status === 'Packed') return 'Your order has been packed for delivery.';
    if (order.status === 'Processing') return 'Your order is being prepared.';
    if (order.paymentStatus === 'Paid') return 'Payment confirmed. The store is preparing your order.';
    if (order.paymentStatus === 'Due') return 'Your order is reserved. Payment will be collected on delivery.';
    if (order.paymentStatus === 'Initiated')
      return 'Payment is being confirmed. Do not start another payment for this order.';
    if (order.status === 'PaymentFailed') return 'The online payment did not complete. Please contact the store.';
    if (order.status === 'PaymentCancelled') return 'The online payment was cancelled.';
    if (order.status === 'PaymentReview') return 'The payment is being reviewed. Please contact the store if you need help.';
    return 'Your order was received and is awaiting payment confirmation.';
  }

  paymentMethodLabel(method: string): string {
    if (method === 'SslCommerz') return 'SSLCOMMERZ online payment';
    if (method === 'Stripe') return 'Stripe online payment';
    return 'Cash on delivery';
  }

  private loadStore(): void {
    this.loading = true;
    this.error = '';
    this.api.getPublicStore(this.storeSlug).subscribe({
      next: store => {
        this.store = store;
        if (store.customerAccountsEnabled === false && this.customerSession)
          this.clearCustomerSession();
        if (store.couponsEnabled === false) {
          this.couponCode = '';
          this.invalidateCoupon();
        }
        if (this.page === 'checkout' && !this.cartCount) {
          this.loading = false;
          void this.router.navigate(this.storeRoute);
          return;
        }
        if (!this.customer.countryCode && store.homeCountryCode) {
          this.customer = { ...this.customer, countryCode: store.homeCountryCode };
        }
        if (!this.availableDeliveryMethods.some(method => method.name === this.selectedDeliveryMethod)) {
          this.selectedDeliveryMethod = this.availableDeliveryMethods[0]?.name ?? '';
        }
        if (this.page === 'checkout') this.initializeCheckout();
        this.setStoreFavicon(store.logoUrl);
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

  private setStoreFavicon(logoUrl: string | null | undefined): void {
    const favicon = this.document.querySelector<HTMLLinkElement>('link[rel="icon"]');
    if (favicon) favicon.href = logoUrl || '/favicon.svg';
  }

  private loadOrder(pollStripe = false, attempt = 0): void {
    if (!pollStripe || !this.order) this.loading = true;
    this.error = '';
    this.checkingStripePayment = pollStripe;
    this.api.getPublicOrder(this.storeSlug, this.orderNumber!).subscribe({
      next: order => {
        this.order = order;
        this.loading = false;
        this.restorePendingPaymentCart(order);
        if (pollStripe &&
            order.paymentStatus === 'Initiated' &&
            attempt < STRIPE_STATUS_POLL_MAX_ATTEMPTS) {
          this.stripeStatusPollTimer = window.setTimeout(
            () => this.loadOrder(true, attempt + 1),
            STRIPE_STATUS_POLL_INTERVAL_MS,
          );
        } else if (pollStripe) {
          this.checkingStripePayment = false;
          window.history.replaceState({}, '', window.location.pathname);
        }
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.loading = false;
        this.checkingStripePayment = false;
        this.error = apiErrorMessage(error, 'We could not find this order.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadCustomerOrders(): void {
    this.loadCustomerOrdersPage(1);
  }

  get customerOrdersRangeStart(): number {
    return this.customerOrdersTotalCount === 0
      ? 0
      : (this.customerOrdersPage - 1) * this.customerOrdersPageSize + 1;
  }

  get customerOrdersRangeEnd(): number {
    return Math.min(this.customerOrdersPage * this.customerOrdersPageSize, this.customerOrdersTotalCount);
  }

  goToCustomerOrdersPage(page: number): void {
    if (page < 1 || page > this.customerOrdersTotalPages || page === this.customerOrdersPage) return;
    this.loadCustomerOrdersPage(page);
  }

  private loadCustomerOrdersPage(page: number): void {
    if (!this.customerSession) return;
    this.ordersLoading = true;
    this.accountMessage = '';
    this.api.getStoreCustomerOrders(
      this.storeSlug,
      this.customerSession.accessToken,
      page,
      this.customerOrdersPageSize,
    ).subscribe({
      next: result => {
        this.ordersLoading = false;
        this.customerOrders = result.items;
        this.customerOrdersPage = result.page;
        this.customerOrdersTotalCount = result.totalCount;
        this.customerOrdersTotalPages = result.totalPages;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.ordersLoading = false;
        if (this.handleExpiredCustomerSession(error)) return;
        this.accountMessage = apiErrorMessage(error, 'We could not load your order history.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private verifyEmailFromLink(email: string, token: string): void {
    this.accountSubmitting = true;
    this.accountMode = 'login';
    this.api.verifyStoreCustomerEmail(this.storeSlug, { email, token }).subscribe({
      next: session => {
        this.accountSubmitting = false;
        this.setCustomerSession(session);
        this.accountMessage = 'Your email is verified. You are now signed in.';
        this.toast.success(this.accountMessage, {
          className: 'store-toast store-toast-success',
        });
        void this.router.navigate(this.profileRoute);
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
    const phone = sessionStorage.getItem(`${key}.phone`) ?? '';
    const profileImageUrl = sessionStorage.getItem(`${key}.profileImageUrl`);
    if (accessToken && this.isCustomerAccessTokenExpired(accessToken)) {
      this.clearCustomerSession();
      this.accountMessage = 'Your store session has expired or is no longer valid. Please sign in again.';
      return;
    }
    if (accessToken && email && displayName) {
      this.customerSession = { accessToken, email, displayName, phone, profileImageUrl };
      this.profilePhone = phone;
      if (profileImageUrl) this.loadCustomerProfileImage(profileImageUrl, accessToken);
    }
  }

  private setCustomerSession(
    session: StoreCustomerSession,
    reloadProfileImage = true,
    reloadLoyaltyPoints = true,
  ): void {
    const previousProfileImageUrl = this.customerSession?.profileImageUrl;
    this.customerSession = session;
    this.profilePhone = session.phone;
    const key = this.customerSessionKey();
    sessionStorage.setItem(`${key}.token`, session.accessToken);
    sessionStorage.setItem(`${key}.email`, session.email);
    sessionStorage.setItem(`${key}.displayName`, session.displayName);
    sessionStorage.setItem(`${key}.phone`, session.phone);
    if (session.profileImageUrl) sessionStorage.setItem(`${key}.profileImageUrl`, session.profileImageUrl);
    else sessionStorage.removeItem(`${key}.profileImageUrl`);
    if (reloadProfileImage && previousProfileImageUrl !== session.profileImageUrl) {
      if (session.profileImageUrl) this.loadCustomerProfileImage(session.profileImageUrl, session.accessToken);
      else {
        this.profileImageRequestId++;
        this.revokeProfileImageObjectUrl();
      }
    }
    if (reloadLoyaltyPoints) this.loadCustomerLoyaltyPoints();
  }

  private clearCustomerSession(): void {
    const key = this.customerSessionKey();
    sessionStorage.removeItem(`${key}.token`);
    sessionStorage.removeItem(`${key}.email`);
    sessionStorage.removeItem(`${key}.displayName`);
    sessionStorage.removeItem(`${key}.phone`);
    sessionStorage.removeItem(`${key}.profileImageUrl`);
    this.profileImageRequestId++;
    this.revokeProfileImageObjectUrl();
    this.revokeProfileImagePreviewObjectUrl();
    this.customerSession = null;
    this.profilePhone = '';
    this.selectedProfileImage = null;
    this.profileMessage = '';
    this.profileImageMessage = '';
    this.loyaltyPoints = null;
    this.loyaltyPointsLoading = false;
    this.loyaltyPointsError = '';
  }

  private loadCustomerProfileImage(profileImageUrl: string, accessToken: string): void {
    const requestId = ++this.profileImageRequestId;
    this.revokeProfileImageObjectUrl();
    this.customerProfileImageUrl = null;
    this.api.getStoreCustomerProfileImage(this.storeSlug, profileImageUrl, accessToken).subscribe({
      next: image => {
        if (requestId !== this.profileImageRequestId ||
            this.customerSession?.accessToken !== accessToken) return;
        this.profileImageObjectUrl = URL.createObjectURL(image);
        this.customerProfileImageUrl = this.profileImageObjectUrl;
        this.changeDetector.markForCheck();
      },
      error: error => {
        if (requestId !== this.profileImageRequestId ||
            this.customerSession?.accessToken !== accessToken) return;
        if (this.handleExpiredCustomerSession(error)) return;
        this.profileImageMessage = apiErrorMessage(error, 'We could not load your profile photo.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private revokeProfileImageObjectUrl(): void {
    if (this.profileImageObjectUrl) URL.revokeObjectURL(this.profileImageObjectUrl);
    this.profileImageObjectUrl = null;
    this.customerProfileImageUrl = null;
  }

  private revokeProfileImagePreviewObjectUrl(): void {
    if (this.profileImagePreviewObjectUrl) URL.revokeObjectURL(this.profileImagePreviewObjectUrl);
    this.profileImagePreviewObjectUrl = null;
    this.profileImagePreviewUrl = null;
  }

  private loadCustomerLoyaltyPoints(): void {
    const session = this.customerSession;
    if (!session) return;
    this.loyaltyPointsLoading = true;
    this.loyaltyPointsError = '';
    this.api.getStoreCustomerLoyalty(this.storeSlug, session.accessToken).subscribe({
      next: balance => {
        this.loyaltyPoints = balance.availablePoints;
        this.loyaltyPointsLoading = false;
        if (this.checkoutQuote) this.refreshCheckoutQuote();
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.loyaltyPoints = null;
        this.loyaltyPointsLoading = false;
        if (this.handleExpiredCustomerSession(error)) return;
        this.loyaltyPointsError = apiErrorMessage(error, 'Could not load your loyalty points.');
        this.changeDetector.markForCheck();
      },
    });
  }

  private customerSessionKey(): string {
    return `finora.storeCustomer.${this.storeSlug}`;
  }

  private isCustomerAccessTokenExpired(accessToken: string): boolean {
    const payload = accessToken.split('.')[1];
    if (!payload) return true;

    try {
      const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
      const padded = base64.padEnd(Math.ceil(base64.length / 4) * 4, '=');
      const claims: unknown = JSON.parse(atob(padded));
      if (typeof claims !== 'object' || claims === null || !('exp' in claims)) return true;
      return typeof claims.exp !== 'number' || claims.exp * 1000 <= Date.now();
    } catch {
      return true;
    }
  }

  private handleExpiredCustomerSession(error: unknown): boolean {
    if (!(error instanceof HttpErrorResponse) || error.status !== 401) return false;

    if (this.customerSession) {
      this.clearCustomerSession();
      this.pointsToRedeem = 0;
      this.invalidateCheckoutQuote();
    }
    const message = 'Your store session has expired or is no longer valid. Please sign in again.';
    this.accountMessage = message;
    this.profileMessage = message;
    this.profileImageMessage = message;
    this.checkoutMessage = message;
    this.changeDetector.markForCheck();
    return true;
  }

  private clearAccountLinkFromAddress(): void {
    void this.router.navigate(this.accountRoute, { replaceUrl: true });
  }

  private accountRequestFailed(error: unknown, fallback: string): void {
    this.accountSubmitting = false;
    this.accountMessage = apiErrorMessage(error, fallback);
    this.changeDetector.markForCheck();
  }

  private isPaymentMethodEnabled(method: string): boolean {
    if (!this.store) return false;
    if (method === 'CashOnDelivery') return this.store.cashOnDeliveryEnabled;
    if (method === 'SslCommerz') return this.store.sslCommerzEnabled;
    if (method === 'Stripe') return this.store.stripeEnabled;
    return false;
  }

  private cartMatchesOrder(order: CommerceOrder): boolean {
    const orderedQuantities = new Map<string, number>();
    for (const line of order.lines) {
      const key = cartLineKey(line.productId, line.variantOptions ?? {});
      orderedQuantities.set(key, (orderedQuantities.get(key) ?? 0) + line.quantity);
    }

    return this.cart.size === orderedQuantities.size &&
      [...orderedQuantities].every(([key, quantity]) => this.cart.get(key)?.quantity === quantity);
  }

  private pendingPaymentCartKey(): string {
    return `finora.storePendingPayment.${this.storeSlug}`;
  }

  private restorePendingPaymentCart(order: CommerceOrder): void {
    const key = this.pendingPaymentCartKey();
    const serialized = sessionStorage.getItem(key);
    if (!serialized) {
      if (this.paymentReturnInProgress &&
          order.paymentStatus === 'Paid' &&
          this.cartMatchesOrder(order)) {
        this.cart.clear();
      }
      return;
    }

    let pending: unknown;
    try {
      pending = JSON.parse(serialized);
    } catch {
      sessionStorage.removeItem(key);
      this.toast.error('We could not restore your saved bag after payment.', {
        className: 'store-toast store-toast-error',
      });
      return;
    }

    if (!isPendingPaymentCart(pending)) {
      sessionStorage.removeItem(key);
      this.toast.error('We could not restore your saved bag after payment.', {
        className: 'store-toast store-toast-error',
      });
      return;
    }
    if (pending.orderNumber !== order.orderNumber || !this.pendingCartMatchesOrder(pending, order)) return;

    if (order.paymentStatus === 'Paid') {
      if (this.cartMatchesOrder(order)) this.cart.clear();
      sessionStorage.removeItem(key);
      return;
    }

    for (const line of pending.lines) {
      const variantOptions = line.variantOptions ?? {};
      this.cart.set(cartLineKey(line.productId, variantOptions), {
        productId: line.productId,
        quantity: line.quantity,
        variantOptions,
      });
    }
    if (order.paymentStatus !== 'Initiated') sessionStorage.removeItem(key);
  }

  private pendingCartMatchesOrder(pending: PendingPaymentCart, order: CommerceOrder): boolean {
    const quantities = new Map<string, number>();
    for (const line of pending.lines) {
      const key = cartLineKey(line.productId, line.variantOptions ?? {});
      quantities.set(key, (quantities.get(key) ?? 0) + line.quantity);
    }
    const orderQuantities = new Map<string, number>();
    for (const line of order.lines) {
      const key = cartLineKey(line.productId, line.variantOptions ?? {});
      orderQuantities.set(key, (orderQuantities.get(key) ?? 0) + line.quantity);
    }
    return quantities.size === orderQuantities.size &&
      [...orderQuantities].every(([key, quantity]) => quantities.get(key) === quantity);
  }
}

function storefrontConfigSlug(value: unknown): string | null {
  if (typeof value !== 'object' || value === null || !('storeSlug' in value) || typeof value.storeSlug !== 'string') {
    return null;
  }

  const slug = value.storeSlug.trim();
  return /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slug) ? slug : null;
}

function isPendingPaymentCart(value: unknown): value is PendingPaymentCart {
  if (typeof value !== 'object' || value === null || !('orderNumber' in value) || !('lines' in value)) {
    return false;
  }
  return typeof value.orderNumber === 'string' &&
    Array.isArray(value.lines) &&
    value.lines.every(line =>
      typeof line === 'object' &&
      line !== null &&
      'productId' in line &&
      typeof line.productId === 'number' &&
      Number.isSafeInteger(line.productId) &&
      'quantity' in line &&
      typeof line.quantity === 'number' &&
      line.productId > 0 &&
      line.quantity > 0 &&
      line.quantity <= 1000 &&
      (!('variantOptions' in line) || isVariantSelection(line.variantOptions)));
}

function isVariantSelection(value: unknown): value is Record<string, string> {
  return typeof value === 'object' &&
    value !== null &&
    !Array.isArray(value) &&
    Object.entries(value).every(([key, option]) => key.length > 0 && typeof option === 'string');
}

function cartLineKey(productId: number, variantOptions: Record<string, string>): string {
  const normalizedOptions = Object.entries(variantOptions)
    .map(([name, value]) => [name.toLocaleLowerCase(), value.toLocaleLowerCase()] as const)
    .sort(([left], [right]) => left.localeCompare(right));
  return `${productId}:${JSON.stringify(normalizedOptions)}`;
}
