import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { filter } from 'rxjs';

interface InstallPromptEvent extends Event {
  prompt(): Promise<void>;
  userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>;
}

/**
 * The PWA's lifecycle in one place: a new version waiting to activate, the browser's install
 * prompt, and whether the device is online.
 */
@Injectable({ providedIn: 'root' })
export class Pwa {
  private readonly updates = inject(SwUpdate);
  readonly updateReady = signal(false);
  readonly canInstall = signal(false);
  readonly online = signal(typeof navigator === 'undefined' ? true : navigator.onLine);
  private installEvent?: InstallPromptEvent;

  constructor() {
    const destroy = inject(DestroyRef);
    if (this.updates.isEnabled) {
      const sub = this.updates.versionUpdates
        .pipe(filter((e): e is VersionReadyEvent => e.type === 'VERSION_READY'))
        .subscribe(() => this.updateReady.set(true));
      // A broken cache cannot be fixed in place: load the app fresh from the network.
      const broken = this.updates.unrecoverable.subscribe(() => location.reload());
      // Long-lived tabs (the doctor's console) still learn about new versions.
      const timer = setInterval(() => void this.updates.checkForUpdate().catch(() => undefined), 30 * 60 * 1000);
      destroy.onDestroy(() => { sub.unsubscribe(); broken.unsubscribe(); clearInterval(timer); });
    }

    const onInstallPrompt = (e: Event) => {
      e.preventDefault(); // show our own button instead of the browser's mini-bar
      this.installEvent = e as InstallPromptEvent;
      this.canInstall.set(true);
    };
    const onInstalled = () => { this.installEvent = undefined; this.canInstall.set(false); };
    const onOnline = () => this.online.set(true);
    const onOffline = () => this.online.set(false);
    window.addEventListener('beforeinstallprompt', onInstallPrompt);
    window.addEventListener('appinstalled', onInstalled);
    window.addEventListener('online', onOnline);
    window.addEventListener('offline', onOffline);
    destroy.onDestroy(() => {
      window.removeEventListener('beforeinstallprompt', onInstallPrompt);
      window.removeEventListener('appinstalled', onInstalled);
      window.removeEventListener('online', onOnline);
      window.removeEventListener('offline', onOffline);
    });
  }

  async install(): Promise<void> {
    const event = this.installEvent;
    if (!event) return;
    await event.prompt();
    await event.userChoice;
    this.installEvent = undefined;
    this.canInstall.set(false);
  }

  async applyUpdate(): Promise<void> {
    await this.updates.activateUpdate().catch(() => undefined);
    location.reload();
  }
}
