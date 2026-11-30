import { bootstrapApplication } from '@angular/platform-browser';
import { PosApp } from './app/pos-app';
import { posAppConfig } from './app/pos-app.config';

bootstrapApplication(PosApp, posAppConfig).catch(error => console.error(error));
