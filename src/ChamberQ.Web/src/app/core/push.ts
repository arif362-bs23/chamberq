import { Injectable, inject, signal } from '@angular/core';
import { SwPush } from '@angular/service-worker';
import { Api } from './api';

export type PushState = 'unsupported' | 'needs-install' | 'off' | 'blocked' | 'on' | 'unavailable';

/** Web Push subscription. Must be started from a tap: browsers block permission prompts otherwise. */
@Injectable({ providedIn: 'root' })
export class PushNotifications {
  private readonly swPush = inject(SwPush);
  private readonly api = inject(Api);
  readonly state = signal<PushState>('off');

  async init(): Promise<void> {
    if (this.isIos() && !this.isStandalone()) {
      this.state.set('needs-install'); // iPhones only deliver Web Push to installed PWAs
      return;
    }
    if (!this.swPush.isEnabled || !('Notification' in window)) {
      this.state.set('unsupported');
      return;
    }
    if (Notification.permission === 'denied') {
      this.state.set('blocked');
      return;
    }
    const existing = await new Promise<PushSubscription | null>((resolve) => {
      const sub = this.swPush.subscription.subscribe((s) => { resolve(s); queueMicrotask(() => sub.unsubscribe()); });
    });
    if (existing) {
      await this.save(existing); // keep the server's copy linked to the signed-in user
      this.state.set('on');
    }
  }

  async enable(): Promise<void> {
    const { publicKey } = await this.api.pushPublicKey();
    if (!publicKey) {
      this.state.set('unavailable');
      return;
    }
    try {
      const subscription = await this.swPush.requestSubscription({ serverPublicKey: publicKey });
      await this.save(subscription);
      this.state.set('on');
    } catch {
      this.state.set(Notification.permission === 'denied' ? 'blocked' : 'off');
    }
  }

  private save(subscription: PushSubscription) {
    const json = subscription.toJSON();
    return this.api.savePushSubscription({
      endpoint: subscription.endpoint,
      keys: { p256dh: json.keys?.['p256dh'] ?? '', auth: json.keys?.['auth'] ?? '' },
      platform: this.isIos() ? 'ios' : /android/i.test(navigator.userAgent) ? 'android' : 'desktop',
    });
  }

  private isIos() { return /iphone|ipad|ipod/i.test(navigator.userAgent); }
  private isStandalone() { return window.matchMedia('(display-mode: standalone)').matches; }
}
