import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { vi } from 'vitest';
import { AuthService, WorkspaceOption } from '../../../../core/auth.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { ThemeService } from '../../../../shared/theme/theme.service';
import { LoginPage } from './login.page';

describe('LoginPage', () => {
  let fixture: ComponentFixture<LoginPage>;
  let getSignInWorkspaces: ReturnType<typeof vi.fn>;
  let workspaceResponse: Subject<WorkspaceOption[]>;

  beforeEach(() => {
    workspaceResponse = new Subject<WorkspaceOption[]>();
    getSignInWorkspaces = vi.fn(() => workspaceResponse.asObservable());
    TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [
        { provide: AuthService, useValue: { getSignInWorkspaces, login: vi.fn() } },
        { provide: NotificationService, useValue: { error: vi.fn(), success: vi.fn() } },
        {
          provide: ThemeService,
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

    fixture = TestBed.createComponent(LoginPage);
  });

  it('selects a workspace when its radio card is clicked', async () => {
    const workspaces: WorkspaceOption[] = [
      { tenantId: 1, name: 'Main store' },
      { tenantId: 2, name: 'City branch' },
    ];
    fixture.componentInstance.availableWorkspaces = workspaces;
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const radios = fixture.nativeElement.querySelectorAll(
      'input[type="radio"][name="tenantId"]',
    ) as NodeListOf<HTMLInputElement>;
    expect(radios).toHaveLength(2);

    radios[1].click();
    fixture.detectChanges();

    expect(fixture.componentInstance.selectedTenantId).toBe(2);
    expect(radios[1].checked).toBe(true);
    expect(radios[0].checked).toBe(false);
  });

  it('stays on sign-in and explains when the account has no available workspaces', () => {
    const page = fixture.componentInstance;
    page.email = 'cashier@example.test';
    page.password = 'secret';

    page.submit();
    workspaceResponse.next([]);
    fixture.detectChanges();

    expect(getSignInWorkspaces).toHaveBeenCalledWith('cashier@example.test', 'secret');
    expect(page.availableWorkspaces).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('No workspace is available for this account.');
  });

  it('automatically shows the workspace step after credentials are verified', async () => {
    const workspaces: WorkspaceOption[] = [
      { tenantId: 1, name: 'Main store' },
      { tenantId: 2, name: 'City branch' },
    ];
    const page = fixture.componentInstance;
    page.email = 'cashier@example.test';
    page.password = 'secret';
    fixture.autoDetectChanges();

    page.submit();
    workspaceResponse.next(workspaces);
    await fixture.whenStable();

    expect(page.availableWorkspaces).toEqual(workspaces);
    expect(fixture.nativeElement.textContent).toContain('02 / 02');
    expect(fixture.nativeElement.querySelectorAll('input[type="radio"]')).toHaveLength(2);
  });
});
