import { ChangeDetectorRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { AuthService } from '../../../../core/auth.service';
import { CompanyService } from '../../../settings/company/company.service';
import { Company } from '../../../settings/company/company.model';
import { FormValidationService } from '../../../../shared/services/form-validation.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { BankReconciliationService } from '../bank-reconciliation.service';
import { BankReconciliationPageComponent } from './bank-reconciliation.page';

describe('BankReconciliationPageComponent validation', () => {
  function createPage(serviceOverrides: Partial<BankReconciliationService> = {}) {
    TestBed.configureTestingModule({
      providers: [
        FormValidationService,
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const service = {
      createAccount: vi.fn(() => of({})),
      updateAccount: vi.fn(() => of({})),
      allocate: vi.fn(() => of(undefined)),
      createAdjustment: vi.fn(() => of(undefined)),
      ...serviceOverrides,
    } as unknown as BankReconciliationService;
    const page = TestBed.runInInjectionContext(
      () =>
        new BankReconciliationPageComponent(
          service,
          {} as CompanyService,
          {} as AuthService,
          {} as never,
          {} as never,
          { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
        ),
    );
    return { page, service, validation: TestBed.inject(FormValidationService) };
  }

  it('shows field errors and skips creating an incomplete bank account', () => {
    const { page, service, validation } = createPage();
    page.company = { functionalCurrencyCode: 'USD' } as Company;

    page.saveAccount();

    expect(service.createAccount).not.toHaveBeenCalled();
    expect(validation.messagesFor('name')).toEqual(['Enter an account name.']);
    expect(validation.messagesFor('bankName')).toEqual(['Enter a bank name.']);
    expect(validation.messagesFor('lastFour')).toEqual(['Enter exactly four letters or digits.']);
    expect(validation.messagesFor('chartAccount')).toEqual(['Select a ledger asset account.']);
  });

  it('prefills and saves edits to the selected bank account', () => {
    const updatedAccount = {
      id: 7,
      name: 'Payroll',
      bankName: 'Second Bank',
      accountNumberLastFour: 'XY34',
      currencyCode: 'USD',
      chartOfAccountId: 92,
      chartOfAccountCode: '1010',
      chartOfAccountName: 'Operating cash',
      isActive: true,
    };
    const { page, service } = createPage({
      updateAccount: vi.fn(() => of(updatedAccount)),
    });
    page.company = { functionalCurrencyCode: 'USD' } as Company;
    page.accounts = [{
      ...updatedAccount,
      name: 'Operating',
      bankName: 'First Bank',
      accountNumberLastFour: 'AB12',
    }];
    page.selectedAccountId = 7;

    page.openEditAccountForm();

    expect(page.name).toBe('Operating');
    expect(page.bankName).toBe('First Bank');
    expect(page.accountNumberLastFour).toBe('AB12');
    expect(page.chartOfAccountId).toBe(92);
    page.name = 'Payroll';
    page.bankName = 'Second Bank';
    page.accountNumberLastFour = 'XY34';
    page.saveAccount();

    expect(service.updateAccount).toHaveBeenCalledWith(7, {
      name: 'Payroll',
      bankName: 'Second Bank',
      accountNumberLastFour: 'XY34',
      currencyCode: 'USD',
      chartOfAccountId: 92,
    });
    expect(page.accounts[0]).toEqual(updatedAccount);
    expect(page.showAccountForm).toBe(false);
  });

  it('moves between reconciliation tabs with arrow keys and focuses the selected tab', () => {
    const { page } = createPage();
    const tabs = [{ focus: vi.fn() }, { focus: vi.fn() }, { focus: vi.fn() }];
    const event = {
      key: 'ArrowRight',
      preventDefault: vi.fn(),
      currentTarget: { parentElement: { querySelectorAll: () => ({ item: (index: number) => tabs[index] }) } },
    } as unknown as KeyboardEvent;

    page.onSectionTabKeydown(event, 'account');

    expect(page.activeSection).toBe('import');
    expect(event.preventDefault).toHaveBeenCalledOnce();
    expect(tabs[1].focus).toHaveBeenCalledOnce();
  });

  it('shows an inline allocation error when the amount exceeds available balances', () => {
    const { page, service, validation } = createPage();
    page.selectedAccountId = 4;
    page.allocationAmounts[31] = 51;

    page.matchTransaction(
      { id: 8, remainingAmount: 50 } as never,
      { journalLineId: 31, amount: 75 } as never,
    );

    expect(service.allocate).not.toHaveBeenCalled();
    expect(validation.messagesFor('matchAmount-31')).toEqual([
      'Allocation cannot exceed the remaining statement or ledger amount.',
    ]);
  });

  it('shows inline errors for missing adjustment account and invalid posting date', () => {
    const { page, service, validation } = createPage();
    page.selectedAccountId = 4;
    page.adjustmentAccountId = null;
    page.adjustmentEntryDate = 'not-a-date';

    page.recordAdjustment({ id: 8 } as never);

    expect(service.createAdjustment).not.toHaveBeenCalled();
    expect(validation.messagesFor('offsetAccount')).toEqual(['Select an offset account.']);
    expect(validation.messagesFor('adjustmentDate')).toEqual(['Enter a valid posting date.']);
  });
});
