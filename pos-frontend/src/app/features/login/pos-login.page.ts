import { ChangeDetectorRef, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { PosAuthService, PosWorkspace } from '../../core/pos-auth.service';
import { PosThemeService } from '../../core/pos-theme.service';
import { posBranding } from '../../core/pos-branding';
import { PosApplicationSwitcherComponent } from '../../shared/pos-application-switcher.component';

@Component({
  selector: 'pos-login-page',
  imports: [FormsModule, PosApplicationSwitcherComponent],
  template: `
    <main class="signin">
      <section class="signin-story">
        <div class="story-top">
          <a class="wordmark" href="/" aria-label="Finora Counter home">
            <img class="brand-mark" src="/logo.png" alt="" />
            <span>{{ businessName }}</span><span class="wordmark-product">Counter</span>
          </a>
          <span class="live"><i></i> REGISTER ACCESS</span>
        </div>
        <div class="story-middle">
          <p class="kicker">YOUR FRONT COUNTER, REIMAGINED</p>
          <h1>Good service.<br /><em>One smooth sale.</em></h1>
          <p class="story-copy">A faster, calmer way to serve every customer who walks through your door.</p>
          <div class="story-art" aria-hidden="true">
            <div class="art-ticket"><span>SALE TOTAL</span><strong>৳ 2,450.00</strong><small>THANK YOU FOR SHOPPING</small></div>
            <div class="art-disc"></div>
            <div class="art-spark">✳</div>
          </div>
        </div>
        <div class="story-bottom"><span>SECURE CHECKOUT</span><span>POWERED BY {{ businessName.toUpperCase() }}</span></div>
      </section>

      <section class="signin-side">
        <details class="theme-menu signin-theme-menu">
          <summary class="icon-button theme-menu-button" aria-label="Appearance settings" title="Appearance settings">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.8" aria-hidden="true">
              <path d="M12 3.5a8.5 8.5 0 0 0 0 17V3.5Z" fill="currentColor" stroke="none" />
              <circle cx="12" cy="12" r="8.5" />
              <path d="M12 3.5v17" />
            </svg>
          </summary>
          <div class="theme-popover">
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
        <pos-app-switcher class="signin-app-switcher" />
        <a class="wordmark mobile-mark" href="/" aria-label="Finora Counter home">
          <img class="brand-mark" src="/logo.png" alt="" />
          <span>{{ businessName }}</span><span class="wordmark-product">Counter</span>
        </a>
        <div class="signin-card">
          <div class="step-tag"><span>{{ workspaces ? '02' : '01' }}</span> / 02</div>
          @if (!workspaces) {
            <p class="kicker">CASHIER SIGN IN</p>
            <h2>Welcome to<br />your counter.</h2>
            <p class="intro">Sign in with your business account to open the register.</p>
            @if (error) { <div class="form-error" role="alert">{{ error }}</div> }
            <form (ngSubmit)="continue()">
              <label for="cashier-email">Email address</label>
              <input id="cashier-email" name="email" type="email" [(ngModel)]="email" autocomplete="username" placeholder="you@business.com" required />
              <label for="cashier-password">Password</label>
              <input id="cashier-password" name="password" type="password" [(ngModel)]="password" autocomplete="current-password" placeholder="Enter your password" required />
              <div class="form-meta"><span>Access is protected</span><a [href]="mainAppUrl + '/forgot-password'">Forgot password?</a></div>
              <button class="continue" type="submit" [disabled]="busy">{{ busy ? 'Checking account…' : 'Continue to register' }} <span>→</span></button>
            </form>
          } @else {
            <p class="kicker">CHOOSE YOUR WORKSPACE</p>
            <h2>Where are<br />you working?</h2>
            <p class="intro">Choose the business location you want to open.</p>
            @if (error) { <div class="form-error" role="alert">{{ error }}</div> }
            <div class="workspace-list" role="radiogroup" aria-label="Available workspaces">
              @for (workspace of workspaces; track workspace.tenantId) {
                <button class="workspace" type="button" [class.selected]="selectedTenantId === workspace.tenantId" (click)="selectedTenantId = workspace.tenantId">
                  <span class="workspace-icon">{{ workspace.name.slice(0, 1).toUpperCase() }}</span>
                  <span class="workspace-name">{{ workspace.name }}</span>
                  <span class="workspace-check">{{ selectedTenantId === workspace.tenantId ? '✓' : '›' }}</span>
                </button>
              }
            </div>
            <button class="continue" type="button" [disabled]="busy || selectedTenantId === null" (click)="openRegister()">{{ busy ? 'Opening register…' : 'Open this register' }} <span>→</span></button>
            <button class="back-link" type="button" [disabled]="busy" (click)="useDifferentAccount()">← Use a different account</button>
          }
        </div>
        <footer class="signin-foot">
          <a [href]="mainAppUrl">← Go to {{ businessName }} workspace</a>
          <span>Need an account? <a [href]="mainAppUrl + '/register'">Create workspace</a></span>
        </footer>
      </section>
    </main>
  `,
  styleUrl: './pos-login.page.css',
})
export class PosLoginPage {
  private readonly auth = inject(PosAuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly changeDetector = inject(ChangeDetectorRef);
  readonly theme = inject(PosThemeService);
  readonly businessName = posBranding.businessName;
  readonly mainAppUrl = posBranding.mainAppUrl;
  email = '';
  password = '';
  workspaces: PosWorkspace[] | null = null;
  selectedTenantId: number | null = null;
  busy = false;
  error = '';

  constructor() {
    if (this.route.snapshot.queryParamMap.get('reason') === 'session-expired') {
      this.error = 'Your session expired. Sign in again to continue.';
    }
  }

  continue(): void {
    this.busy = true;
    this.error = '';
    this.auth.getWorkspaces(this.email.trim(), this.password).subscribe({
      next: workspaces => {
        if (workspaces.length === 0) {
          this.error = 'No workspace is available for this account.';
          this.busy = false;
          this.changeDetector.markForCheck();
          return;
        }
        this.workspaces = workspaces;
        if (workspaces.length === 1) {
          this.selectedTenantId = workspaces[0].tenantId;
          this.busy = false;
          this.openRegister();
        } else {
          this.selectedTenantId = null;
          this.busy = false;
        }
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = errorText(error, 'We could not verify those details. Please try again.');
        this.busy = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  openRegister(): void {
    if (this.selectedTenantId === null || this.busy) return;
    this.busy = true;
    this.error = '';
    this.auth.signIn(this.email.trim(), this.password, this.selectedTenantId).subscribe({
      next: () => window.location.assign('/'),
      error: error => {
        this.error = errorText(error, 'Could not open this workspace. Please sign in again.');
        this.busy = false;
        this.workspaces = null;
        this.selectedTenantId = null;
        this.password = '';
        this.changeDetector.markForCheck();
      },
    });
  }

  useDifferentAccount(): void {
    this.workspaces = null;
    this.selectedTenantId = null;
    this.error = '';
    this.password = '';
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
}

function errorText(error: unknown, fallback: string): string {
  if (error && typeof error === 'object' && 'error' in error) {
    const body = error.error;
    if (body && typeof body === 'object') {
      if ('detail' in body && typeof body.detail === 'string') return body.detail;
      if ('message' in body && typeof body.message === 'string') return body.message;
      if ('title' in body && typeof body.title === 'string') return body.title;
    }
  }
  if (error instanceof Error && error.message.trim()) return error.message;
  return fallback;
}
