import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService, WorkspaceOption } from '../../core/auth.service';
import { AppearanceControlComponent } from '../../shared/appearance-control/appearance-control.component';
import { LicenseApplicationSwitcherComponent } from '../../shared/application-switcher.component';

@Component({
  standalone: true,
  imports: [
    AppearanceControlComponent,
    LicenseApplicationSwitcherComponent,
    FormsModule,
    RouterLink,
  ],
  template: `
    <main class="login-layout">
      <license-appearance-control />
      <license-app-switcher />
      <section class="login-aside">
        <a class="brand login-brand" routerLink="/" aria-label="Finora License Console home">
          <img class="brand-mark" src="/logo.png" alt="" />
          <span>Finora <small>LICENSE CONSOLE</small></span>
        </a>
        <div class="login-message">
          <p class="eyebrow">PLATFORM OPERATIONS</p>
          <h1>Clear oversight.<br /><span>Confident growth.</span></h1>
          <p>Manage workspace plans, licensing terms, and usage from one secure console.</p>
        </div>
        <p class="login-aside-foot">For authorized Finora platform administrators</p>
      </section>
      <section class="login-main">
        <form class="login-card" (ngSubmit)="continue()">
          <p class="eyebrow">{{ workspaces() ? 'SELECT WORKSPACE' : 'SECURE SIGN IN' }}</p>
          <h2>{{ workspaces() ? 'Choose a workspace' : 'Welcome back' }}</h2>
          <p class="login-intro">
            {{ workspaces()
              ? 'Select an active workspace membership to continue.'
              : 'Sign in with your platform administrator account.' }}
          </p>

          @if (error()) {
            <div class="alert error" role="alert">{{ error() }}</div>
          }

          @if (!workspaces()) {
            <label for="email">Email address</label>
            <input id="email" name="email" type="email" [(ngModel)]="email" autocomplete="username" required />
            <label for="password">Password</label>
            <input id="password" name="password" type="password" [(ngModel)]="password" autocomplete="current-password" required />
            <button class="button button-primary login-submit" [disabled]="busy()">
              {{ busy() ? 'Checking account…' : 'Continue securely' }}
            </button>
          } @else {
            <div class="workspace-list" role="radiogroup" aria-label="Available workspaces">
              @for (workspace of workspaces() ?? []; track workspace.tenantId) {
                <label class="workspace-option" [class.selected]="selectedTenantId() === workspace.tenantId">
                  <input
                    type="radio"
                    name="workspace"
                    [checked]="selectedTenantId() === workspace.tenantId"
                    (change)="selectedTenantId.set(workspace.tenantId)"
                  />
                  <span class="workspace-avatar" aria-hidden="true">{{ workspace.name.charAt(0).toUpperCase() }}</span>
                  <span class="workspace-name">{{ workspace.name }}</span>
                  <span class="workspace-check" aria-hidden="true">✓</span>
                </label>
              }
            </div>
            <button class="button button-primary login-submit" [disabled]="busy() || selectedTenantId() === null">
              {{ busy() ? 'Opening workspace…' : 'Continue' }}
            </button>
            <button type="button" class="button button-quiet change-account" [disabled]="busy()" (click)="changeAccount()">
              Use a different account
            </button>
          }
          <p class="login-security"><span aria-hidden="true">◆</span> Access is restricted to authorized administrators.</p>
        </form>
      </section>
    </main>
  `,
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  email = '';
  password = '';
  workspaces = signal<WorkspaceOption[] | null>(null);
  selectedTenantId = signal<number | null>(null);
  busy = signal(false);
  error = signal('');

  constructor() {
    if (this.route.snapshot.queryParamMap.get('reason') === 'session-expired') {
      this.error.set('Your session expired. Please sign in again.');
    }
  }

  continue(): void {
    const workspaces = this.workspaces();
    if (workspaces) {
      const tenantId = this.selectedTenantId();
      if (tenantId !== null) this.openWorkspace(tenantId);
      return;
    }

    this.busy.set(true);
    this.error.set('');
    this.auth.getSignInWorkspaces(this.email.trim(), this.password).subscribe({
      next: workspaces => {
        this.workspaces.set(workspaces);
        this.selectedTenantId.set(workspaces.length === 1 ? workspaces[0].tenantId : null);
        if (workspaces.length === 1) this.openWorkspace(workspaces[0].tenantId);
        else this.busy.set(false);
      },
      error: error => {
        this.error.set(error instanceof HttpErrorResponse && error.status === 401
          ? 'Email or password was not recognized.'
          : 'Unable to reach the sign-in service. Try again shortly.');
        this.busy.set(false);
      },
    });
  }

  changeAccount(): void {
    this.workspaces.set(null);
    this.selectedTenantId.set(null);
    this.password = '';
    this.error.set('');
  }

  private openWorkspace(tenantId: number): void {
    this.busy.set(true);
    this.error.set('');
    this.auth.login(this.email.trim(), this.password, tenantId).subscribe({
      next: () => {
        this.password = '';
        void this.router.navigateByUrl('/');
      },
      error: error => {
        this.error.set(error instanceof HttpErrorResponse && error.status === 401
          ? 'Could not open that workspace. Sign in again and select an active workspace.'
          : 'Unable to sign in right now. Try again shortly.');
        this.workspaces.set(null);
        this.selectedTenantId.set(null);
        this.password = '';
        this.busy.set(false);
      },
    });
  }
}
