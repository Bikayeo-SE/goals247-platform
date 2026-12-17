import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZoneChangeDetection,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { LocationStrategy } from '@angular/common';
import { loadingInterceptor } from './interceptors/loading.interceptor';
import { authInterceptor } from './interceptors/auth.interceptor';
import { absoluteUrlInterceptor } from './interceptors/absolute-url.interceptor';

import { routes } from './app.routes';
import { LocaleLocationStrategy } from './services/locale-location-strategy';
import { provideClientHydration, withEventReplay } from '@angular/platform-browser';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZoneChangeDetection(),
    provideRouter(routes),
    provideHttpClient(withFetch(), withInterceptors([absoluteUrlInterceptor, loadingInterceptor, authInterceptor])),
    { provide: LocationStrategy, useClass: LocaleLocationStrategy },
    provideClientHydration(withEventReplay()),
  ],
};
