import { DatePipe } from '@angular/common';
import { Component, Input } from '@angular/core';
import { TenantLicenseSummary } from './tenant-license.service';

@Component({
  selector: 'app-tenant-license-usage',
  imports: [DatePipe],
  template: `
    <section class="panel license-usage" aria-label="Workspace license usage">
      <strong>{{ summary.planName }} · {{ summary.status }}</strong>
      @if (expiryReminder) {
        <span class="license-reminder" role="status">{{ expiryReminder }}</span>
      }
      <span>Companies: {{ summary.companyUsage }} / {{ summary.companyLimit ?? 'Unlimited' }}</span>
      <span>Active members: {{ summary.activeMemberUsage }} / {{ summary.activeMemberLimit ?? 'Unlimited' }}</span>
      @if (summary.expiresAt) {
        <span>Expires {{ summary.expiresAt | date: 'mediumDate' }}</span>
      }
      @if (summary.graceEndsAt) {
        <span>Renewal grace period ends {{ summary.graceEndsAt | date: 'mediumDate' }}</span>
      }
    </section>
  `,
  styles: `
    .license-usage {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px 18px;
      margin-bottom: 16px;
      padding: 12px 16px;
      color: var(--text-muted);
      font-size: 11px;
    }

    .license-usage strong {
      color: var(--text-strong);
      font-size: 12px;
    }

    .license-reminder {
      color: var(--error-text);
      font-weight: 650;
    }
  `,
})
export class TenantLicenseUsageComponent {
  @Input({ required: true }) summary!: TenantLicenseSummary;

  get expiryReminder(): string | null {
    const days = this.summary.daysUntilExpiry;
    if (days === null || days < 0 || days > 30) return null;
    return days === 0 ? 'Your license expires today.' : `Your license expires in ${days} days.`;
  }
}
