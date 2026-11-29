import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { NotificationService } from '../../../../shared/services/notification.service';
import { NotificationInboxService } from '../../../../layout/shell/notification-inbox.service';
import { JournalEntry } from '../journal-entry.model';
import { JournalEntriesPageComponent } from './journal-entries.page';

describe('JournalEntriesPageComponent show view', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        {
          provide: NotificationService,
          useValue: { success: vi.fn(), error: vi.fn(), confirm: vi.fn() },
        },
        {
          provide: NotificationInboxService,
          useValue: { load: vi.fn() },
        },
      ],
    });
  });

  it('loads a journal entry for the read-only show route', () => {
    const entry: JournalEntry = {
      id: 42,
      companyId: 1,
      journalId: 2,
      accountingPeriodId: 3,
      entryDate: '2026-11-29',
      description: 'Opening journal',
      status: 'Posted',
      totalDebit: 100,
      totalCredit: 100,
      lines: [],
    };
    const getById = vi.fn(() => of(entry));
    const route = {
      data: of({ view: 'show' }),
      paramMap: of({ get: () => '42' }),
    };
    const page = TestBed.runInInjectionContext(
      () => new JournalEntriesPageComponent(
        route as never,
        { navigateByUrl: vi.fn() } as never,
        { getById, getPage: vi.fn() } as never,
        { postJournalEntry: vi.fn() } as never,
        { getOptions: () => of([]) } as never,
        { markForCheck: vi.fn() } as never,
      ),
    );

    page.ngOnInit();

    expect(page.view).toBe('show');
    expect(getById).toHaveBeenCalledWith(42);
    expect(page.currentEntry).toEqual(entry);
    expect(page.loading).toBe(false);
  });
});
