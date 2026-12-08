import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { LicenseAdminService, PagedResult, PlatformLicensePayment } from '../../core/license-admin.service';
import { LicensePaymentsComponent } from './license-payments.component';

describe('LicensePaymentsComponent', () => {
  let fixture: ComponentFixture<LicensePaymentsComponent>;
  let service: Pick<LicenseAdminService, 'getPaymentsPage'>;
  const payment: PlatformLicensePayment = {
    id: 21,
    tenantId: 7,
    tenantName: 'Northwind',
    tenantSlug: 'northwind',
    userId: 34,
    transactionId: 'LIC-NORTHWIND-21',
    planCode: 'STARTER',
    planName: 'Starter',
    billingTerm: 'Annual',
    amount: 2500,
    currencyCode: 'BDT',
    status: 'Completed',
    gatewayTransactionId: 'GW-21',
    validationId: 'VAL-21',
    createdAt: '2026-01-03T00:00:00Z',
    updatedAt: '2026-01-03T00:01:00Z',
  };

  beforeEach(() => {
    service = {
      getPaymentsPage: vi.fn(() => of({
        items: [payment],
        page: 1,
        pageSize: 25,
        totalCount: 1,
        totalPages: 1,
      } satisfies PagedResult<PlatformLicensePayment>)),
    };
    TestBed.configureTestingModule({
      imports: [LicensePaymentsComponent],
      providers: [provideRouter([]), { provide: LicenseAdminService, useValue: service }],
    });
    fixture = TestBed.createComponent(LicensePaymentsComponent);
    fixture.detectChanges();
  });

  it('renders payment details, provider references, and the empty-state-free pagination range', () => {
    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('License payments');
    expect(text).toContain('Northwind');
    expect(text).toContain('LIC-NORTHWIND-21');
    expect(text).toContain('GW-21');
    expect(text).toContain('VAL-21');
    expect(text).toContain('BDT 2,500.00');
    expect(text).toContain('Completed');
    expect(text).toContain('Showing 1–1 of 1');
  });

  it('requests payment records with the selected status and page', () => {
    fixture.componentInstance.onStatusChanged('Failed');
    fixture.componentInstance.onPageSizeChanged('10');

    expect(service.getPaymentsPage).toHaveBeenLastCalledWith(1, 10, '', 'Failed');
  });
});
