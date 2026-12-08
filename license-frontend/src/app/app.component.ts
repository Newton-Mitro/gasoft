import { Component, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';
import { AppearanceControlComponent } from './shared/appearance-control/appearance-control.component';
import { LicenseApplicationSwitcherComponent } from './shared/application-switcher.component';

@Component({
  selector: 'license-root',
  standalone: true,
  imports: [
    AppearanceControlComponent,
    LicenseApplicationSwitcherComponent,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
  ],
  template: `
    @if (auth.isAuthenticated()) {
      <div class="app-shell">
        <aside class="sidebar">
          <a class="brand" routerLink="/">
            <img class="brand-mark" src="/logo.png" alt="" />
            <span>Finora <small>LICENSE CONSOLE</small></span>
          </a>
          <div class="sidebar-label">PLATFORM</div>
          <nav aria-label="Platform navigation">
            <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">
              <span class="nav-icon" aria-hidden="true">▦</span> Overview
            </a>
            <a routerLink="/workspaces" routerLinkActive="active">
              <span class="nav-icon" aria-hidden="true">▣</span> Workspaces
            </a>
            <a routerLink="/payments" routerLinkActive="active">
              <span class="nav-icon" aria-hidden="true">▤</span> Payments
            </a>
            <a routerLink="/plans" routerLinkActive="active">
              <span class="nav-icon" aria-hidden="true">◇</span> Plans &amp; pricing
            </a>
          </nav>
          <div class="sidebar-foot">
            <span class="secure-mark" aria-hidden="true">●</span>
            Restricted administration
          </div>
        </aside>
        <section class="workspace">
          <header class="topbar">
            <div>
              <span class="topbar-kicker">FINORA PLATFORM</span>
              <strong>License administration</strong>
            </div>
            <div class="topbar-actions">
              <license-appearance-control />
              <license-app-switcher />
              <button type="button" class="button button-quiet" (click)="signOut()">Sign out</button>
            </div>
          </header>
          <main class="page-content"><router-outlet /></main>
        </section>
      </div>
    } @else {
      <router-outlet />
    }
  `,
})
export class AppComponent {
  readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  signOut(): void {
    this.auth.logout();
    void this.router.navigateByUrl('/login', { replaceUrl: true });
  }
}
