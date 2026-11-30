import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { PosAuthService } from './pos-auth.service';

export const posSessionGuard: CanActivateFn = () => {
  const auth = inject(PosAuthService);
  const token = auth.token();
  if (token && !isExpired(token) && auth.companyId()) return true;
  if (token) auth.logout();
  return inject(Router).createUrlTree(['/login'], {
    queryParams: { reason: 'session-expired' },
  });
};

function isExpired(token: string): boolean {
  try {
    const payloadPart = token.split('.')[1];
    if (!payloadPart) return true;
    const base64 = payloadPart.replace(/-/g, '+').replace(/_/g, '/');
    const payload = JSON.parse(atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '='))) as {
      exp?: number;
    };
    return typeof payload.exp !== 'number' || payload.exp * 1000 <= Date.now();
  } catch {
    return true;
  }
}
