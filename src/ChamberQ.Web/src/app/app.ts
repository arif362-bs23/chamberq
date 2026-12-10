import { Component, computed, effect, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Auth } from './core/auth';
import { NotificationCenter } from './core/notification-center';
import { Pwa } from './core/pwa';
import { QueueHub } from './core/queue-hub';
import { Icon } from './shell/icon';
import { Logo } from './shell/logo';
import { NotificationBell } from './shell/notification-bell';
import { UserMenu } from './shell/user-menu';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, NotificationBell, UserMenu, Logo, Icon],
  template: `
    <header class="topbar">
      @if (pwa.updateReady()) {
        <div class="banner info" role="status">
          <span>A new version of ChamberQ is ready.</span>
          <button type="button" (click)="pwa.applyUpdate()"><app-icon name="refresh" [size]="16" /> Reload now</button>
        </div>
      }
      @if (!pwa.online()) {
        <div class="banner warn" role="status">
          <app-icon name="wifiOff" [size]="18" />
          <span>You're offline. Times shown are from your last connection and will update when you're back online.</span>
        </div>
      }
      <div class="topbar-inner">
        <a class="brand-link" [routerLink]="auth.homeFor()" aria-label="ChamberQ home"><app-logo [size]="34" /></a>
        @if (pwa.canInstall()) {
          <button type="button" class="ghost install" (click)="pwa.install()" title="Install ChamberQ on this device">
            <app-icon name="download" [size]="18" /><span class="install-label">Install app</span>
          </button>
        }
        @if (auth.session().authenticated && !auth.session().mustChangePassword) {
          <app-notification-bell />
        }
        @if (auth.session().authenticated) {
          <app-user-menu (signOut)="logout()" />
        } @else {
          <nav class="public-nav" aria-label="ChamberQ">
            <a routerLink="/pricing" routerLinkActive="active">Pricing</a>
            <a routerLink="/login" routerLinkActive="active">Sign in</a>
            <a class="btn primary" routerLink="/signup">Start free trial</a>
          </nav>
        }
      </div>
    </header>
    <main class="page" id="main"><router-outlet /></main>
  `,
})
export class App {
  readonly auth = inject(Auth);
  readonly pwa = inject(Pwa);
  private readonly hub = inject(QueueHub);
  private readonly notifications = inject(NotificationCenter);
  private readonly router = inject(Router);

  constructor() {
    // Signed in (with a usable password): connect the hub and load the bell. Otherwise drop both.
    const ready = computed(() => this.auth.session().authenticated && !this.auth.session().mustChangePassword);
    effect(() => {
      if (ready()) void this.notifications.start();
      else this.notifications.stop();
    });
  }

  async logout() {
    await this.hub.stop();
    await this.auth.logout();
    await this.router.navigateByUrl('/login');
  }
}
