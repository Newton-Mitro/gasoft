import { Component, signal, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { AuthService } from '../../../../core/auth.service';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { NotificationService } from '../../../../shared/services/notification.service';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { appBrandingConfig } from '../../../../app-branding.config';
import { ThemeService } from '../../../../shared/theme/theme.service';

@Component({
  selector: 'app-forgot-password-page',
  imports: [FormsModule, RouterLink, FieldValidationDirective, InputComponent],
  styles: [`
    .auth-page { grid-template-columns: minmax(0, 1.05fr) minmax(420px, .95fr); background: var(--app-bg); }
    .auth-brand { position: relative; isolation: isolate; overflow: hidden; background: radial-gradient(ellipse at 84% 86%, color-mix(in srgb, var(--accent) 32%, transparent), transparent 43%), linear-gradient(145deg, var(--accent-dark), color-mix(in srgb, var(--accent-dark) 84%, #06120d)); }
    .auth-brand::before { position: absolute; right: -120px; bottom: 8px; width: 350px; aspect-ratio: 1; border: 1px solid color-mix(in srgb, #fff 16%, transparent); border-radius: 50%; box-shadow: 0 0 0 24px color-mix(in srgb, #fff 5%, transparent), 0 0 0 48px color-mix(in srgb, #fff 3%, transparent); content: ''; pointer-events: none; }
    .auth-brand > * { position: relative; z-index: 1; }
    .auth-brand .brand { color: #fff; background: none; font-size: 18px; letter-spacing: -.5px; text-decoration: none; }
    .brand-copy { max-width: 460px; margin: auto 0 0; padding: 38px 0 0; }
    .brand-copy .eyebrow { margin-bottom: 17px; color: color-mix(in srgb, #f7f5e9 78%, var(--accent) 22%); font-size: 10px; font-weight: 800; letter-spacing: .17em; }
    .brand-copy h1 { margin: 0; color: #fff; font: 700 clamp(40px, 4.7vw, 58px) / 1.02 Manrope, sans-serif; letter-spacing: -.065em; }
    .brand-copy h1 em { color: color-mix(in srgb, #f7f5e9 82%, var(--accent) 18%); font-style: normal; }
    .brand-copy > p:last-child { max-width: 360px; margin: 19px 0 0; color: color-mix(in srgb, #f7f5e9 76%, var(--accent) 24%); font-size: 14px; line-height: 1.75; }
    .brand-art { position: relative; height: 165px; margin-top: 21px; }
    .art-disc { position: absolute; top: 12px; left: 9%; width: 132px; aspect-ratio: 1; border: 1px solid color-mix(in srgb, #fff 18%, transparent); border-radius: 50%; box-shadow: 0 0 0 20px color-mix(in srgb, #fff 5%, transparent), 0 0 0 42px color-mix(in srgb, #fff 3%, transparent); }
    .art-ticket { position: absolute; z-index: 1; top: 7px; right: 12%; display: grid; width: min(270px, 72%); gap: 10px; padding: 18px; transform: rotate(-5deg); border: 1px solid color-mix(in srgb, var(--accent) 22%, #fff); border-radius: 4px; background: color-mix(in srgb, var(--surface) 20%, #fff 80%); color: var(--accent-dark); box-shadow: 0 22px 45px rgb(0 0 0 / 20%); }
    .art-ticket span, .art-ticket small { color: color-mix(in srgb, var(--accent-dark) 70%, #78847c 30%); font-size: 8px; font-weight: 800; letter-spacing: .12em; }
    .art-ticket strong { color: var(--accent-dark); font: 600 20px Georgia, 'Times New Roman', serif; letter-spacing: -.5px; }
    .art-ticket small { padding-top: 10px; border-top: 1px dashed color-mix(in srgb, var(--accent-dark) 24%, #fff); }
    .art-spark { position: absolute; bottom: 0; left: 22%; color: color-mix(in srgb, #f7f5e9 78%, var(--accent) 22%); font-size: 34px; }
    .brand-foot { color: color-mix(in srgb, #f7f5e9 65%, var(--accent) 35%); font-size: 11px; }

    .auth-form-wrap { position: relative; padding: 30px clamp(32px, 6vw, 88px); background: radial-gradient(ellipse at 82% 9%, color-mix(in srgb, var(--accent-soft) 58%, transparent), transparent 43%), var(--app-bg); }
    .appearance-menu { position: absolute; top: 24px; right: 28px; z-index: 5; }
    .appearance-menu > summary { display: grid; width: 42px; height: 42px; place-items: center; border: 1px solid var(--border); border-radius: 11px; background: var(--surface); color: var(--text-strong); box-shadow: var(--surface-shadow); cursor: pointer; list-style: none; }
    .appearance-menu > summary::-webkit-details-marker { display: none; }
    .appearance-menu > summary:focus-visible, .appearance-popover select:focus-visible { outline: 3px solid color-mix(in srgb, var(--focus-color) 35%, transparent); outline-offset: 2px; }
    .appearance-menu svg { width: 19px; height: 19px; }
    .appearance-popover { position: absolute; top: calc(100% + 9px); right: 0; display: grid; width: 230px; gap: 12px; padding: 15px; border: 1px solid var(--border); border-radius: 12px; background: var(--surface); color: var(--text-strong); box-shadow: var(--surface-shadow), 0 12px 30px rgb(15 23 42 / 12%); }
    .appearance-popover > p { margin: 0; font-size: 13px; font-weight: 700; }
    .appearance-popover label { display: grid; gap: 6px; color: var(--text-muted); font-size: 11px; font-weight: 600; }
    .appearance-popover select { width: 100%; min-height: 36px; padding: 0 9px; border: 1px solid var(--border); border-radius: 8px; background: var(--surface); color: var(--text-strong); font: inherit; font-size: 12px; }
    .auth-card { width: min(100%, 410px); }
    .auth-step { margin: 0 0 32px; color: var(--text-muted); font-size: 10px; font-weight: 700; letter-spacing: .1em; }
    .auth-step span { color: var(--accent-text); }
    .auth-card > .eyebrow { font-size: 10px; font-weight: 800; letter-spacing: .15em; }
    .auth-card h2 { font: 700 clamp(32px, 3.8vw, 40px) / 1.08 Manrope, sans-serif; letter-spacing: -.055em; }
    .auth-intro { margin: 13px 0 27px; color: var(--text-muted); font-size: 13px; line-height: 1.6; }
    .auth-card > label { margin-bottom: 8px; font-size: 11px; font-weight: 700; }
    .auth-card input { height: 49px; border-radius: 8px; }
    .auth-card .button.primary.full { min-height: 50px; margin-top: 4px; border-radius: 9px; font-size: 12px; font-weight: 700; }
    .auth-card .auth-switch { margin-top: 18px; padding-top: 17px; border-top: 1px solid var(--border); font-size: 11px; }
    .auth-card .auth-switch a { color: var(--accent-text); font-weight: 750; text-decoration: none; }
    .auth-card .auth-switch a:hover { text-decoration: underline; text-underline-offset: 3px; }

    @media (max-width: 850px) {
      .auth-page { grid-template-columns: minmax(0, 1fr); }
      .auth-brand { min-height: 220px; padding: 23px 7%; }
      .brand-copy { margin: 27px 0 15px; padding: 0; }
      .brand-copy h1 { font-size: 31px; }
      .brand-copy > p:last-child { margin-bottom: 0; font-size: 12px; }
      .brand-art, .brand-foot { display: none; }
      .auth-form-wrap { min-height: auto; padding: 38px 24px 50px; }
      .auth-card h2 { font-size: 32px; }
    }

    @media (max-width: 500px) {
      .auth-brand { min-height: 190px; }
      .brand-copy { margin-top: 24px; }
      .brand-copy h1 { font-size: 27px; }
      .auth-card h2 { font-size: 28px; }
    }
  `],
  template: `
    <main class="auth-page">
      <section class="auth-brand">
        <a class="brand" routerLink="/login"><img class="brand-logo" src="/logo.png" [alt]="appName + ' logo'" /> {{ appName }}</a>
        <div class="brand-copy">
          <p class="eyebrow">ACCOUNT RECOVERY</p>
          <h1>Back to business,<br /><em>securely.</em></h1>
          <p>We’ll send a one-time password reset link if the account matches your workspace.</p>
        </div>
        <div class="brand-art" aria-hidden="true">
          <div class="art-disc"></div>
          <div class="art-ticket">
            <span>ACCOUNT RECOVERY</span>
            <strong>Access, restored</strong>
            <small>ONE-TIME RESET LINK</small>
          </div>
          <div class="art-spark">✳</div>
        </div>
        <span class="brand-foot">Secure workspace for your business</span>
      </section>
      <section class="auth-form-wrap forgot-wrap">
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
        <form class="auth-card" (ngSubmit)="submit()">
          <div class="auth-step"><span>01</span> / 01</div>
          <p class="eyebrow">ACCOUNT RECOVERY</p>
          <h2>Forgot your password?</h2>
          <p class="auth-intro">Enter the email linked to your account.</p>
          @if (error()) { <div class="alert error" role="alert">{{ error() }}</div> }
          @if (sent()) {
            <div class="alert success" role="status" aria-live="polite">
              If an account matches those details, a password reset link will be sent shortly. Check your inbox.
            </div>
          } @else {
            <label>Email address
              <app-input name="email" type="email" [(ngModel)]="email" autocomplete="email" required />
            </label>
            <button class="button primary full" [disabled]="busy()">{{ busy() ? 'Sending…' : 'Send reset link' }} <span>→</span></button>
          }
          <p class="auth-switch"><a routerLink="/login">Back to sign in</a></p>
        </form>
      </section>
    </main>
  `,
})
export class ForgotPasswordPage {
  readonly notifications = inject(NotificationService);
  readonly theme = inject(ThemeService);
  readonly appName = appBrandingConfig.appName;
  readonly busy = signal(false);
  readonly sent = signal(false);
  readonly error = signal('');
  email = '';

  constructor(private readonly auth: AuthService) {}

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
    this.auth.requestPasswordReset(this.email.trim()).subscribe({
      next: () => {
        this.sent.set(true);
        this.notifications.success('If an account matches those details, a reset link will be sent shortly.');
        this.busy.set(false);
      },
      error: error => {
        this.error.set('');
        this.notifications.error(errorMessage(error, 'Could not request a password reset. Please try again.'));
        this.busy.set(false);
      },
    });
  }
}
