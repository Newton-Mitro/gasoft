import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { ApiService } from '../../../core/api.service';
import { AuthService } from '../../../core/auth.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { OptionDataService } from '../../../shared/data/option-data.service';
import { RecordFormComponent } from '../../../shared/components/record-form/record-form.component';
import { PosRegisterSettingsPageComponent } from './pos-register-settings.page';

describe('PosRegisterSettingsPageComponent', () => {
  const settings = {
    warehouseId: 1,
    journalId: 2,
    accountingPeriodId: 3,
    revenueAccountId: 4,
    receivableAccountId: 5,
    settlementAccountId: 5,
    cardSettlementAccountId: 5,
    bankTransferSettlementAccountId: 5,
    mobileWalletSettlementAccountId: 5,
    otherSettlementAccountId: 5,
    taxCodeId: null,
    taxAccountId: null,
    inventoryAccountId: 5,
    costOfGoodsSoldAccountId: 6,
    loyaltyLiabilityAccountId: 7,
    loyaltyExpenseAccountId: 6,
  };
  const period = {
    label: 'Open period',
    value: 3,
    startsOn: '1900-01-01',
    endsOn: '2999-12-31',
    status: 'Open',
  };
  const warehouse = { label: 'WH1 · Main warehouse', value: 1 };
  const journal = { label: 'SLS · Sales journal', value: 2 };
  const revenueAccount = { label: '4000 · Sales', value: 4 };
  const assetAccount = { label: '1000 · Cash', value: 5 };
  const expenseAccount = { label: '5000 · COGS', value: 6 };
  const liabilityAccount = { label: '2200 · Tax payable', value: 7 };
  const taxCode = { label: 'VAT · VAT', value: 8 };

  const api = {
    get: vi.fn(() => of(settings)),
    put: vi.fn((_path: string, payload: typeof settings) => of(payload)),
  };
  const optionData = {
    getOptions: vi.fn((source: string) => of(
      source === 'warehouses' ? [warehouse] :
        source === 'journals' ? [journal] : [taxCode],
    )),
    getAccountingPeriodOptions: vi.fn(() => of([period])),
    getAccountOptionsByType: vi.fn((type: string) => of(
      type === 'Revenue' ? [revenueAccount] :
        type === 'Asset' ? [assetAccount] :
          type === 'Liability' ? [liabilityAccount] : [expenseAccount],
    )),
  };
  const notifications = { success: vi.fn(), error: vi.fn() };
  let fixture: ComponentFixture<PosRegisterSettingsPageComponent>;

  beforeEach(() => {
    api.get.mockClear();
    api.put.mockClear();
    notifications.success.mockClear();
    notifications.error.mockClear();
    TestBed.configureTestingModule({
      imports: [PosRegisterSettingsPageComponent],
      providers: [
        { provide: ApiService, useValue: api },
        { provide: AuthService, useValue: { companyId: signal(1), isAdministrator: () => true } },
        { provide: OptionDataService, useValue: optionData },
        { provide: NotificationService, useValue: notifications },
      ],
    });
    fixture = TestBed.createComponent(PosRegisterSettingsPageComponent);
    fixture.detectChanges();
  });

  it('requires a liability account when tax is selected and saves complete settings', () => {
    const page = fixture.componentInstance;
    expect(page.setupComplete).toBe(true);

    page.setFormValue('taxCodeId', taxCode.value);
    expect(page.setupComplete).toBe(false);
    page.setFormValue('taxAccountId', liabilityAccount.value);
    expect(page.setupComplete).toBe(true);

    page.saveSettings();

    expect(api.put).toHaveBeenCalledWith('pos/settings', {
      ...settings,
      taxCodeId: taxCode.value,
      taxAccountId: liabilityAccount.value,
    });
    expect(notifications.success).toHaveBeenCalledWith('POS register settings saved.');
  });

  it('does not save when the selected accounting period does not include today', () => {
    const page = fixture.componentInstance;
    page.periods = [{ ...period, startsOn: '1900-01-01', endsOn: '1901-01-01' }];

    expect(page.setupComplete).toBe(false);
    page.saveSettings();
    expect(api.put).not.toHaveBeenCalled();
  });

  it('discards unsaved edits when cancelled', () => {
    const page = fixture.componentInstance;
    page.setFormValue('warehouseId', 99);
    page.cancelSettings();

    expect(page.settings.warehouseId).toBe(settings.warehouseId);
  });

  it('lets an administrator clear an optional tax code and its account', () => {
    const page = fixture.componentInstance;
    const recordForm = fixture.debugElement.query(By.directive(RecordFormComponent)).componentInstance as RecordFormComponent;
    recordForm.updateField('taxCodeId', taxCode.value);
    fixture.detectChanges();
    recordForm.updateField('taxAccountId', liabilityAccount.value);
    fixture.detectChanges();

    const selects = fixture.nativeElement.querySelectorAll('app-record-form select') as NodeListOf<HTMLSelectElement>;
    const taxSelect = Array.from(selects).find(select =>
      Array.from(select.options).some(option => option.textContent?.trim() === 'No tax'),
    );
    expect(taxSelect).toBeDefined();
    if (!taxSelect) return;
    const noTaxOption = Array.from(taxSelect.options).find(option => option.textContent?.trim() === 'No tax');
    expect(noTaxOption).toBeDefined();
    if (!noTaxOption) return;
    expect(noTaxOption.disabled).toBe(false);
    taxSelect.value = noTaxOption.value;
    taxSelect.dispatchEvent(new Event('change', { bubbles: true }));
    fixture.detectChanges();

    expect(page.settings.taxCodeId).toBeNull();
    expect(page.settings.taxAccountId).toBeNull();
  });

  it('disables saving until the register configuration is complete', () => {
    const recordForm = fixture.debugElement.query(By.directive(RecordFormComponent)).componentInstance as RecordFormComponent;
    const saveButton = (): HTMLButtonElement => fixture.nativeElement.querySelector('app-record-form button.primary');
    expect(saveButton().disabled).toBe(false);

    recordForm.updateField('warehouseId', null);
    fixture.detectChanges();
    expect(saveButton().disabled).toBe(true);

    recordForm.updateField('warehouseId', warehouse.value);
    fixture.detectChanges();
    expect(fixture.componentInstance.setupComplete).toBe(true);
    expect(saveButton().disabled).toBe(false);
  });
});
