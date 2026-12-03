import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { PosAuthService } from './pos-auth.service';

export const posAdminGuard: CanActivateFn = () =>
  inject(PosAuthService).isAdministrator() ? true : inject(Router).createUrlTree(['/']);
