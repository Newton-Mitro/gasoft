import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, Input, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HotToastService } from '@ngxpert/hot-toast';
import { CommerceApiService, CommerceOrder, CreateCommerceOrder, PublicStore, StoreProduct } from '../../core/commerce-api.service';
import { apiErrorMessage } from '../../core/api-error';

interface CartLine {
  product: StoreProduct;
  quantity: number;
}

@Component({
  selector: 'commerce-storefront',
  imports: [CommonModule, FormsModule],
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
  error = '';
  checkoutOpen = false;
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
  ) {}

  ngOnInit(): void {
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
    this.selectedPaymentMethod = this.store.cashOnDeliveryEnabled ? 'CashOnDelivery' : 'SslCommerz';
    this.checkoutOpen = true;
  }

  placeOrder(): void {
    if (!this.store || !this.cartLines.length) return;
    const request: CreateCommerceOrder = {
      customerName: this.customer.customerName.trim(),
      email: this.customer.email.trim(),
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
    this.api.createPublicOrder(this.storeSlug, request).subscribe({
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
}
