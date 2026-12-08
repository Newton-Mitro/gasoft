import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';
import { AdminDashboardComponent } from './features/admin-dashboard/admin-dashboard.component';
import { LicensePaymentsComponent } from './features/license-payments/license-payments.component';
import { LoginComponent } from './features/login/login.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent },
  { path: '', component: AdminDashboardComponent, canActivate: [authGuard], data: { page: 'overview' } },
  { path: 'workspaces', component: AdminDashboardComponent, canActivate: [authGuard], data: { page: 'workspaces' } },
  { path: 'plans', component: AdminDashboardComponent, canActivate: [authGuard], data: { page: 'plans' } },
  { path: 'payments', component: LicensePaymentsComponent, canActivate: [authGuard] },
  { path: '**', redirectTo: '' },
];
