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
import { routes } from './app.routes';
import { authInterceptor } from './core/auth.interceptor';
import { validationInterceptor } from './core/validation.interceptor';
import { appBrandingConfig, safePublicBaseUrl } from './app-branding.config';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    provideHttpClient(withInterceptors([authInterceptor, validationInterceptor])),
    provideHotToastConfig({ position: 'top-right', duration: 4000, dismissible: true }),
    provideAppInitializer(() => {
      const http = inject(HttpClient);
      const document = inject(DOCUMENT);
      return http.get<{
        appName: string;
        mainAppUrl: string;
        posAppUrl: string;
      }>('/api/v1/public/app-config').pipe(
        tap((config) => {
          const appName = config.appName?.trim() || 'Finora';
          appBrandingConfig.appName = appName;
          appBrandingConfig.mainAppUrl = safePublicBaseUrl(
            config.mainAppUrl,
            'http://localhost:4200',
          );
          appBrandingConfig.posAppUrl = safePublicBaseUrl(
            config.posAppUrl,
            'http://pos.localhost:4201',
          );
          document.title = `${appName} — Finance workspace`;
        }),
        catchError(() => of(null)),
      );
    }),
  ],
};
