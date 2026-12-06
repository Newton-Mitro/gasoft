import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { NgZone } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormControl, NgForm, Validators } from '@angular/forms';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { HotToastService } from '@ngxpert/hot-toast';
import { of, throwError } from 'rxjs';
import { CommerceApiService, CommerceOrder, StoreProduct } from './commerce-api.service';
import { CommerceCartService } from './commerce-cart.service';
import { CommerceStorefront } from './commerce-storefront';
import { StoreNotificationService } from '../../shared/services/store-notification.service';

function createProducts(count: number): StoreProduct[] {
  return Array.from({ length: count }, (_, index) => {
    const id = index + 1;
    const categoryId = id % 2 === 0 ? 2 : 1;
    return {
      id,
      categoryId,
      categoryName: `Category ${categoryId}`,
      sku: `ITEM-${id}`,
      name: `Item ${String(id).padStart(2, '0')}`,
      description: null,
      unitCode: 'EA',
      unitPrice: 10,
      currencyCode: 'CAD',
      imageUrl: null,
      popularity: id,
    };
  });
}

function createOrder(paymentStatus: string, status: string): CommerceOrder {
  return {
    orderNumber: 'ORD-1001',
    status,
    paymentMethod: 'Stripe',
    paymentStatus,
    currencyCode: 'CAD',
    subtotal: 10,
    taxTotal: 0,
    grandTotal: 10,
    lines: [{
      productId: 1,
      sku: 'ITEM-1',
      name: 'Item 01',
      quantity: 1,
      unitPrice: 10,
      total: 10,
    }],
  };
}

describe('CommerceStorefront checkout', () => {
  let fixture: ComponentFixture<CommerceStorefront>;
  let page: CommerceStorefront;
  const routeState = {
    snapshot: {
      queryParamMap: convertToParamMap({}),
      routeConfig: { path: '' as string | undefined },
    },
  };
  let api: {
    getPublicStore: ReturnType<typeof vi.fn>;
    getPublicOrder: ReturnType<typeof vi.fn>;
    getStoreCustomerOrders: ReturnType<typeof vi.fn>;
    getStoreCustomerLoyalty: ReturnType<typeof vi.fn>;
    updateStoreCustomerProfile: ReturnType<typeof vi.fn>;
    uploadStoreCustomerProfileImage: ReturnType<typeof vi.fn>;
    getStoreCustomerProfileImage: ReturnType<typeof vi.fn>;
    createPublicOrder: ReturnType<typeof vi.fn>;
    getCheckoutQuote: ReturnType<typeof vi.fn>;
  };
  let notifications: { confirm: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    routeState.snapshot.routeConfig.path = '';
    routeState.snapshot.queryParamMap = convertToParamMap({});
    sessionStorage.clear();
    api = {
      getPublicStore: vi.fn(),
      getPublicOrder: vi.fn(),
      getStoreCustomerOrders: vi.fn(),
      getStoreCustomerLoyalty: vi.fn().mockReturnValue(of({ availablePoints: 0 })),
      updateStoreCustomerProfile: vi.fn(),
      uploadStoreCustomerProfileImage: vi.fn(),
      getStoreCustomerProfileImage: vi.fn(),
      createPublicOrder: vi.fn(),
      getCheckoutQuote: vi.fn(),
    };
    notifications = { confirm: vi.fn().mockResolvedValue(true) };
    TestBed.configureTestingModule({
      imports: [CommerceStorefront],
      providers: [
        provideHttpClient(),
        { provide: CommerceApiService, useValue: api },
        { provide: HotToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: StoreNotificationService, useValue: notifications },
        {
          provide: ActivatedRoute,
          useValue: routeState,
        },
        { provide: Router, useValue: { navigate: vi.fn() } },
      ],
    });

    fixture = TestBed.createComponent(CommerceStorefront);
    page = fixture.componentInstance;
  });

  it('requires valid delivery details before advancing to payment', () => {
    page.checkoutStep = 2;
    const form = new NgForm([], []);
    form.control.addControl('customerName', new FormControl('', Validators.required));

    page.continueToPayment(form);

    expect(page.checkoutStep).toBe(2);
    expect(page.checkoutMessage).toContain('required delivery details');
    expect(form.control.touched).toBe(true);

    form.control.get('customerName')?.setValue('A shopper');
    page.continueToPayment(form);

    expect(page.checkoutStep).toBe(3);
    expect(page.checkoutMessage).toBe('');
  });

  it('keeps storefront variant choices separate and includes them in checkout quotes', () => {
    page.storeSlug = 'apple';
    const product: StoreProduct = {
      ...createProducts(1)[0],
      variantOptions: [
        { name: 'Size', values: ['Small', 'Large'] },
        { name: 'Color', values: ['Black', 'Blue'] },
      ],
    };
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: [product],
    };

    page.addToCart(product);
    page.variantSelection = { Size: 'Extra large', Color: 'Black' };
    page.confirmVariantSelection();
    expect(page.cart.size).toBe(0);
    expect(page.variantProduct).toBe(product);

    page.variantSelection = { Size: 'Large', Color: 'Black' };
    page.confirmVariantSelection();
    page.addToCart(product);
    page.variantSelection = { Size: 'Small', Color: 'Blue' };
    page.confirmVariantSelection();

    expect(page.cart.size).toBe(2);
    expect(page.cartLines.map(line => line.variantOptions)).toEqual([
      { Size: 'Large', Color: 'Black' },
      { Size: 'Small', Color: 'Blue' },
    ]);

    page.selectedDeliveryMethod = 'Standard delivery';
    api.getCheckoutQuote.mockReturnValue(of({
      currencyCode: 'CAD',
      subtotal: 20,
      discountTotal: 0,
      shippingTotal: 0,
      taxTotal: 0,
      grandTotal: 20,
      deliveryMethod: 'Standard delivery',
      couponCode: null,
      taxComponents: [],
    }));
    page.refreshCheckoutQuote();

    expect(api.getCheckoutQuote).toHaveBeenCalledWith('apple', expect.objectContaining({
      lines: [
        { productId: 1, quantity: 1, variantOptions: { Size: 'Large', Color: 'Black' } },
        { productId: 1, quantity: 1, variantOptions: { Size: 'Small', Color: 'Blue' } },
      ],
    }));
  });

  it('saves the customer mobile number and uses it to prefill checkout', () => {
    page.storeSlug = 'apple';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.customerSession = {
      accessToken: 'customer-token',
      email: 'shopper@example.com',
      displayName: 'Shopper',
      phone: '',
    };
    page.profilePhone = '+880 1712 345678';
    api.updateStoreCustomerProfile.mockReturnValue(of({
      ...page.customerSession,
      phone: '+880 1712 345678',
    }));

    page.saveCustomerProfile();

    expect(api.updateStoreCustomerProfile).toHaveBeenCalledWith(
      'apple',
      { phone: '+880 1712 345678' },
      'customer-token',
    );
    expect(page.customerSession?.phone).toBe('+880 1712 345678');
    expect(sessionStorage.getItem('finora.storeCustomer.apple.phone')).toBe('+880 1712 345678');

    page.beginCheckout();

    expect(page.customer.phone).toBe('+880 1712 345678');
  });

  it('uploads a profile photo and persists its URL with the store customer session', () => {
    const profileImageUrl = '/api/v1/account/profile/image/42/avatar.jpg';
    const image = new File(['photo'], 'avatar.jpg', { type: 'image/jpeg' });
    const urlApi = {
      createObjectURL: vi.fn(() => 'blob:profile-photo'),
      revokeObjectURL: vi.fn(),
    };
    page.storeSlug = 'apple';
    page.customerSession = {
      accessToken: 'customer-token',
      email: 'shopper@example.com',
      displayName: 'Shopper',
      phone: '',
    };
    vi.stubGlobal('URL', urlApi);
    api.uploadStoreCustomerProfileImage.mockReturnValue(of({ profileImageUrl }));

    try {
      page.onProfileImageSelected({
        currentTarget: { files: [image], value: image.name },
      } as unknown as Event);
      page.uploadCustomerProfileImage();

      expect(api.uploadStoreCustomerProfileImage).toHaveBeenCalledWith(
        'apple',
        image,
        'customer-token',
      );
      expect(page.customerSession?.profileImageUrl).toBe(profileImageUrl);
      expect(sessionStorage.getItem('finora.storeCustomer.apple.profileImageUrl')).toBe(profileImageUrl);
      expect(page.profileImageMessage).toBe('Your profile photo has been updated.');
      expect(page.customerProfileImageUrl).toBe('blob:profile-photo');
    } finally {
      page.ngOnDestroy();
      vi.unstubAllGlobals();
    }
  });

  it('shows the profile photo picker to a signed-in store customer', () => {
    routeState.snapshot.routeConfig.path = 'shop/:storeSlug/account/profile';
    page.storeSlug = 'apple';
    page.page = 'profile';
    sessionStorage.setItem(
      'finora.storeCustomer.apple.token',
      'e30.eyJleHAiOjk5OTk5OTk5OTl9.sig',
    );
    sessionStorage.setItem('finora.storeCustomer.apple.email', 'shopper@example.com');
    sessionStorage.setItem('finora.storeCustomer.apple.displayName', 'Shopper');
    api.getPublicStore.mockReturnValue(of({
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: [],
    }));

    fixture.detectChanges();

    const picker = fixture.nativeElement.querySelector(
      '.account-profile-photo-controls input[type="file"]',
    ) as HTMLInputElement | null;
    expect(picker).not.toBeNull();
    expect(picker?.accept).toBe('image/jpeg,image/png,image/webp');
    expect(fixture.nativeElement.querySelector('.account-profile')?.textContent).toContain('Shopper');
  });

  it('clears an expired customer session and prompts the shopper to sign in again', () => {
    routeState.snapshot.routeConfig.path = 'shop/:storeSlug/account/profile';
    page.storeSlug = 'apple';
    page.page = 'profile';
    sessionStorage.setItem(
      'finora.storeCustomer.apple.token',
      'e30.eyJleHAiOjk5OTk5OTk5OTl9.sig',
    );
    sessionStorage.setItem('finora.storeCustomer.apple.email', 'shopper@example.com');
    sessionStorage.setItem('finora.storeCustomer.apple.displayName', 'Shopper');
    api.getPublicStore.mockReturnValue(of({
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: [],
    }));
    api.getStoreCustomerLoyalty.mockReturnValue(throwError(() =>
      new HttpErrorResponse({ status: 401, statusText: 'Unauthorized' }),
    ));

    fixture.detectChanges();

    expect(page.customerSession).toBeNull();
    expect(sessionStorage.getItem('finora.storeCustomer.apple.token')).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Your store session has expired or is no longer valid.');
    expect(fixture.nativeElement.querySelector('.account-access-required')).not.toBeNull();
  });

  it('clears an already expired stored token before making account requests', () => {
    routeState.snapshot.routeConfig.path = 'shop/:storeSlug/account/profile';
    page.storeSlug = 'apple';
    page.page = 'profile';
    sessionStorage.setItem('finora.storeCustomer.apple.token', 'e30.eyJleHAiOjF9.sig');
    sessionStorage.setItem('finora.storeCustomer.apple.email', 'shopper@example.com');
    sessionStorage.setItem('finora.storeCustomer.apple.displayName', 'Shopper');
    api.getPublicStore.mockReturnValue(of({
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: [],
    }));

    fixture.detectChanges();

    expect(sessionStorage.getItem('finora.storeCustomer.apple.token')).toBeNull();
    expect(api.getStoreCustomerLoyalty).not.toHaveBeenCalled();
    expect(fixture.nativeElement.textContent).toContain('Your store session has expired or is no longer valid.');
  });

  it('rejects profile photo files outside the supported image formats', () => {
    const input = {
      files: [new File(['photo'], 'avatar.gif', { type: 'image/gif' })],
      value: 'avatar.gif',
    };

    page.onProfileImageSelected({ currentTarget: input } as unknown as Event);

    expect(page.selectedProfileImage).toBeNull();
    expect(page.profileImageMessage).toBe('Choose a JPEG, PNG, or WebP image.');
    expect(input.value).toBe('');
  });

  it('asks before clearing the entire shopping bag', async () => {
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.pointsToRedeem = 50;
    notifications.confirm.mockResolvedValueOnce(false);

    await page.clearCart();

    expect(page.cart.size).toBe(1);
    expect(page.pointsToRedeem).toBe(50);
    expect(notifications.confirm).toHaveBeenCalledWith(expect.objectContaining({
      title: 'Clear your bag?',
      confirmButtonVariant: 'danger',
    }));

    await page.clearCart();

    expect(page.cart.size).toBe(0);
    expect(page.pointsToRedeem).toBe(0);
  });

  it('hides customer account entry points when accounts are disabled for the store', () => {
    page.storeSlug = 'apple';
    page.page = 'account';
    page.loading = false;
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: [],
      customerAccountsEnabled: false,
    };
    api.getPublicStore.mockReturnValue(of(page.store));

    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.customer-account-button')).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Accounts are unavailable.');
    expect(fixture.nativeElement.textContent).toContain('guest checkout only');
  });

  it('loads a server-calculated tax quote before showing payment review', () => {
    page.storeSlug = 'apple';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.selectedDeliveryMethod = 'Standard delivery';
    page.customer.countryCode = 'ca';
    page.customer.region = 'ON';
    api.getCheckoutQuote.mockReturnValue(of({
      currencyCode: 'CAD',
      subtotal: 10,
      discountTotal: 0,
      shippingTotal: 0,
      taxTotal: 1.3,
      grandTotal: 11.3,
      deliveryMethod: 'Standard delivery',
      couponCode: null,
      taxComponents: [{ taxCodeId: 2001, code: 'HST-ON', taxType: 'HST', ratePercent: 13, amount: 1.3 }],
    }));

    page.continueToPayment(new NgForm([], []));

    expect(api.getCheckoutQuote).toHaveBeenCalledWith('apple', expect.objectContaining({
      countryCode: 'CA',
      region: 'ON',
      deliveryMethod: 'Standard delivery',
      lines: [{ productId: 1, quantity: 1, variantOptions: {} }],
    }));
    expect(page.checkoutQuote?.grandTotal).toBe(11.3);
    expect(page.checkoutStep).toBe(3);
  });

  it('uses the signed-in quote and applies the maximum redeemable points', () => {
    page.storeSlug = 'apple';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.selectedDeliveryMethod = 'Standard delivery';
    page.customerSession = {
      accessToken: 'customer-token',
      email: 'shopper@example.com',
      displayName: 'Shopper',
      phone: '',
    };
    api.getCheckoutQuote.mockImplementation((_slug: string, request: { pointsToRedeem?: number }) => of({
      currencyCode: 'CAD',
      subtotal: 10,
      discountTotal: 0,
      shippingTotal: 0,
      taxTotal: 0,
      grandTotal: 10 - (request.pointsToRedeem ?? 0) / 100,
      availablePoints: 80,
      pointsRedeemed: request.pointsToRedeem ?? 0,
      pointsRedemptionAmount: (request.pointsToRedeem ?? 0) / 100,
      pointsEarned: 10,
      maxRedeemablePoints: 50,
      deliveryMethod: 'Standard delivery',
      couponCode: null,
      taxComponents: [],
    }));

    page.refreshCheckoutQuote();
    expect(api.getCheckoutQuote).toHaveBeenLastCalledWith(
      'apple',
      expect.objectContaining({ pointsToRedeem: 0 }),
      'customer-token',
    );
    expect(page.checkoutQuote?.availablePoints).toBe(80);

    page.redeemMaximumLoyaltyPoints(page.checkoutQuote!.maxRedeemablePoints!);

    expect(page.pointsToRedeem).toBe(50);
    expect(api.getCheckoutQuote).toHaveBeenLastCalledWith(
      'apple',
      expect.objectContaining({ pointsToRedeem: 50 }),
      'customer-token',
    );
    expect(page.checkoutQuote?.pointsRedeemed).toBe(50);
  });

  it('requires a postal code before submitting an online payment', () => {
    page.checkoutStep = 3;
    page.selectedPaymentMethod = 'SslCommerz';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'BDT',
      cashOnDeliveryEnabled: false,
      sslCommerzEnabled: true,
      stripeEnabled: false,
      products: createProducts(1),
    };
    const form = new NgForm([], []);

    page.submitCheckout(form);

    expect(page.checkoutMessage).toContain('postal code is required');
  });

  it('rejects a payment method that is no longer enabled', () => {
    page.checkoutStep = 3;
    page.selectedPaymentMethod = 'Stripe';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    };

    page.submitCheckout(new NgForm([], []));

    expect(page.checkoutMessage).toContain('no longer available');
    expect(api.createPublicOrder).not.toHaveBeenCalled();
  });

  it('shows payment-start errors inline and keeps the checkout available for retry', () => {
    page.storeSlug = 'apple';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: false,
      sslCommerzEnabled: false,
      stripeEnabled: true,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.page = 'checkout';
    page.checkoutStep = 3;
    page.selectedPaymentMethod = 'Stripe';
    page.checkoutQuote = {
      currencyCode: 'CAD',
      subtotal: 10,
      discountTotal: 0,
      shippingTotal: 0,
      taxTotal: 0,
      grandTotal: 10,
      deliveryMethod: 'Standard delivery',
      couponCode: null,
      taxComponents: [],
    };
    api.createPublicOrder.mockReturnValue(throwError(() => new Error('Stripe unavailable')));

    page.submitCheckout(new NgForm([], []));

    expect(page.checkoutMessage).toContain('could not submit your order');
    expect(page.page).toBe('checkout');
    expect(page.submitting).toBe(false);
    expect(api.createPublicOrder).toHaveBeenCalledWith(
      'apple',
      expect.objectContaining({ expectedGrandTotal: 10 }),
    );
  });

  it('preserves the cart when a hosted payment is cancelled', () => {
    const order = createOrder('PaymentCancelled', 'Cancelled');
    routeState.snapshot.queryParamMap = convertToParamMap({ payment: 'Cancelled' });
    api.getPublicOrder.mockReturnValue(of(order));
    api.getPublicStore.mockReturnValue(of({
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: true,
      stripeEnabled: true,
      products: createProducts(1),
    }));
    sessionStorage.setItem('finora.storePendingPayment.apple', JSON.stringify({
      orderNumber: order.orderNumber,
      lines: [{ productId: 1, quantity: 1 }],
    }));
    page.storeSlug = 'apple';
    page.orderNumber = order.orderNumber;

    fixture.detectChanges();

    expect(page.cart.get('1:[]')?.quantity).toBe(1);
    page.returnToStore();
    expect(page.cart.get('1:[]')?.quantity).toBe(1);
    expect(sessionStorage.getItem('finora.storePendingPayment.apple')).toBeNull();
  });

  it('clears only the matching cart after a hosted payment is confirmed', () => {
    const order = createOrder('Paid', 'Fulfilled');
    routeState.snapshot.queryParamMap = convertToParamMap({ payment: 'Paid' });
    api.getPublicOrder.mockReturnValue(of(order));
    sessionStorage.setItem('finora.storePendingPayment.apple', JSON.stringify({
      orderNumber: order.orderNumber,
      lines: [{ productId: 1, quantity: 1 }],
    }));
    page.storeSlug = 'apple';
    page.orderNumber = order.orderNumber;

    fixture.detectChanges();

    expect(page.cart.size).toBe(0);
    expect(sessionStorage.getItem('finora.storePendingPayment.apple')).toBeNull();
  });

  it('resolves a valid product id for the product detail view', () => {
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'BDT',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: [{
        id: 12,
        categoryId: 3,
        categoryName: 'Consumables',
        sku: 'ITEM-12',
        name: 'Test product',
        description: 'A sample product description.',
        unitCode: 'EA',
        unitPrice: 25,
        currencyCode: 'BDT',
        imageUrl: '/api/v1/items/12/image/photo.jpg',
      }],
    };
    page.productId = '12';

    expect(page.selectedProduct?.name).toBe('Test product');
    page.productId = 'not-a-number';
    expect(page.selectedProduct).toBeNull();
  });

  it('offers Stripe when enabled and no other checkout method is active', () => {
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: false,
      sslCommerzEnabled: false,
      stripeEnabled: true,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.loading = false;

    page.beginCheckout();
    page.page = 'checkout';
    page.checkoutStep = 3;
    fixture.detectChanges();

    expect(page.selectedPaymentMethod).toBe('Stripe');
    expect(page.paymentMethodLabel('Stripe')).toBe('Stripe online payment');
    expect(fixture.nativeElement.querySelector('.place-order')?.textContent)
      .toContain('Continue to Stripe');
  });

  it('offers SSLCOMMERZ and Stripe together and labels each hosted checkout action', () => {
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: false,
      sslCommerzEnabled: true,
      stripeEnabled: true,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.loading = false;
    page.beginCheckout();
    page.page = 'checkout';
    page.checkoutStep = 3;
    fixture.detectChanges();

    const options = [...fixture.nativeElement.querySelectorAll('.payment-option')]
      .map(option => option.textContent);
    expect(options.some(label => label?.includes('Pay online securely'))).toBe(true);
    expect(options.some(label => label?.includes('Pay online with Stripe'))).toBe(true);
    expect(fixture.nativeElement.querySelector('.place-order')?.textContent)
      .toContain('Continue to secure payment');
  });

  it('shows cart items in the drawer and routes checkout to its own page', () => {
    page.page = 'cart';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'BDT',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: true,
      stripeEnabled: true,
      products: createProducts(1),
    };
    page.loading = false;
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });
    page.selectedPaymentMethod = 'Stripe';
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.cart-drawer')?.textContent).toContain('Item 01');
    expect(fixture.nativeElement.querySelector('.cart-drawer')?.textContent).toContain('Subtotal');
    expect(fixture.nativeElement.querySelector('.store-cart-page')).toBeNull();

    page.beginCheckout();
    expect(page.selectedPaymentMethod).toBe('Stripe');
    expect(page.cartDrawerOpen).toBe(false);
    expect(TestBed.inject(Router).navigate).toHaveBeenCalledWith(['/checkout']);
  });

  it('shows an empty state inside the cart drawer', () => {
    page.page = 'cart';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'BDT',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: true,
      stripeEnabled: true,
      products: createProducts(1),
    };
    page.loading = false;
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.cart-drawer-empty')?.textContent)
      .toContain('Your bag is taking a breather.');
  });

  it('clears the bag from the drawer after confirmation and keeps the empty drawer open', async () => {
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 2, variantOptions: {} });
    page.cartDrawerOpen = true;
    page.loading = false;
    fixture.detectChanges();

    await page.clearCartFromDrawer();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(page.cart.size).toBe(0);
    expect(page.cartDrawerOpen).toBe(true);
    expect(page.cartLines).toHaveLength(0);
  });

  it('updates the drawer when clear confirmation completes outside Angular', async () => {
    page.storeSlug = 'apple';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    };
    api.getPublicStore.mockReturnValue(of(page.store));
    page.cart.set('1:[]', { productId: 1, quantity: 2, variantOptions: {} });
    page.cartDrawerOpen = true;
    page.loading = false;
    fixture.detectChanges();
    fixture.autoDetectChanges();

    notifications.confirm.mockImplementation(() => new Promise(resolve => {
      TestBed.inject(NgZone).runOutsideAngular(() => {
        setTimeout(() => resolve(true), 0);
      });
    }));

    await page.clearCartFromDrawer();
    await fixture.whenStable();

    expect(page.cart.size).toBe(0);
    expect(fixture.nativeElement.querySelector('.cart-drawer-empty')).not.toBeNull();
  });

  it('renders checkout in the page instead of a modal', () => {
    page.page = 'checkout';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    };
    page.cart.set('1:[]', { productId: 1, quantity: 2, variantOptions: {} });
    page.loading = false;
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.store-checkout-main')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.checkout-page-panel')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.checkout-order-sidebar')?.textContent)
      .toContain('Item 01');
    expect(fixture.nativeElement.querySelector('.checkout-backdrop')).toBeNull();
  });

  it('loads customer orders page by page and keeps each order collapsed by default', () => {
    routeState.snapshot.routeConfig.path = 'shop/:storeSlug/account/orders';
    page.storeSlug = 'apple';
    page.page = 'orders';
    sessionStorage.setItem(
      'finora.storeCustomer.apple.token',
      'e30.eyJleHAiOjk5OTk5OTk5OTl9.sig',
    );
    sessionStorage.setItem('finora.storeCustomer.apple.email', 'shopper@example.test');
    sessionStorage.setItem('finora.storeCustomer.apple.displayName', 'Shopper');
    api.getPublicStore.mockReturnValue(of({
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(1),
    }));
    const order = {
      orderNumber: 'ORD-1001',
      status: 'Confirmed',
      paymentMethod: 'CashOnDelivery',
      paymentStatus: 'Due',
      currencyCode: 'CAD',
      grandTotal: 10,
      createdAt: '2026-01-01T00:00:00Z',
      lines: [{
        productId: 1,
        sku: 'ITEM-1',
        name: 'Item 01',
        quantity: 1,
        unitPrice: 10,
        total: 10,
      }],
      discountTotal: 0,
      shippingTotal: 0,
      deliveryMethod: 'Standard delivery',
      couponCode: null,
    };
    api.getStoreCustomerOrders.mockReturnValue(of({
      items: [order],
      page: 1,
      pageSize: 25,
      totalCount: 51,
      totalPages: 3,
    }));

    fixture.detectChanges();

    expect(api.getStoreCustomerOrders).toHaveBeenCalledWith(
      'apple', 'e30.eyJleHAiOjk5OTk5OTk5OTl9.sig', 1, 25,
    );
    expect(page.customerOrdersTotalCount).toBe(51);
    expect(fixture.nativeElement.querySelector('.account-order')?.tagName).toBe('DETAILS');
    expect(fixture.nativeElement.querySelector('.account-order')?.open).toBe(false);
    expect(fixture.nativeElement.querySelector('.account-orders-pagination')?.textContent)
      .toContain('Page 1 of 3');

    api.getStoreCustomerOrders.mockReturnValue(of({
      items: [{ ...order, orderNumber: 'ORD-1026' }],
      page: 2,
      pageSize: 25,
      totalCount: 51,
      totalPages: 3,
    }));
    fixture.nativeElement.querySelector('.account-orders-pagination button:last-child').click();
    fixture.detectChanges();

    expect(api.getStoreCustomerOrders).toHaveBeenLastCalledWith(
      'apple', 'e30.eyJleHAiOjk5OTk5OTk5OTl9.sig', 2, 25,
    );
    expect(page.customerOrdersPage).toBe(2);
    expect(fixture.nativeElement.querySelector('.account-order')?.textContent).toContain('ORD-1026');
  });

  it('initializes delivery and payment defaults when checkout is opened directly', () => {
    routeState.snapshot.routeConfig.path = 'shop/:storeSlug/checkout';
    page.storeSlug = 'apple';
    page.page = 'checkout';
    TestBed.inject(CommerceCartService).forStore('apple').set('1:[]', {
      productId: 1,
      quantity: 1,
      variantOptions: {},
    });
    api.getPublicStore.mockReturnValue(of({
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      homeCountryCode: 'CA',
      cashOnDeliveryEnabled: false,
      sslCommerzEnabled: true,
      stripeEnabled: true,
      deliveryMethods: [{ name: 'Express', charge: 5 }],
      products: createProducts(1),
    }));

    fixture.detectChanges();

    expect(page.checkoutStep).toBe(2);
    expect(page.selectedDeliveryMethod).toBe('Express');
    expect(page.selectedPaymentMethod).toBe('SslCommerz');
    expect(page.customer.countryCode).toBe('CA');
  });

  it('returns to the store when the last item is removed during checkout', () => {
    page.page = 'checkout';
    page.storeSlug = 'apple';
    page.cart.set('1:[]', { productId: 1, quantity: 1, variantOptions: {} });

    page.removeFromCart({
      key: '1:[]',
      product: createProducts(1)[0],
      quantity: 1,
      variantOptions: {},
    });

    expect(page.cart.size).toBe(0);
    expect(TestBed.inject(Router).navigate).toHaveBeenCalledWith(['/']);
  });

  it('filters products by category and searches product descriptions', () => {
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'BDT',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: [
        {
          id: 12,
          categoryId: 3,
          categoryName: 'Consumables',
          sku: 'COFFEE-250G',
          name: 'Ground Coffee',
          description: 'Ground beans for espresso.',
          unitCode: 'EA',
          unitPrice: 25,
          currencyCode: 'BDT',
          imageUrl: null,
        },
        {
          id: 13,
          categoryId: 4,
          categoryName: 'Office Supplies',
          sku: 'PAPER-A4',
          name: 'Copy Paper',
          description: 'Sheets for office printers.',
          unitCode: 'EA',
          unitPrice: 10,
          currencyCode: 'BDT',
          imageUrl: null,
        },
      ],
    };
    page.selectedCategoryId = 3;
    page.search = 'espresso';

    expect(page.filteredProducts.map(product => product.id)).toEqual([12]);

    page.search = 'printers';
    expect(page.filteredProducts).toEqual([]);
  });

  it('ranks popular products by orders and reveals the rest of the home catalog in batches', () => {
    const products = createProducts(16);
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products,
    };

    expect(page.featuredProducts.map(product => product.id)).toEqual([1, 2, 3, 4]);
    expect(page.popularProducts.map(product => product.id)).toEqual([16, 15, 14, 13]);
    expect(page.hasPopularityData).toBe(true);
    expect(page.visibleHomeProducts.map(product => product.id)).toEqual([5, 6, 7]);

    page.loadNextHomeProducts();
    expect(page.visibleHomeProducts.map(product => product.id)).toEqual([5, 6, 7, 8, 9, 10, 11]);
    page.loadNextHomeProducts();
    expect(page.visibleHomeProducts).toHaveLength(8);

    page.store.products = products.map(product => ({ ...product, popularity: 0 }));
    expect(page.hasPopularityData).toBe(false);
    expect(page.popularProducts.map(product => product.id)).toEqual([5, 6, 7, 8]);
  });

  it('loads collection products in batches and resets paging when filters change', () => {
    page.page = 'collection';
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
      stripeEnabled: false,
      products: createProducts(16),
    };

    expect(page.visibleCollectionProducts).toHaveLength(8);
    page.loadNextCollectionProducts();
    expect(page.visibleCollectionProducts).toHaveLength(16);

    page.search = 'Item 01';
    page.resetCollectionPaging();
    expect(page.visibleCollectionProducts.map(product => product.id)).toEqual([1]);

    page.clearCatalogFilters();
    expect(page.visibleCollectionProducts).toHaveLength(8);
    page.selectCategory(2);
    expect(page.visibleCollectionProducts.map(product => product.id)).toEqual([2, 4, 6, 8, 10, 12, 14, 16]);
  });

  it('uses the storefront theme class for success toasts', () => {
    const toast = TestBed.inject(HotToastService);
    const product = {
      id: 12,
      categoryId: 3,
      categoryName: 'Consumables',
      sku: 'ITEM-12',
      name: 'Test product',
      description: null,
      unitCode: 'EA',
      unitPrice: 25,
      currencyCode: 'BDT',
      imageUrl: null,
    };

    page.addToCart(product);

    expect(toast.success).toHaveBeenCalledWith('Test product added to bag.', {
      className: 'store-toast store-toast-success',
    });
    expect(page.cartDrawerOpen).toBe(false);
  });

  it('shows the in-bag quantity and adjusts it from product controls', () => {
    const product = createProducts(1)[0];
    expect(page.cartQuantityForProduct(product)).toBe(0);
    page.addToCart(product);
    expect(page.cartQuantityForProduct(product)).toBe(1);

    page.adjustCartQuantity(product, 1);
    expect(page.cartQuantityForProduct(product)).toBe(2);
    page.adjustCartQuantity(product, -1);
    expect(page.cartQuantityForProduct(product)).toBe(1);
    expect(page.cartCount).toBe(1);

    page.adjustCartQuantity(product, -1);
    expect(page.cartQuantityForProduct(product)).toBe(0);
  });

  it('keeps each store cart when navigating between storefront pages', () => {
    const carts = TestBed.inject(CommerceCartService);
    const collectionCart = carts.forStore('apple');
    collectionCart.set('12:[]', { productId: 12, quantity: 2, variantOptions: {} });

    expect(carts.forStore('apple')).toBe(collectionCart);
    expect(carts.forStore('apple').get('12:[]')?.quantity).toBe(2);
    expect(carts.forStore('another-store').size).toBe(0);
  });

  it('builds standalone and store-scoped account page links', () => {
    page.storeSlug = 'apple';
    expect(page.accountRoute).toEqual(['/account']);
    expect(page.profileRoute).toEqual(['/account', 'profile']);
    expect(page.ordersRoute).toEqual(['/account', 'orders']);

    routeState.snapshot.routeConfig.path = 'shop/:storeSlug/account';
    expect(page.accountRoute).toEqual(['/shop', 'apple', 'account']);
    expect(page.profileRoute).toEqual(['/shop', 'apple', 'account', 'profile']);
    expect(page.ordersRoute).toEqual(['/shop', 'apple', 'account', 'orders']);
  });
});
