import { provideHttpClient } from '@angular/common/http';
import { FormControl, NgForm, Validators } from '@angular/forms';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { HotToastService } from '@ngxpert/hot-toast';
import { CommerceApiService } from './commerce-api.service';
import { CommerceCartService } from './commerce-cart.service';
import { CommerceStorefront } from './commerce-storefront';

describe('CommerceStorefront checkout', () => {
  let page: CommerceStorefront;
  const routeState = {
    snapshot: {
      queryParamMap: convertToParamMap({}),
      routeConfig: { path: '' as string | undefined },
    },
  };

  beforeEach(() => {
    routeState.snapshot.routeConfig.path = '';
    TestBed.configureTestingModule({
      imports: [CommerceStorefront],
      providers: [
        provideHttpClient(),
        { provide: CommerceApiService, useValue: {} },
        { provide: HotToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        {
          provide: ActivatedRoute,
          useValue: routeState,
        },
        { provide: Router, useValue: { navigate: vi.fn() } },
      ],
    });

    page = TestBed.createComponent(CommerceStorefront).componentInstance;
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

  it('requires a postal code before submitting an online payment', () => {
    page.checkoutStep = 3;
    page.selectedPaymentMethod = 'SslCommerz';
    const form = new NgForm([], []);

    page.submitCheckout(form);

    expect(page.checkoutMessage).toContain('postal code is required');
  });

  it('resolves a valid product id for the product detail view', () => {
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'BDT',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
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

  it('filters products by category and searches product descriptions', () => {
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'BDT',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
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
  });

  it('keeps each store cart when navigating between storefront pages', () => {
    const carts = TestBed.inject(CommerceCartService);
    const collectionCart = carts.forStore('apple');
    collectionCart.set(12, 2);

    expect(carts.forStore('apple')).toBe(collectionCart);
    expect(carts.forStore('apple').get(12)).toBe(2);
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
