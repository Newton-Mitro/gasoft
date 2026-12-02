import { Component, OnInit, signal, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth.service';
import { errorMessage, registrationError } from '../../../../shared/utils/page-utils';
import { NotificationService } from '../../../../shared/services/notification.service';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { appBrandingConfig } from '../../../../app-branding.config';
import { ThemeService } from '../../../../shared/theme/theme.service';

interface Currency {
  code: string;
  name: string;
}

@Component({
  selector: 'app-register-page',
  imports: [FormsModule, RouterLink, FieldValidationDirective, SearchableSelectDirective, InputComponent],
  styles: [`
    .auth-page {
      grid-template-columns: minmax(0, 1.05fr) minmax(420px, .95fr);
      background: var(--app-bg);
    }

    .auth-brand {
      position: relative;
      isolation: isolate;
      overflow: hidden;
      padding: 38px clamp(36px, 6vw, 88px) 28px;
      background:
        radial-gradient(ellipse at 82% 86%, color-mix(in srgb, var(--accent) 32%, transparent), transparent 43%),
        linear-gradient(145deg, var(--accent-dark), color-mix(in srgb, var(--accent-dark) 84%, #06120d));
    }

    .auth-brand::before {
      position: absolute;
      right: -120px;
      bottom: 8px;
      width: 350px;
      aspect-ratio: 1;
      border: 1px solid color-mix(in srgb, var(--accent-soft) 24%, transparent);
      border-radius: 50%;
      box-shadow: 0 0 0 24px color-mix(in srgb, var(--accent-soft) 6%, transparent), 0 0 0 48px color-mix(in srgb, var(--accent-soft) 4%, transparent);
      content: '';
      pointer-events: none;
    }

    .auth-brand > * { position: relative; z-index: 1; }
    .auth-brand .brand { color: #fff; background: none; font-size: 18px; letter-spacing: -.5px; text-decoration: none; }
    .brand-copy { max-width: 500px; margin: auto 0 0; padding: 30px 0 0; }
    .brand-copy .eyebrow { margin-bottom: 17px; color: color-mix(in srgb, #f7f5e9 78%, var(--accent) 22%); font-size: 10px; font-weight: 800; letter-spacing: .17em; }
    .brand-copy h1 { margin: 0; color: #fff; font: 700 clamp(40px, 4.7vw, 58px) / 1.02 Manrope, sans-serif; letter-spacing: -.065em; }
    .brand-copy h1 em { color: color-mix(in srgb, #f7f5e9 82%, var(--accent) 18%); font-style: normal; }
    .brand-copy > p:last-child { max-width: 390px; margin: 19px 0 0; color: color-mix(in srgb, #f7f5e9 76%, var(--accent) 24%); font-size: 14px; line-height: 1.75; }
    .brand-art { position: relative; height: 190px; margin-top: 21px; }
    .art-disc { position: absolute; top: 20px; left: 9%; width: 140px; aspect-ratio: 1; border: 1px solid color-mix(in srgb, #fff 18%, transparent); border-radius: 50%; box-shadow: 0 0 0 20px color-mix(in srgb, #fff 5%, transparent), 0 0 0 42px color-mix(in srgb, #fff 3%, transparent); }
    .art-ticket { position: absolute; z-index: 1; top: 7px; right: 12%; display: grid; width: min(280px, 74%); gap: 11px; padding: 20px; transform: rotate(-5deg); border: 1px solid color-mix(in srgb, var(--accent) 22%, #fff); border-radius: 4px; background: color-mix(in srgb, var(--surface) 20%, #fff 80%); color: var(--accent-dark); box-shadow: 0 22px 45px rgb(0 0 0 / 20%); }
    .art-ticket span, .art-ticket small { color: color-mix(in srgb, var(--accent-dark) 70%, #78847c 30%); font-size: 8px; font-weight: 800; letter-spacing: .12em; }
    .art-ticket strong { color: var(--accent-dark); font: 600 20px Manrope, sans-serif; letter-spacing: -.04em; }
    .art-ticket small { padding-top: 11px; border-top: 1px dashed color-mix(in srgb, var(--accent-dark) 24%, #fff); }
    .art-spark { position: absolute; bottom: 0; left: 22%; color: color-mix(in srgb, #f7f5e9 78%, var(--accent) 22%); font-size: 36px; }
    .brand-foot { color: color-mix(in srgb, #f7f5e9 65%, var(--accent) 35%); font-size: 11px; letter-spacing: .04em; }

    .register-wrap {
      position: relative;
      align-content: center;
      min-width: 0;
      padding: 76px clamp(30px, 4vw, 64px) 36px;
      background:
        radial-gradient(ellipse at 82% 9%, color-mix(in srgb, var(--accent-soft) 58%, transparent), transparent 43%),
        var(--app-bg);
    }

    .appearance-menu { position: absolute; top: 24px; right: 28px; z-index: 5; }
    .appearance-menu > summary { display: grid; width: 42px; height: 42px; place-items: center; border: 1px solid var(--border); border-radius: 11px; background: var(--surface); color: var(--text-strong); box-shadow: var(--surface-shadow); cursor: pointer; list-style: none; }
    .appearance-menu > summary::-webkit-details-marker { display: none; }
    .appearance-menu > summary:focus-visible, .appearance-popover select:focus-visible { outline: 3px solid color-mix(in srgb, var(--focus-color) 35%, transparent); outline-offset: 2px; }
    .appearance-menu svg { width: 19px; height: 19px; }
    .appearance-popover { position: absolute; top: calc(100% + 9px); right: 0; display: grid; width: 230px; gap: 12px; padding: 15px; border: 1px solid var(--border); border-radius: 12px; background: var(--surface); color: var(--text-strong); box-shadow: var(--surface-shadow), 0 12px 30px rgb(15 23 42 / 12%); }
    .appearance-popover > p { margin: 0; font-size: 13px; font-weight: 700; }
    .appearance-popover label { display: grid; gap: 6px; color: var(--text-muted); font-size: 11px; font-weight: 600; }
    .appearance-popover select { width: 100%; min-height: 36px; padding: 0 9px; border: 1px solid var(--border); border-radius: 8px; background: var(--surface); color: var(--text-strong); font: inherit; font-size: 12px; }

    .register-card { width: min(100%, 570px); }
    .auth-step { margin: 0 0 24px; color: var(--text-muted); font-size: 10px; font-weight: 700; letter-spacing: .1em; }
    .auth-step span { color: var(--accent-text); }
    .register-card > .eyebrow { font-size: 10px; letter-spacing: .15em; }
    .register-card h2 { font: 700 clamp(32px, 3.8vw, 40px) / 1.08 Manrope, sans-serif; letter-spacing: -.055em; }
    .register-card .muted { max-width: 58ch; margin: 10px 0 22px; font-size: 13px; line-height: 1.6; }
    .register-card > label, .register-card .form-row > label { gap: 8px; margin-bottom: 14px; font-size: 11px; font-weight: 700; }
    .register-card .form-row { gap: 14px; }
    .register-card app-input { display: block; width: 100%; }
    .register-card input, .register-card select { height: 49px; border-radius: 8px; font-size: 12px; }
    .register-card select { padding: 0 12px; }
    .register-card .button.primary.full { min-height: 50px; margin-top: 2px; border-radius: 9px; font-size: 12px; font-weight: 700; }
    .register-card .auth-switch { margin-top: 18px; padding-top: 17px; border-top: 1px solid var(--border); font-size: 11px; }
    .register-card .auth-switch a { margin-left: 4px; color: var(--accent-text); font-weight: 750; text-decoration: none; }
    .register-card .auth-switch a:hover { text-decoration: underline; text-underline-offset: 3px; }

    @media (max-width: 1000px) {
      .auth-page { grid-template-columns: minmax(0, 1fr); }
      .auth-brand { min-height: 0; padding: 28px clamp(26px, 6vw, 72px) 24px; }
      .brand-copy { margin: 38px 0 0; padding: 0; }
      .brand-copy h1 { font-size: clamp(40px, 4.7vw, 58px); }
      .brand-art { height: 150px; margin-top: 10px; }
      .brand-foot { display: block; }
      .register-wrap { min-height: 0; padding: 82px 6% 52px; }
      .register-card { margin: 0 auto; }
    }

    @media (max-width: 850px) {
      .brand-copy h1 { font-size: 31px; }
      .brand-copy > p:last-child { font-size: 12px; }
    }

    @media (max-width: 650px) {
      .auth-brand { padding: 22px 24px 25px; }
      .brand-copy { margin-top: 30px; }
      .brand-copy h1 { font-size: 31px; }
      .brand-copy > p:last-child { margin-top: 13px; font-size: 12px; }
      .brand-art, .brand-foot { display: none; }
      .register-wrap { padding: 78px 22px 38px; }
      .register-card .form-row { grid-template-columns: minmax(0, 1fr); gap: 0; }
      .auth-step { margin-bottom: 20px; }
      .register-card h2 { font-size: 32px; }
      .register-card .muted { margin-bottom: 19px; }
    }

    @media (max-width: 500px) {
      .brand-copy h1 { font-size: 27px; }
      .register-card h2 { font-size: 28px; }
    }

    @media (max-width: 390px) {
      .auth-brand { padding-inline: 19px; }
      .brand-copy h1 { font-size: 27px; }
      .register-wrap { padding-inline: 18px; }
    }
  `],
  template: `
    <main class="auth-page">
      <section class="auth-brand">
        <a class="brand" routerLink="/login"><img class="brand-logo" src="/logo.png" [alt]="appName + ' logo'" /> {{ appName }}</a>
        <div class="brand-copy">
          <p class="eyebrow">A BETTER WAY TO BALANCE</p>
          <h1>Your business,<br /><em>beautifully organized.</em></h1>
          <p>Set up a secure finance workspace with starter ledger accounts and journals.</p>
        </div>
        <div class="brand-art" aria-hidden="true">
          <div class="art-disc"></div>
          <div class="art-ticket">
            <span>YOUR WORKSPACE</span>
            <strong>Everything in view</strong>
            <small>ACCOUNTS · LEDGERS · REPORTS</small>
          </div>
          <div class="art-spark">✳</div>
        </div>
        <span class="brand-foot">Your records stay yours</span>
      </section>
      <section class="auth-form-wrap register-wrap">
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
        <form class="auth-card register-card" (ngSubmit)="submit()">
          <div class="auth-step"><span>01</span> / 02</div>
          <p class="eyebrow">GET STARTED</p>
          <h2>Create your workspace</h2>
          <p class="muted">Starter account groups, accounts, and journals are created automatically. Create your fiscal years and accounting periods after registration.</p>
          @if (error()) { <div class="alert error" role="alert" aria-live="polite">{{ error() }}</div> }
          @if (showSignIn()) { <p class="auth-switch">Already have an account? <a routerLink="/login">Sign in to your workspace</a>.</p> }
          <div class="form-row">
            <label>Workspace name<app-input name="tenantName" [(ngModel)]="tenantName" (ngModelChange)="onTenantNameChange($event)" required /></label>
            <label>Workspace URL<app-input name="slug" [(ngModel)]="slug" (ngModelChange)="slugEdited = true" required /></label>
          </div>
          <div class="form-row">
            <label>Company code<app-input name="companyCode" [(ngModel)]="companyCode" required /></label>
            <label>Legal name<app-input name="legalName" [(ngModel)]="legalName" required /></label>
          </div>
          <label>Functional currency
            <select appSearchableSelect name="functionalCurrencyCode" [(ngModel)]="currencyCode" [disabled]="currencyLoading() || currencyLoadFailed()" required>
              @if (currencyLoading()) { <option value="" disabled>Loading currencies…</option> }
              @else if (currencyLoadFailed()) { <option value="" disabled>Could not load currencies</option> }
              @else { <option value="" disabled>Select a currency</option> }
              @for (currency of currencies(); track currency.code) {
                <option [value]="currency.code">{{ currency.code }} · {{ currency.name }}</option>
              }
            </select>
            @if (currencyLoadFailed()) {
              <button class="button secondary" type="button" (click)="loadCurrencies()">Retry loading currencies</button>
            }
          </label>
          <div class="form-row">
            <label>Your name<app-input name="ownerDisplayName" [(ngModel)]="ownerDisplayName" required /></label>
            <label>Email address<app-input name="email" type="email" [(ngModel)]="email" autocomplete="email" required /></label>
          </div>
          <label>Password<app-input name="password" type="password" [(ngModel)]="password" minlength="12" autocomplete="new-password" required /></label>
          <button class="button primary full" [disabled]="busy() || currencyLoading() || currencyLoadFailed() || !currencies().length">{{ busy() ? 'Creating workspace…' : 'Create workspace' }}</button>
          <p class="auth-switch">Already have an account? <a routerLink="/login">Sign in</a></p>
        </form>
      </section>
    </main>
  `,
})
export class RegisterPage implements OnInit {
  readonly notifications = inject(NotificationService);
  readonly theme = inject(ThemeService);
  readonly appName = appBrandingConfig.appName;
  readonly currencies = signal<Currency[]>([]);
  readonly currencyLoading = signal(true);
  readonly currencyLoadFailed = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly showSignIn = signal(false);
  tenantName = '';
  slug = '';
  slugEdited = false;
  companyCode = '';
  legalName = '';
  currencyCode = '';
  ownerDisplayName = '';
  email = '';
  password = '';
  constructor(
    private readonly http: HttpClient,
    private readonly auth: AuthService,
    private readonly router: Router,
  ) {}

  ngOnInit(): void {
    this.loadCurrencies();
  }

  loadCurrencies(): void {
    this.currencyLoading.set(true);
    this.currencyLoadFailed.set(false);
    this.http.get<Currency[]>('/api/v1/currencies').subscribe({
      next: currencies => {
        this.currencies.set(currencies);
        this.currencyCode = currencies[0]?.code ?? '';
        this.currencyLoading.set(false);
      },
      error: error => {
        this.error.set('');
        this.notifications.error(errorMessage(error, 'Could not load supported currencies.'));
        this.currencyLoading.set(false);
        this.currencyLoadFailed.set(true);
      },
    });
  }

  onTenantNameChange(value: string): void {
    if (!this.slugEdited) {
      this.slug = value.toLowerCase().trim().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
    }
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

  submit(): void {
    this.busy.set(true);
    this.error.set('');
    this.showSignIn.set(false);
    this.auth.register({
      tenantName: this.tenantName.trim(),
      slug: this.slug.trim(),
      companyCode: this.companyCode.trim(),
      legalName: this.legalName.trim(),
      functionalCurrencyCode: this.currencyCode,
      ownerDisplayName: this.ownerDisplayName.trim(),
      email: this.email.trim(),
      password: this.password,
    }).subscribe({
      next: () => {
        this.notifications.success('Your workspace was created successfully.');
        void this.router.navigate(['/dashboard']);
      },
      error: error => {
        const result = registrationError(error);
        this.error.set('');
        this.notifications.error(result.message);
        this.showSignIn.set(result.showSignIn);
        this.busy.set(false);
      },
    });
  }
}
