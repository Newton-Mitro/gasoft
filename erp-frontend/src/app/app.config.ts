import {
  ApplicationConfig,
  DOCUMENT,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding, withInMemoryScrolling } from '@angular/router';
import { provideHotToastConfig } from '@ngxpert/hot-toast';
import { catchError, of, tap } from 'rxjs';
import { routes } from './app.routes';
import { authInterceptor } from './core/auth.interceptor';
import { validationInterceptor } from './core/validation.interceptor';
import { appBrandingConfig } from './app-branding.config';
import { ThemeService } from './shared/theme/theme.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding(), withInMemoryScrolling({ scrollPositionRestoration: 'top' })),
    provideHttpClient(withInterceptors([authInterceptor, validationInterceptor])),
    provideHotToastConfig({ position: 'top-right', duration: 4000, dismissible: true }),
    provideAppInitializer(() => {
      const http = inject(HttpClient);
      const document = inject(DOCUMENT);
      inject(ThemeService);
      return http.get<{
        appName: string;
        commerceAppUrl?: string;
      }>('/api/v1/public/app-config').pipe(
        tap((config) => {
          const appName = config.appName?.trim() || 'Finora';
          appBrandingConfig.appName = appName;
          appBrandingConfig.commerceAppUrl =
            config.commerceAppUrl?.trim() || appBrandingConfig.commerceAppUrl;
          document.title = `${appName} — Finance workspace`;
        }),
        catchError(() => of(null)),
      );
    }),
  ],
};
