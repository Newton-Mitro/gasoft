import { provideHttpClient } from '@angular/common/http';
import { FormControl, NgForm, Validators } from '@angular/forms';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { HotToastService } from '@ngxpert/hot-toast';
import { CommerceApiService } from './commerce-api.service';
import { CommerceStorefront } from './commerce-storefront';

describe('CommerceStorefront checkout', () => {
  let page: CommerceStorefront;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [CommerceStorefront],
      providers: [
        provideHttpClient(),
        { provide: CommerceApiService, useValue: {} },
        { provide: HotToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap: convertToParamMap({}) } },
        },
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
});
