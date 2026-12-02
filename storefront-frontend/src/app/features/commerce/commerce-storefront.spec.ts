import { provideHttpClient } from '@angular/common/http';
import { FormControl, NgForm, Validators } from '@angular/forms';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { HotToastService } from '@ngxpert/hot-toast';
import { CommerceApiService, StoreProduct } from './commerce-api.service';
import { CommerceCartService } from './commerce-cart.service';
import { CommerceStorefront } from './commerce-storefront';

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

  it('ranks popular products by orders and reveals the rest of the home catalog in batches', () => {
    const products = createProducts(16);
    page.store = {
      storeSlug: 'apple',
      storeName: 'Apple Store',
      currencyCode: 'CAD',
      cashOnDeliveryEnabled: true,
      sslCommerzEnabled: false,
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
