import { provideHttpClient, withFetch, withXsrfConfiguration } from '@angular/common/http';
import { ApplicationConfig, inject, isDevMode, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { routes } from './app.routes';
import { Auth } from './core/auth';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    // Same-origin cookies; Angular echoes the chamberq.xsrf cookie as a header on every state-changing request.
    // The name is app-specific so other apps on the same host (e.g. Laravel's XSRF-TOKEN) can't overwrite it.
    provideHttpClient(withFetch(), withXsrfConfiguration({ cookieName: 'chamberq.xsrf', headerName: 'X-XSRF-TOKEN' })),
    provideAppInitializer(() => inject(Auth).refresh()),
    // sw-custom.js wraps Angular's worker and adds push acknowledgements.
    provideServiceWorker('sw-custom.js', { enabled: !isDevMode(), registrationStrategy: 'registerWhenStable:5000' }),
  ],
};
