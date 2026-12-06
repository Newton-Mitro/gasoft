import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { vi } from 'vitest';
import { PosAuthService, PosWorkspace } from '../../core/pos-auth.service';
import { PosThemeService } from '../../core/pos-theme.service';
import { PosLoginPage } from './pos-login.page';

describe('PosLoginPage', () => {
  let fixture: ComponentFixture<PosLoginPage>;
  let getWorkspaces: ReturnType<typeof vi.fn>;
  let workspaceResponse: Subject<PosWorkspace[]>;

  beforeEach(() => {
    workspaceResponse = new Subject<PosWorkspace[]>();
    getWorkspaces = vi.fn(() => workspaceResponse.asObservable());
    TestBed.configureTestingModule({
      imports: [PosLoginPage],
      providers: [
        { provide: PosAuthService, useValue: { getWorkspaces, signIn: vi.fn() } },
        {
          provide: PosThemeService,
          useValue: {
            mode: () => 'system',
            color: () => 'forest',
            colors: [],
            setMode: vi.fn(),
            setColor: vi.fn(),
          },
        },
        provideRouter([]),
      ],
    });

    fixture = TestBed.createComponent(PosLoginPage);
  });

  it('automatically shows the workspace step after credentials are verified', async () => {
    const workspaces: PosWorkspace[] = [
      { tenantId: 1, name: 'Main store' },
      { tenantId: 2, name: 'City branch' },
    ];
    const page = fixture.componentInstance;
    page.email = 'cashier@example.test';
    page.password = 'secret';
    fixture.autoDetectChanges();

    page.continue();
    workspaceResponse.next(workspaces);
    await fixture.whenStable();

    expect(getWorkspaces).toHaveBeenCalledWith('cashier@example.test', 'secret');
    expect(page.workspaces).toEqual(workspaces);
    expect(fixture.nativeElement.textContent).toContain('02 / 02');
    expect(fixture.nativeElement.textContent).toContain('CHOOSE YOUR WORKSPACE');
    expect(fixture.nativeElement.querySelectorAll('.workspace')).toHaveLength(2);
  });
});
