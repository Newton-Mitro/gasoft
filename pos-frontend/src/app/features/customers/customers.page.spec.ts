import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { PosApiService, PosCustomer } from '../../core/pos-api.service';
import { PosNotificationService } from '../../core/pos-notification.service';
import { CustomersPage } from './customers.page';

describe('CustomersPage', () => {
  let fixture: ComponentFixture<CustomersPage>;
  let loadCustomersPage: ReturnType<typeof vi.fn>;
  let createCustomer: ReturnType<typeof vi.fn>;
  let success: ReturnType<typeof vi.fn>;

  const customer: PosCustomer = {
    id: 8,
    partyNo: 'CUS-8',
    displayName: 'Rina Ahmed',
    isCustomer: true,
    email: 'rina@example.test',
    phone: '+880123456789',
  };

  beforeEach(() => {
    loadCustomersPage = vi.fn(() => of({
      items: [customer],
      page: 1,
      pageSize: 25,
      totalCount: 1,
      totalPages: 1,
    }));
    createCustomer = vi.fn(() => of(customer));
    success = vi.fn();

    TestBed.configureTestingModule({
      imports: [CustomersPage],
      providers: [
        { provide: PosApiService, useValue: { loadCustomersPage, createCustomer } },
        { provide: PosNotificationService, useValue: { success } },
        provideRouter([]),
      ],
    });

    fixture = TestBed.createComponent(CustomersPage);
    fixture.detectChanges();
  });

  it('loads one server-paginated page and shows generated customer numbers', () => {
    expect(loadCustomersPage).toHaveBeenCalledWith(1, 25, '');
    expect(fixture.nativeElement.textContent).toContain('CUS-8');
    expect(fixture.nativeElement.textContent).toContain('rina@example.test');
  });

  it('searches on the server and creates records without a manually supplied number', () => {
    const page = fixture.componentInstance;
    page.search = 'Rina';
    page.searchCustomers();
    expect(loadCustomersPage).toHaveBeenLastCalledWith(1, 25, 'Rina');

    page.customerName = '  New Customer  ';
    page.email = '';
    page.phone = '+880123';
    page.createCustomer();

    expect(createCustomer).toHaveBeenCalledWith({
      partyNo: null,
      displayName: 'New Customer',
      email: null,
      phone: '+880123',
    });
    expect(success).toHaveBeenCalledWith('Customer CUS-8 created.');
    expect(loadCustomersPage).toHaveBeenLastCalledWith(1, 25, 'Rina');
  });
});
