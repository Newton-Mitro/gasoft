import { TestBed } from '@angular/core/testing';
import { NEVER } from 'rxjs';
import { NotificationService } from '../../../../shared/services/notification.service';
import { PurchaseBillsPageComponent } from './purchase-bills.page';

describe('PurchaseBillsPageComponent', () => {
  it('allows the server to generate a bill number when the field is blank', () => {
    TestBed.configureTestingModule({
      providers: [
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const create = vi.fn(() => NEVER);
    const component = TestBed.runInInjectionContext(
      () => new PurchaseBillsPageComponent(
        {} as never,
        { navigateByUrl: vi.fn() } as never,
        { create } as never,
        {} as never,
        {} as never,
        { markForCheck: vi.fn() } as never,
      ),
    );
    component.view = 'create';
    component.form = {
      partyId: 80,
      billNumber: '',
      billDate: '2026-06-15',
      dueDate: '2026-07-15',
      currencyCode: 'USD',
      exchangeRate: 1,
    };
    component.documentLines = [{
      accountId: 83,
      taxCodeId: null,
      taxCodeIds: [],
      description: 'Office supplies',
      quantity: 2,
      unitPrice: 15,
    }];

    component.submit();

    expect(create).toHaveBeenCalledWith(expect.objectContaining({ billNumber: '' }));
  });
});
