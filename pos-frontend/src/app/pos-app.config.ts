import {
  ApplicationConfig,
  DOCUMENT,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { provideHotToastConfig } from '@ngxpert/hot-toast';
import { catchError, of, tap } from 'rxjs';
import { routes } from './pos-app.routes';
import { posAuthInterceptor } from './core/pos-auth.interceptor';
import { posBranding } from './core/pos-branding';

export const posAppConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    provideHttpClient(withInterceptors([posAuthInterceptor])),
    provideHotToastConfig({ position: 'top-right', duration: 4000, dismissible: true }),
    provideAppInitializer(() => {
      const http = inject(HttpClient);
      const document = inject(DOCUMENT);
      return http.get<{
        appName?: string;
        mainAppUrl?: string;
        posAppUrl?: string;
        licenseAppUrl?: string;
        commerceAppUrl?: string;
      }>('/api/v1/public/app-config').pipe(
        tap(config => {
          posBranding.businessName = config.appName?.trim() || 'Finora';
          posBranding.mainAppUrl = safeOrigin(config.mainAppUrl, 'http://localhost:14200');
          posBranding.posAppUrl = safeOrigin(config.posAppUrl, 'http://localhost:14300');
          posBranding.licenseAppUrl = safeOrigin(config.licenseAppUrl, 'http://localhost:14210');
          posBranding.commerceAppUrl = safeOrigin(config.commerceAppUrl, 'http://localhost:14301');
          document.title = `${posBranding.businessName} Counter`;
        }),
        catchError(() => of(null)),
      );
    }),
  ],
};

function safeOrigin(value: string | undefined, fallback: string): string {
  try {
    const url = new URL(value ?? fallback);
    if (url.protocol !== 'http:' && url.protocol !== 'https:') return fallback;
    return url.origin;
  } catch {
    return fallback;
  }
}
