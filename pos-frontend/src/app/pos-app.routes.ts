import { Routes } from '@angular/router';
import { posSessionGuard } from './core/pos-session.guard';
import { PosLoginPage } from './features/login/pos-login.page';
import { CounterPage } from './features/counter/counter.page';

export const routes: Routes = [
  { path: 'login', component: PosLoginPage },
  { path: '', component: CounterPage, canActivate: [posSessionGuard] },
  { path: '**', redirectTo: '' },
];
