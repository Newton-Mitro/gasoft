import { HttpInterceptorFn } from '@angular/common/http';
import { inject, InjectionToken } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError, timeout } from 'rxjs';
import { AuthService } from './auth.service';
import { OptionDataCacheService } from '../shared/data/option-data-cache.service';

const DEFAULT_REQUEST_TIMEOUT_MS = 30_000;
export const AUTH_FAILURE_REDIRECT_URL = new InjectionToken<string>('AUTH_FAILURE_REDIRECT_URL');

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const optionCache = inject(OptionDataCacheService);
  const router = inject(Router);
  const redirectUrl = inject(AUTH_FAILURE_REDIRECT_URL, { optional: true });
  const token = auth.accessToken();
  if (request.method !== 'GET' && request.method !== 'HEAD') optionCache.clear();
  return next(token
    ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
    : request).pipe(
      timeout({ first: DEFAULT_REQUEST_TIMEOUT_MS, each: DEFAULT_REQUEST_TIMEOUT_MS }),
      catchError(error => {
        if (error.status === 401 && token) {
          auth.logout();
          if (redirectUrl) {
            window.location.assign(redirectUrl);
          } else {
            void router.navigate(['/login'], { queryParams: { reason: 'session-expired' } });
          }
        }
        return throwError(() => error);
      }),
    );
};
