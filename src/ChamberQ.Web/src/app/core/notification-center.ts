import { Injectable, inject, signal } from '@angular/core';
import { Api } from './api';
import { NotificationItem } from './models';
import { QueueHub } from './queue-hub';

/** The bell's state: latest notifications and the unread count, kept live through the hub. */
@Injectable({ providedIn: 'root' })
export class NotificationCenter {
  private readonly api = inject(Api);
  private readonly hub = inject(QueueHub);
  readonly items = signal<NotificationItem[]>([]);
  readonly unread = signal(0);
  private started = false;

  constructor() {
    this.hub.onNotification((n) => {
      if (!this.started) return;
      this.items.update((list) => [{ ...n, read: false }, ...list.filter((i) => i.id !== n.id)].slice(0, 30));
      this.unread.update((count) => count + 1);
    });
    this.hub.onResync(() => { if (this.started) void this.load(); });
  }

  async start(): Promise<void> {
    this.started = true;
    await Promise.all([this.load(), this.hub.connect().catch(() => undefined)]);
  }

  stop(): void {
    this.started = false;
    this.items.set([]);
    this.unread.set(0);
  }

  async markAllRead(): Promise<void> {
    if (this.unread() === 0) return;
    this.unread.set(0);
    this.items.update((list) => list.map((i) => ({ ...i, read: true })));
    await this.api.markNotificationsRead().catch(() => undefined);
  }

  private async load(): Promise<void> {
    const feed = await this.api.notifications().catch(() => null);
    if (feed) {
      this.items.set(feed.items);
      this.unread.set(feed.unread);
    }
  }
}
