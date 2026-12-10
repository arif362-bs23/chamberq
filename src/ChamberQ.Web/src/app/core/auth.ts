import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Api } from './api';
import { SessionInfo } from './models';

const SIGNED_OUT: SessionInfo = {
  authenticated: false, userId: null, name: null, roles: [], needsProfile: false, photoVersion: null, canChangePassword: false,
  mustChangePassword: false,
};

@Injectable({ providedIn: 'root' })
export class Auth {
  private readonly api = inject(Api);
  readonly session = signal<SessionInfo>(SIGNED_OUT);
  readonly isPatient = computed(() => this.session().roles.includes('Patient'));
  readonly isStaff = computed(() => this.session().roles.some((r) => r === 'Doctor' || r === 'Assistant'));
  readonly isAdmin = computed(() => this.session().roles.includes('OrgAdmin'));
  readonly isPlatform = computed(() => this.session().roles.includes('PlatformAdmin'));
  readonly isDoctor = computed(() => this.session().roles.includes('Doctor'));

  /** Also refreshes the XSRF cookie; called once at start-up. */
  async refresh(): Promise<void> {
    try {
      this.session.set(await this.api.session());
    } catch {
      this.session.set(SIGNED_OUT);
    }
  }

  set(info: SessionInfo) { this.session.set(info); }

  async logout(): Promise<void> {
    await this.api.logout().catch(() => undefined);
    this.session.set(SIGNED_OUT);
  }

  homeFor(info = this.session()): string {
    if (!info.authenticated) return '/login';
    if (info.mustChangePassword) return '/account/password';
    if (info.roles.includes('Patient')) return '/patient';
    if (info.roles.includes('PlatformAdmin')) return '/platform';
    // A solo doctor is both their own admin and a doctor: the console comes first.
    if (info.roles.includes('Doctor') || info.roles.includes('Assistant')) return '/chamber';
    if (info.roles.includes('OrgAdmin')) return '/admin';
    return '/login';
  }
}

/** Builds a guard: signed in, not holding a temporary password, and allowed by the role check. */
function requireAccess(allowed: (auth: Auth) => boolean): CanActivateFn {
  return () => {
    const auth = inject(Auth);
    const session = auth.session();
    const ok = session.authenticated && !session.mustChangePassword && allowed(auth);
    return ok || inject(Router).parseUrl(auth.homeFor());
  };
}

export const patientGuard = requireAccess((a) => a.isPatient());
export const staffGuard = requireAccess((a) => a.isStaff());
export const adminGuard = requireAccess((a) => a.isAdmin());
export const signedInGuard = requireAccess(() => true);
export const platformGuard = requireAccess((a) => a.isPlatform());

/** Pages for signed-out visitors (pricing, sign-up): signed-in users go home instead. */
export const signedOutGuard: CanActivateFn = () => {
  const auth = inject(Auth);
  return !auth.session().authenticated || inject(Router).parseUrl(auth.homeFor());
};

export const passwordGuard: CanActivateFn = () => {
  const auth = inject(Auth);
  return auth.session().canChangePassword || inject(Router).parseUrl(auth.homeFor());
};

export const homeRedirect: CanActivateFn = () => inject(Router).parseUrl(inject(Auth).homeFor());
