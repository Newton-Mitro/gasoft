import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { PosAuthService } from './pos-auth.service';

export const posAuthInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(PosAuthService);
  const token = auth.token();
  const authenticatedRequest = token
    ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
    : request;

  return next(authenticatedRequest).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 &&
          token && window.location.pathname !== '/login') {
        auth.logout();
        window.location.assign('/login?reason=session-expired');
      }
      return throwError(() => error);
    }),
  );
};
