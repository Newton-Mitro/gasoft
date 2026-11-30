import { ChangeDetectorRef, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../../core/auth.service';
import { errorMessage } from '../../../shared/utils/page-utils';
import { NotificationService } from '../../../shared/services/notification.service';
import {
  CompanyService,
  TenantBackupRestoreResult,
} from '../company/company.service';

@Component({
  selector: 'app-backup-restore-page',
  imports: [FormsModule],
  templateUrl: './backup-restore.page.html',
  styleUrls: [
    '../../../shared/styles/feature-page.css',
    './backup-restore.page.css',
  ],
})
export class BackupRestorePageComponent {
  readonly auth = inject(AuthService);
  readonly notifications = inject(NotificationService);

  backupExporting = false;
  restoringBackup = false;
  selectedBackupFile: File | null = null;
  restoreWorkspaceName = '';
  restoreError = '';

  constructor(
    private readonly companies: CompanyService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  async exportTenantBackup(): Promise<void> {
    if (this.backupExporting) return;
    const confirmed = await this.notifications.confirm({
      title: 'Download workspace backup?',
      text: 'This ZIP contains sensitive workspace and financial data. Store it securely.',
      confirmButtonText: 'Download backup',
      icon: 'warning',
    });
    if (!confirmed) return;

    this.backupExporting = true;
    this.companies.exportTenantBackup().subscribe({
      next: archive => {
        const url = URL.createObjectURL(archive);
        const link = document.createElement('a');
        link.href = url;
        link.download = `workspace-backup-${this.auth.workspaceSlug() || 'workspace'}-${new Date().toISOString().slice(0, 10)}.zip`;
        link.click();
        window.setTimeout(() => URL.revokeObjectURL(url), 1000);
        this.backupExporting = false;
        this.notifications.success('Workspace backup downloaded.');
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.backupExporting = false;
        this.notifications.error(errorMessage(error, 'Could not download the workspace backup.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  onBackupFileSelected(event: Event): void {
    const input = event.currentTarget as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    input.value = '';
    this.restoreError = '';
    if (!file) return;
    if (!file.name.toLowerCase().endsWith('.zip') || file.size > 50 * 1024 * 1024) {
      this.selectedBackupFile = null;
      this.restoreError = 'Choose a ZIP backup no larger than 50 MB.';
      return;
    }

    this.selectedBackupFile = file;
  }

  async restoreTenantBackup(): Promise<void> {
    const file = this.selectedBackupFile;
    const workspaceName = this.restoreWorkspaceName.trim();
    if (!file || !workspaceName || workspaceName.length > 200 || this.restoringBackup) {
      this.restoreError = 'Choose a backup file and enter a workspace name (up to 200 characters).';
      return;
    }

    const confirmed = await this.notifications.confirm({
      title: 'Restore as a new workspace?',
      text: 'This creates a separate copy; your current workspace will not be overwritten. Credentials, memberships, audit history, logos, receipts, and email settings are not copied.',
      confirmButtonText: 'Create workspace copy',
      icon: 'warning',
    });
    if (!confirmed) return;

    this.restoringBackup = true;
    this.restoreError = '';
    this.companies.restoreTenantBackup(file, workspaceName).subscribe({
      next: async (result: TenantBackupRestoreResult) => {
        this.restoringBackup = false;
        this.auth.switchWorkspace(
          result.accessToken,
          result.tenantId,
          result.companyId,
          result.workspaceSlug,
        );
        await this.notifications.successDialog(
          `${result.tenantName} was restored as a new workspace. Opening it now.`,
        );
        window.location.assign('/dashboard');
      },
      error: error => {
        this.restoringBackup = false;
        this.restoreError = errorMessage(error, 'Could not restore the workspace backup.');
        this.changeDetector.markForCheck();
      },
    });
  }
}
