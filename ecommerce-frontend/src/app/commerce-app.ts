import { ChangeDetectorRef, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HotToastService } from '@ngxpert/hot-toast';
import { AuthService, Workspace } from './core/auth.service';
import { apiErrorMessage } from './core/api-error';
import { CommerceDashboard } from './features/dashboard/commerce-dashboard';
import { CommerceStorefront } from './features/storefront/commerce-storefront';

@Component({
  selector: 'commerce-root',
  imports: [FormsModule, CommerceDashboard, CommerceStorefront],
  templateUrl: './commerce-app.html',
})
export class CommerceApp {
  readonly auth = inject(AuthService);
  private readonly toast = inject(HotToastService);
  private readonly changeDetector = inject(ChangeDetectorRef);
  readonly currentYear = new Date().getFullYear();
  readonly publicRoute = resolvePublicRoute();
  email = '';
  password = '';
  workspaces: Workspace[] = [];
  selectedTenantId = 0;
  errorMessage = '';
  busy = false;
  workspaceStep = false;

  findWorkspaces(): void {
    this.errorMessage = '';
    this.busy = true;
    this.auth.getWorkspaces(this.email.trim(), this.password).subscribe({
      next: workspaces => {
        this.workspaces = workspaces;
        if (workspaces.length === 0) {
          this.errorMessage = 'No workspaces are available for this account.';
        } else if (workspaces.length === 1) {
          this.signIn(workspaces[0].tenantId);
        } else {
          this.selectedTenantId = workspaces[0].tenantId;
          this.workspaceStep = true;
          this.busy = false;
        }
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.errorMessage = apiErrorMessage(error, 'Could not find workspaces. Check your email and password.');
        this.busy = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  signIn(tenantId = this.selectedTenantId): void {
    if (!tenantId) return;
    this.errorMessage = '';
    this.busy = true;
    this.auth.signIn(this.email.trim(), this.password, tenantId).subscribe({
      next: () => {
        this.busy = false;
        this.toast.success('Signed in to your workspace.');
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.errorMessage = apiErrorMessage(error, 'Sign-in failed. Please try again.');
        this.busy = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  backToEmail(): void {
    this.workspaceStep = false;
    this.workspaces = [];
    this.selectedTenantId = 0;
  }
}

function resolvePublicRoute(): { slug: string; orderNumber: string | null } | null {
  const segments = window.location.pathname.split('/').filter(Boolean);
  if (segments[0] !== 'shop' || !segments[1]) return null;
  return {
    slug: segments[1],
    orderNumber: segments[2] === 'order' && segments[3] ? segments[3] : null,
  };
}
