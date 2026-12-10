import { Injectable, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { InAppNotification, PublicQueueView } from './models';

export type LinkState = 'connecting' | 'live' | 'reconnecting' | 'offline';

/**
 * One SignalR connection for the app. Re-joins watched sessions after a reconnect (group
 * membership does not survive it) and tells listeners to refetch, since missed messages are not replayed.
 */
@Injectable({ providedIn: 'root' })
export class QueueHub {
  readonly state = signal<LinkState>('offline');
  private connection?: HubConnection;
  private starting?: Promise<void>;
  private readonly watched = new Set<string>();
  private readonly versions = new Map<string, number>();
  private queueListeners: ((view: PublicQueueView) => void)[] = [];
  private notificationListeners: ((n: InAppNotification) => void)[] = [];
  private resyncListeners: (() => void)[] = [];

  onQueue(fn: (view: PublicQueueView) => void) { this.queueListeners.push(fn); return () => this.queueListeners = this.queueListeners.filter((f) => f !== fn); }
  onNotification(fn: (n: InAppNotification) => void) { this.notificationListeners.push(fn); return () => this.notificationListeners = this.notificationListeners.filter((f) => f !== fn); }
  onResync(fn: () => void) { this.resyncListeners.push(fn); return () => this.resyncListeners = this.resyncListeners.filter((f) => f !== fn); }

  /** Connects once per sign-in; safe to call from several places at the same time. */
  connect(): Promise<void> {
    if (this.connection && this.connection.state !== HubConnectionState.Disconnected) return this.starting ?? Promise.resolve();
    this.starting = this.ensureStarted().finally(() => (this.starting = undefined));
    return this.starting;
  }

  async watch(sessionIds: string[]): Promise<void> {
    await this.connect();
    for (const id of sessionIds) {
      if (this.watched.has(id)) continue;
      this.watched.add(id);
      await this.connection!.invoke('WatchSession', id).catch(() => this.watched.delete(id));
    }
  }

  async stop(): Promise<void> {
    this.watched.clear();
    this.versions.clear();
    await this.connection?.stop();
    this.connection = undefined;
    this.state.set('offline');
  }

  private async ensureStarted(): Promise<void> {
    this.connection = new HubConnectionBuilder()
      .withUrl('/hubs/queue')
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build();

    this.connection.on('QueueUpdated', (view: PublicQueueView) => {
      // Drop anything older than what we already show (out-of-order delivery is harmless).
      if ((this.versions.get(view.sessionId) ?? -1) > view.queueVersion) return;
      this.versions.set(view.sessionId, view.queueVersion);
      this.queueListeners.forEach((fn) => fn(view));
    });
    this.connection.on('Notification', (n: InAppNotification) => this.notificationListeners.forEach((fn) => fn(n)));
    this.connection.onreconnecting(() => this.state.set('reconnecting'));
    this.connection.onreconnected(async () => {
      this.state.set('live');
      for (const id of this.watched) await this.connection!.invoke('WatchSession', id).catch(() => undefined);
      this.resyncListeners.forEach((fn) => fn());
    });
    this.connection.onclose(() => this.state.set('offline'));

    this.state.set('connecting');
    await this.connection.start();
    this.state.set('live');
  }
}
