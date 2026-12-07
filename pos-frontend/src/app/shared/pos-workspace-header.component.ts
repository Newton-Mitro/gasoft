import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { PosAuthService } from '../core/pos-auth.service';
import { PosThemeService } from '../core/pos-theme.service';
import { PosApplicationSwitcherComponent } from './pos-application-switcher.component';

@Component({
  selector: 'pos-workspace-header',
  imports: [FormsModule, RouterLink, RouterLinkActive, PosApplicationSwitcherComponent],
  template: `
    <header class="topbar">
      <a class="brand" routerLink="/" aria-label="Finora Counter home">
        <img class="brand-logo" src="/logo.png" alt="" />
        <span class="brand-copy"><small>FINORA</small><strong>counter</strong></span>
      </a>
      <nav class="workspace-nav" aria-label="POS pages">
        <a routerLink="/" routerLinkActive="nav-active" [routerLinkActiveOptions]="{ exact: true }">Register</a>
        <a routerLink="/customers" routerLinkActive="nav-active">Customers</a>
        <a routerLink="/sales-invoices" routerLinkActive="nav-active">Sales invoices</a>
        @if (isAdministrator) {
          <a routerLink="/store-orders" routerLinkActive="nav-active">Store orders</a>
        }
      </nav>
      <div class="topbar-actions">
        <pos-app-switcher />
        <details class="theme-menu">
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
        <div class="cashier-profile">
          <span class="cashier-avatar" aria-hidden="true">C</span>
          <span class="cashier-details"><small>CASHIER SESSION</small><strong>Cashier</strong></span>
          <span class="profile-divider" aria-hidden="true"></span>
          <button class="sign-out" type="button" (click)="signOut()">Exit <span aria-hidden="true">↗</span></button>
        </div>
      </div>
    </header>
  `,
})
export class PosWorkspaceHeaderComponent {
  private readonly auth = inject(PosAuthService);
  private readonly router = inject(Router);
  readonly theme = inject(PosThemeService);
  readonly isAdministrator = this.auth.isAdministrator();

  setThemeMode(value: string): void {
    if (value === 'light' || value === 'dark' || value === 'system')
      this.theme.setMode(value);
  }

  setThemeColor(value: string): void {
    const color = this.theme.colors.find(option => option.id === value);
    if (color) this.theme.setColor(color.id);
  }

  signOut(): void {
    this.auth.logout();
    void this.router.navigate(['/login']);
  }
}
