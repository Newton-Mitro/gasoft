import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideHotToastConfig } from '@ngxpert/hot-toast';
import { CommerceApp } from './app/commerce-app';
import { authInterceptor } from './app/core/auth.interceptor';

bootstrapApplication(CommerceApp, {
  providers: [
    provideHttpClient(withInterceptors([authInterceptor])),
    provideHotToastConfig({ position: 'top-right', duration: 4000, dismissible: true }),
  ],
}).catch(error => console.error(error));
