import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { NotificationService } from '../../../../shared/services/notification.service';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { Party } from '../party.model';
import { PartyService } from '../party.service';
import { PartiesPageComponent } from './parties.page';

describe('PartiesPageComponent', () => {
  let fixture: ComponentFixture<PartiesPageComponent>;
  let routeData: BehaviorSubject<Record<string, unknown>>;
  const party: Party = {
    id: 7,
    partyNo: 'C-007',
    displayName: 'Northwind Traders',
    isCustomer: true,
    isSupplier: false,
    email: 'accounts@northwind.example',
    phone: '+880123456789',
    defaultCurrencyCode: 'BDT',
    loyaltyPoints: 1250,
  };

  beforeEach(() => {
    routeData = new BehaviorSubject<Record<string, unknown>>({ page: 'parties', partyType: 'customer' });
    TestBed.configureTestingModule({
      imports: [PartiesPageComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { data: routeData.asObservable(), paramMap: of(convertToParamMap({})) },
        },
        {
          provide: PartyService,
          useValue: {
            getPage: vi.fn(() => of({
              items: [party],
              page: 1,
              pageSize: 25,
              totalCount: 1,
              totalPages: 1,
            })),
          },
        },
        { provide: OptionDataService, useValue: { getOptions: vi.fn(() => of([])) } },
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    fixture = TestBed.createComponent(PartiesPageComponent);
    fixture.detectChanges();
  });

  it('shows a compact customer table with grouped, actionable contact details', () => {
    const headers = Array.from(fixture.nativeElement.querySelectorAll('th') as NodeListOf<HTMLElement>)
      .map(header => header.textContent?.trim());
    const element = fixture.nativeElement as HTMLElement;

    expect(headers).toEqual([
      'Party number', 'Customer', 'Contact details', 'Default currency', 'Loyalty points', 'Actions',
    ]);
    expect(element.querySelector('th')?.textContent).not.toContain('Supplier');
    expect(element.querySelector('.party-name-cell')?.textContent).toContain('Northwind Traders');
    expect(element.querySelector('.party-avatar')?.textContent).toContain('N');
    expect(element.querySelector('.party-contact a[href="mailto:accounts@northwind.example"]')).not.toBeNull();
    expect(element.querySelector('.party-contact a[href="tel:+880123456789"]')).not.toBeNull();
    expect(element.textContent).toContain('1,250');
  });

  it('shows a single type badge on the combined parties directory', () => {
    routeData.next({ page: 'parties' });
    fixture.detectChanges();

    const element = fixture.nativeElement as HTMLElement;
    const headers = Array.from(element.querySelectorAll('th') as NodeListOf<HTMLElement>)
      .map(header => header.textContent?.trim());

    expect(headers).toContain('Type');
    expect(headers).not.toContain('Customer');
    expect(headers).not.toContain('Supplier');
    expect(element.querySelector('.party-type-badge')?.textContent).toContain('Customer');
  });

  it('omits customer-only loyalty points from supplier rows', () => {
    routeData.next({ page: 'parties', partyType: 'supplier' });
    fixture.detectChanges();

    const headers = Array.from(fixture.nativeElement.querySelectorAll('th') as NodeListOf<HTMLElement>)
      .map(header => header.textContent?.trim());

    expect(headers).toEqual(['Party number', 'Supplier', 'Contact details', 'Default currency', 'Actions']);
  });
});
