import { ChangeDetectorRef, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService, WorkspaceOption } from '../../../../core/auth.service';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { NotificationService } from '../../../../shared/services/notification.service';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { ThemeService } from '../../../../shared/theme/theme.service';
import { appBrandingConfig } from '../../../../app-branding.config';

@Component({
  selector: 'app-login-page',
  imports: [FormsModule, RouterLink, FieldValidationDirective, InputComponent],
  styles: [`
    .auth-page {
      grid-template-columns: minmax(0, 1.05fr) minmax(420px, 0.95fr);
    }

    .auth-brand {
      position: relative;
      isolation: isolate;
      overflow: hidden;
      background:
        radial-gradient(ellipse at 84% 86%, color-mix(in srgb, var(--accent) 32%, transparent), transparent 43%),
        linear-gradient(145deg, var(--accent-dark), color-mix(in srgb, var(--accent-dark) 84%, #06120d));
    }

    .auth-brand::before {
      position: absolute;
      right: -120px;
      bottom: 8px;
      width: 350px;
      aspect-ratio: 1;
      border: 1px solid color-mix(in srgb, #fff 16%, transparent);
      border-radius: 50%;
      box-shadow:
        0 0 0 24px color-mix(in srgb, #fff 5%, transparent),
        0 0 0 48px color-mix(in srgb, #fff 3%, transparent);
      content: '';
      pointer-events: none;
    }

    .auth-brand > * {
      position: relative;
      z-index: 1;
    }

    .brand-copy {
      max-width: 460px;
      margin: auto 0 0;
      padding: 38px 0 0;
    }

    .brand-copy h1 {
      font-size: clamp(40px, 4.7vw, 58px);
      letter-spacing: -2px;
      line-height: 1.02;
    }

    .brand-copy h1 em {
      color: color-mix(in srgb, #f7f5e9 82%, var(--accent) 18%);
      font-style: normal;
    }

    .brand-copy .eyebrow {
      color: color-mix(in srgb, #f7f5e9 78%, var(--accent) 22%);
      font-size: 10px;
      font-weight: 800;
      letter-spacing: .17em;
    }

    .auth-card > .eyebrow {
      font-size: 10px;
      font-weight: 800;
      letter-spacing: .15em;
    }

    .brand-copy > p:last-child {
      max-width: 360px;
    }

    .brand-art {
      position: relative;
      height: 165px;
      margin-top: 21px;
    }

    .art-disc {
      position: absolute;
      top: 12px;
      left: 9%;
      width: 132px;
      height: 132px;
      border: 1px solid color-mix(in srgb, #fff 18%, transparent);
      border-radius: 50%;
      box-shadow:
        0 0 0 20px color-mix(in srgb, #fff 5%, transparent),
        0 0 0 42px color-mix(in srgb, #fff 3%, transparent);
    }

    .art-ticket {
      position: absolute;
      z-index: 1;
      top: 7px;
      right: 12%;
      display: grid;
      width: min(270px, 72%);
      gap: 10px;
      padding: 18px;
      transform: rotate(-5deg);
      border: 1px solid color-mix(in srgb, var(--accent) 22%, #fff);
      border-radius: 4px;
      background: color-mix(in srgb, var(--surface) 20%, #fff 80%);
      color: var(--accent-dark);
      box-shadow: 0 22px 45px rgb(0 0 0 / 20%);
    }

    .art-ticket span,
    .art-ticket small {
      color: color-mix(in srgb, var(--accent-dark) 70%, #78847c 30%);
      font-size: 8px;
      font-weight: 800;
      letter-spacing: 1px;
    }

    .art-ticket strong {
      color: var(--accent-dark);
      font-family: Georgia, 'Times New Roman', serif;
      font-size: 20px;
      font-weight: 500;
      letter-spacing: -0.5px;
    }

    .art-ticket small {
      padding-top: 10px;
      border-top: 1px dashed color-mix(in srgb, var(--accent-dark) 24%, #fff);
    }

    .art-spark {
      position: absolute;
      bottom: 0;
      left: 22%;
      color: color-mix(in srgb, #f7f5e9 78%, var(--accent) 22%);
      font-size: 34px;
    }

    .auth-form-wrap {
      position: relative;
      padding: 30px clamp(32px, 6vw, 88px);
      background:
        radial-gradient(ellipse at 82% 9%, color-mix(in srgb, var(--accent-soft) 58%, transparent), transparent 43%),
        var(--app-bg);
    }

    .appearance-menu {
      position: absolute;
      top: 24px;
      right: 28px;
      z-index: 5;
    }

    .login-app-switcher {
      position: absolute;
      top: 24px;
      right: 82px;
      z-index: 5;
    }

    .login-app-switcher > summary {
      display: grid;
      width: 42px;
      height: 42px;
      place-items: center;
      border: 1px solid var(--border);
      border-radius: 11px;
      background: var(--surface);
      color: var(--text-strong);
      box-shadow: var(--surface-shadow);
      cursor: pointer;
      list-style: none;
    }

    .login-app-switcher > summary::-webkit-details-marker {
      display: none;
    }

    .login-app-switcher > summary:hover,
    .login-app-switcher[open] > summary {
      background: var(--accent-soft);
      color: var(--accent-text);
    }

    .login-app-switcher > summary:focus-visible {
      outline: 3px solid color-mix(in srgb, var(--focus-color) 35%, transparent);
      outline-offset: 2px;
    }

    .login-app-switcher svg {
      width: 19px;
      height: 19px;
      fill: currentColor;
    }

    .login-app-menu {
      position: absolute;
      top: calc(100% + 10px);
      right: 0;
      z-index: 50;
      width: 300px;
      padding: 14px;
      border: 1px solid var(--border);
      border-radius: 14px;
      background: var(--surface);
      box-shadow: var(--surface-shadow), 0 12px 30px rgb(15 23 42 / 12%);
    }

    .login-app-menu > p {
      margin: 0 0 10px;
      color: var(--text-strong);
      font-size: 13px;
      font-weight: 700;
    }

    .login-app-grid {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 7px;
    }

    .login-app-grid a {
      position: relative;
      min-height: 92px;
      display: grid;
      place-items: center;
      align-content: center;
      gap: 7px;
      border: 1px solid transparent;
      border-radius: 10px;
      color: var(--text);
      font-size: 12px;
      font-weight: 650;
      text-decoration: none;
    }

    .login-app-grid a:hover,
    .login-app-grid a:focus-visible {
      border-color: var(--border);
      background: var(--surface-muted);
      color: var(--accent-text);
      outline: none;
    }

    .login-app-icon {
      display: grid;
      width: 44px;
      height: 44px;
      place-items: center;
      border-radius: 13px;
      background: color-mix(in srgb, var(--app-accent) 15%, var(--surface));
      color: var(--app-accent);
      font-size: 18px;
    }

    .login-app-current {
      position: absolute;
      top: 7px;
      right: 8px;
      color: var(--accent-text);
    }

    .appearance-menu > summary {
      display: grid;
      width: 42px;
      height: 42px;
      place-items: center;
      border: 1px solid var(--border);
      border-radius: 11px;
      background: var(--surface);
      color: var(--text-strong);
      box-shadow: var(--surface-shadow);
      cursor: pointer;
      list-style: none;
    }

    .appearance-menu > summary::-webkit-details-marker {
      display: none;
    }

    .appearance-menu > summary:focus-visible,
    .appearance-popover select:focus-visible {
      outline: 3px solid color-mix(in srgb, var(--focus-color) 35%, transparent);
      outline-offset: 2px;
    }

    .appearance-menu svg {
      width: 19px;
      height: 19px;
    }

    .appearance-popover {
      position: absolute;
      top: calc(100% + 9px);
      right: 0;
      display: grid;
      width: 230px;
      gap: 12px;
      padding: 15px;
      border: 1px solid var(--border);
      border-radius: 12px;
      background: var(--surface);
      color: var(--text-strong);
      box-shadow: var(--surface-shadow), 0 12px 30px rgb(15 23 42 / 12%);
    }

    .appearance-popover > p {
      margin: 0;
      font-size: 13px;
      font-weight: 700;
    }

    .appearance-popover label {
      display: grid;
      gap: 6px;
      color: var(--text-muted);
      font-size: 11px;
      font-weight: 600;
    }

    .appearance-popover select {
      width: 100%;
      min-height: 36px;
      padding: 0 9px;
      border: 1px solid var(--border);
      border-radius: 8px;
      background: var(--surface);
      color: var(--text-strong);
      font: inherit;
      font-size: 12px;
    }

    .auth-card {
      width: min(100%, 410px);
    }

    .auth-card h2 {
      margin-bottom: 8px;
      font-size: clamp(32px, 3.8vw, 40px);
      letter-spacing: -1.5px;
      line-height: 1.08;
    }

    .auth-intro {
      margin: 0 0 27px;
      color: var(--text-muted);
      font-size: 13px;
      line-height: 1.6;
    }

    .auth-step {
      margin-bottom: 28px;
      color: var(--text-muted);
      font-size: 10px;
      font-weight: 700;
      letter-spacing: 1px;
    }

    .auth-step span {
      color: var(--accent-text);
    }

    .auth-card > label {
      font-size: 11px;
    }

    .auth-card input {
      height: 48px;
      border-radius: 8px;
    }

    .auth-forgot {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 12px;
      margin: -2px 0 20px;
      font-size: 10px;
    }

    .auth-security {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      color: var(--text-muted);
    }

    .auth-card .button.primary.full {
      height: 50px;
      margin-top: 0;
      border-radius: 9px;
      font-size: 12px;
      font-weight: 700;
    }

    @media (max-width: 850px) {
      .auth-page {
        grid-template-columns: 1fr;
      }

      .auth-brand {
        min-height: 220px;
        padding: 23px 7%;
      }

      .brand-copy {
        margin: 27px 0 15px;
        padding: 0;
      }

      .brand-copy h1 {
        font-size: 31px;
        letter-spacing: -1px;
      }

      .brand-art {
        display: none;
      }

      .brand-foot {
        display: none;
      }

      .auth-form-wrap {
        min-height: auto;
        padding: 38px 24px 50px;
      }

      .auth-card h2 {
        font-size: 32px;
      }
    }

    @media (max-width: 500px) {
      .auth-brand {
        min-height: 190px;
      }

      .brand-copy {
        margin-top: 24px;
      }

      .brand-copy h1 {
        font-size: 27px;
      }

      .auth-card h2 {
        font-size: 28px;
      }
    }

    .workspace-list {
      display: grid;
      gap: 10px;
      margin: 0 0 18px;
    }

    .workspace-choice {
      position: relative;
      display: flex;
      flex-direction: row;
      align-items: center;
      gap: 13px;
      min-height: 70px;
      margin: 0;
      padding: 12px 15px;
      border: 1px solid var(--border);
      border-radius: 10px;
      background: var(--surface);
      color: var(--text-strong);
      cursor: pointer;
      transition: border-color .16s ease, background-color .16s ease, box-shadow .16s ease, transform .16s ease;
    }

    .workspace-choice input {
      position: absolute;
      width: 1px;
      height: 1px;
      opacity: 0;
    }

    .workspace-choice:hover {
      border-color: var(--focus-color);
      transform: translateY(-1px);
    }

    .workspace-choice:focus-within {
      outline: 3px solid color-mix(in srgb, var(--focus-color) 20%, transparent);
      outline-offset: 2px;
    }

    .workspace-choice.selected {
      border-color: var(--focus-color);
      background: color-mix(in srgb, var(--focus-color) 6%, var(--surface));
      box-shadow: 0 0 0 1px var(--focus-color);
    }

    .workspace-avatar {
      display: grid;
      flex: 0 0 42px;
      width: 42px;
      height: 42px;
      place-items: center;
      border-radius: 9px;
      background: color-mix(in srgb, var(--focus-color) 12%, var(--surface));
      color: var(--accent-text);
      font-size: 15px;
      font-weight: 750;
    }

    .workspace-copy {
      display: grid;
      flex: 1;
      min-width: 0;
      gap: 4px;
    }

    .workspace-name {
      overflow: hidden;
      color: var(--text-strong);
      font-size: 13px;
      font-weight: 650;
      text-overflow: ellipsis;
      white-space: nowrap;
    }

    .workspace-caption {
      color: var(--text-muted);
      font-size: 11px;
      font-weight: 400;
    }

    .workspace-indicator {
      display: grid;
      flex: 0 0 21px;
      width: 21px;
      height: 21px;
      place-items: center;
      border: 1px solid var(--border);
      border-radius: 50%;
      color: transparent;
      font-size: 12px;
      font-weight: 700;
    }

    .workspace-choice.selected .workspace-indicator {
      border-color: var(--focus-color);
      background: var(--focus-color);
      color: #fff;
    }

    .auth-card .workspace-submit {
      height: 46px;
      margin-top: 0;
      border-radius: 8px;
      font-size: 13px;
      font-weight: 650;
    }

    .workspace-actions {
      margin-top: 15px;
      text-align: center;
    }

    .workspace-back {
      padding: 6px 10px;
      border: 0;
      background: transparent;
      color: var(--text-muted);
      font: inherit;
      font-size: 11px;
      cursor: pointer;
    }

    .workspace-back:hover {
      color: var(--accent-text);
      text-decoration: underline;
    }

    .auth-card .workspace-footer {
      margin-top: 16px;
    }
  `],
  template: `
    <main class="auth-page">
      <section class="auth-brand">
        <a class="brand" routerLink="/login"><img class="brand-logo" src="/logo.png" [alt]="appName + ' logo'" /> {{ appName }}</a>
        <div class="brand-copy">
          <p class="eyebrow">FINANCE, IN FOCUS</p>
          <h1>Good decisions.<br /><em>Clear books.</em></h1>
          <p>One calm place to manage your accounts, operations, and reporting.</p>
        </div>
        <div class="brand-art" aria-hidden="true">
          <div class="art-disc"></div>
          <div class="art-ticket">
            <span>YOUR WORKSPACE</span>
            <strong>Everything in view</strong>
            <small>SALES · INVENTORY · REPORTS</small>
          </div>
          <div class="art-spark">✳</div>
        </div>
        <span class="brand-foot">Secure workspace for your business</span>
      </section>
      <section class="auth-form-wrap">
        <details class="appearance-menu">
          <summary class="icon-button theme-menu-button" aria-label="Appearance settings" title="Appearance settings">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.8" aria-hidden="true">
              <path d="M12 3.5a8.5 8.5 0 0 0 0 17V3.5Z" fill="currentColor" stroke="none" />
              <circle cx="12" cy="12" r="8.5" />
              <path d="M12 3.5v17" />
            </svg>
          </summary>
          <div class="appearance-popover">
            <p>Appearance</p>
            <label>
              <span>Color mode</span>
              <select aria-label="Color mode" [ngModel]="theme.mode()" (ngModelChange)="setThemeMode($event)">
                <option value="light">Light</option>
                <option value="dark">Dark</option>
                <option value="system">System</option>
              </select>
            </label>
            <label>
              <span>Theme color</span>
              <select aria-label="Theme color" [ngModel]="theme.color()" (ngModelChange)="setThemeColor($event)">
                @for (color of theme.colors; track color.id) {
                  <option [value]="color.id">{{ color.label }}</option>
                }
              </select>
            </label>
          </div>
        </details>
        <details class="login-app-switcher">
          <summary aria-label="Switch application" title="Switch application">
            <svg viewBox="0 0 24 24" aria-hidden="true">
              <circle cx="5" cy="5" r="1.5" /><circle cx="12" cy="5" r="1.5" /><circle cx="19" cy="5" r="1.5" />
              <circle cx="5" cy="12" r="1.5" /><circle cx="12" cy="12" r="1.5" /><circle cx="19" cy="12" r="1.5" />
              <circle cx="5" cy="19" r="1.5" /><circle cx="12" cy="19" r="1.5" /><circle cx="19" cy="19" r="1.5" />
            </svg>
          </summary>
          <div class="login-app-menu" role="menu" aria-label="Applications">
            <p>Applications</p>
            <div class="login-app-grid">
              @for (app of applications; track app.label) {
                <a [href]="app.url" target="_blank" rel="noopener noreferrer" role="menuitem" [attr.aria-current]="app.current ? 'page' : null">
                  <span class="login-app-icon" [style.--app-accent]="app.color">
                    <i class="fa-solid {{ app.icon }}" aria-hidden="true"></i>
                  </span>
                  <span>{{ app.label }}</span>
                  @if (app.current) { <i class="login-app-current fa-solid fa-check" aria-hidden="true"></i> }
                </a>
              }
            </div>
          </div>
        </details>
        <form class="auth-card" (ngSubmit)="submit()">
          <div class="auth-step"><span>{{ availableWorkspaces ? '02' : '01' }}</span> / 02</div>
          <p class="eyebrow">{{ availableWorkspaces ? 'CHOOSE YOUR WORKSPACE' : 'WORKSPACE SIGN IN' }}</p>
          <h2>{{ availableWorkspaces ? 'Choose a workspace' : 'Welcome back.' }}</h2>
          <p class="auth-intro">
            {{ availableWorkspaces ? 'Select the workspace you want to open.' : 'Continue to verify your sign-in and load your available workspaces.' }}
          </p>
          @if (error) { <div class="alert error" role="alert">{{ error }}</div> }
          @if (!availableWorkspaces) {
            <label>Email address<app-input name="email" type="email" [(ngModel)]="email" autocomplete="email" required /></label>
            <label>Password<app-input name="password" type="password" [(ngModel)]="password" autocomplete="current-password" required /></label>
            <p class="auth-forgot">
              <span class="auth-security"><i class="fa-solid fa-shield-halved" aria-hidden="true"></i> Access is protected</span>
              <a routerLink="/forgot-password">Forgot password?</a>
            </p>
            <button class="button primary full" [disabled]="busy">{{ busy ? 'Signing in…' : 'Continue' }}</button>
          } @else {
            <div class="workspace-list" role="radiogroup" aria-label="Available workspaces">
              @for (workspace of availableWorkspaces; track workspace.tenantId) {
                <label class="workspace-choice" [class.selected]="selectedTenantId === workspace.tenantId">
                  <input
                    type="radio"
                    name="tenantId"
                    [value]="workspace.tenantId"
                    [(ngModel)]="selectedTenantId"
                    [ngModelOptions]="{ standalone: true }"
                    required
                  />
                  <span class="workspace-avatar" aria-hidden="true">{{ workspace.name.charAt(0).toUpperCase() }}</span>
                  <span class="workspace-copy">
                    <span class="workspace-name">{{ workspace.name }}</span>
                    <span class="workspace-caption">Workspace</span>
                  </span>
                  <span class="workspace-indicator" aria-hidden="true"><i class="fa-solid fa-check"></i></span>
                </label>
              }
            </div>
            <button class="button primary full workspace-submit" [disabled]="busy || selectedTenantId === null">
              {{ busy ? 'Opening workspace…' : 'Continue to workspace' }}
            </button>
            <div class="workspace-actions">
              <button class="workspace-back" type="button" [disabled]="busy" (click)="useDifferentAccount()">
                <i class="fa-solid fa-arrow-left" aria-hidden="true"></i> Use a different account
              </button>
            </div>
          }
          <p class="auth-switch" [class.workspace-footer]="availableWorkspaces">
            {{ availableWorkspaces ? 'Need another workspace?' : 'New to ' + appName + '?' }}
            <a routerLink="/register">
              {{ availableWorkspaces ? 'Create one' : 'Create a workspace' }}
            </a>
          </p>
        </form>
      </section>
    </main>
  `,
})
export class LoginPage {
  readonly notifications = inject(NotificationService);
  readonly theme = inject(ThemeService);
  private readonly changeDetector = inject(ChangeDetectorRef);
  readonly appName = appBrandingConfig.appName;
  readonly applications = [
    { label: 'ERP', url: appBrandingConfig.mainAppUrl, icon: 'fa-chart-line', color: '#287a60', current: true },
    { label: 'License', url: appBrandingConfig.licenseAppUrl, icon: 'fa-id-card', color: '#6f54bd', current: false },
    { label: 'POS', url: appBrandingConfig.posAppUrl, icon: 'fa-cash-register', color: '#c17a32', current: false },
    { label: 'Storefront', url: appBrandingConfig.commerceAppUrl, icon: 'fa-store', color: '#2e77a8', current: false },
  ];
  email = '';
  password = '';
  availableWorkspaces: WorkspaceOption[] | null = null;
  selectedTenantId: number | null = null;
  busy = false;
  error = '';

  constructor(
    private readonly auth: AuthService,
    private readonly router: Router,
    route: ActivatedRoute,
  ) {
    if (route.snapshot.queryParamMap.get('reason') === 'session-expired') {
      this.error = 'Your session expired. Please sign in again.';
    }
  }

  submit(): void {
    if (this.availableWorkspaces) {
      if (this.selectedTenantId === null) {
        this.error = 'Choose a workspace to continue.';
        return;
      }
      this.openWorkspace(this.selectedTenantId);
      return;
    }

    this.busy = true;
    this.error = '';
    this.auth.getSignInWorkspaces(this.email.trim(), this.password).subscribe({
      next: workspaces => {
        if (workspaces.length === 0) {
          this.error = 'No workspace is available for this account.';
          this.busy = false;
          this.changeDetector.markForCheck();
          return;
        }
        this.availableWorkspaces = workspaces;
        this.selectedTenantId = workspaces.length === 1 ? workspaces[0].tenantId : null;
        if (workspaces.length === 1) this.openWorkspace(workspaces[0].tenantId);
        else this.busy = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Sign-in failed. Check your email and password.'));
        this.busy = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  useDifferentAccount(): void {
    this.availableWorkspaces = null;
    this.selectedTenantId = null;
    this.password = '';
    this.error = '';
  }

  setThemeMode(value: string): void {
    if (value === 'light' || value === 'dark' || value === 'system') {
      this.theme.setMode(value);
    }
  }

  setThemeColor(value: string): void {
    const color = this.theme.colors.find(option => option.id === value);
    if (color) this.theme.setColor(color.id);
  }

  private openWorkspace(tenantId: number): void {
    this.busy = true;
    this.error = '';
    this.auth.login(this.email.trim(), this.password, tenantId).subscribe({
      next: () => {
        this.notifications.success('Signed in successfully.');
        void this.router.navigate(['/dashboard']);
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not open that workspace. Please sign in again.'));
        this.busy = false;
        this.availableWorkspaces = null;
        this.selectedTenantId = null;
        this.password = '';
        this.changeDetector.markForCheck();
      },
    });
  }
}
