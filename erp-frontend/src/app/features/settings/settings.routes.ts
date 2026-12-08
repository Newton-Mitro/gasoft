import { Routes } from '@angular/router';
import { TAX_JURISDICTIONS_ROUTES } from './tax-jurisdictions/tax-jurisdictions.routes';
import { TAX_CODES_ROUTES } from './tax-codes/tax-codes.routes';
import { TAX_REGISTRATIONS_ROUTES } from './tax-registrations/tax-registrations.routes';
import { COMPANY_ROUTES } from './company/company.routes';
import { AUDIT_HISTORY_ROUTES } from './audit-history/audit-history.routes';
import { USERS_ROUTES } from './users/users.routes';
import { adminGuard } from '../../core/auth.guard';

export const SETTINGS_ROUTES: Routes = [
  {
    path: 'settings/license',
    loadComponent: () =>
      import('./license/license-billing-page/license-billing.page').then(
        module => module.LicenseBillingPageComponent,
      ),
    canActivate: [adminGuard],
    data: { page: 'license-billing' },
  },
  {
    path: 'settings/pos-register',
    loadComponent: () =>
      import('./pos-register-settings-page/pos-register-settings.page').then(
        module => module.PosRegisterSettingsPageComponent,
      ),
    canActivate: [adminGuard],
    data: { page: 'pos-register-settings' },
  },
  {
    path: 'settings/backup-restore',
    loadComponent: () =>
      import('./backup-restore-page/backup-restore.page').then(
        (module) => module.BackupRestorePageComponent,
      ),
    canActivate: [adminGuard],
    data: { page: 'backup-restore' },
  },
  {
    path: 'settings/email',
    loadComponent: () =>
      import('./email-configuration-page/email-configuration.page').then(
        (module) => module.EmailConfigurationPageComponent,
      ),
    data: { page: 'email-configuration' },
  },
  {
    path: 'settings/notifications',
    loadComponent: () =>
      import('./notification-settings-page/notification-settings.page').then(
        (module) => module.NotificationSettingsPageComponent,
      ),
    data: { page: 'notification-settings' },
  },
  ...TAX_JURISDICTIONS_ROUTES,
  ...TAX_CODES_ROUTES,
  ...TAX_REGISTRATIONS_ROUTES,
  ...COMPANY_ROUTES,
  ...AUDIT_HISTORY_ROUTES,
  ...USERS_ROUTES,
];
