import { DatePipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { Auth } from '../core/auth';
import { NotificationItem } from '../core/models';
import { NotificationCenter } from '../core/notification-center';
import { Dropdown } from './dropdown';
import { Icon } from './icon';

@Component({
  selector: 'app-notification-bell',
  imports: [DatePipe, Icon],
  hostDirectives: [Dropdown],
  template: `
    <button class="icon-button" type="button" (click)="toggle()" [attr.aria-expanded]="menu.open()" aria-haspopup="true"
            [attr.aria-label]="center.unread() ? center.unread() + ' unread notifications' : 'Notifications'">
      <app-icon name="bell" [size]="22" />
      @if (center.unread()) { <span class="badge">{{ center.unread() > 9 ? '9+' : center.unread() }}</span> }
    </button>
    @if (menu.open()) {
      <div class="menu-panel notifications" role="menu">
        <div class="menu-head"><b>Notifications</b>@if (center.items().length) { <span class="muted small">Latest {{ center.items().length }}</span> }</div>
        @for (n of center.items(); track n.id) {
          <button class="notification" role="menuitem" [class.unread]="!n.read" [class.urgent]="n.urgent" (click)="openItem(n)">
            <b>{{ n.title }}</b>
            <span>{{ n.body }}</span>
            <time [attr.datetime]="n.at">{{ ago(n.at) || (n.at | date: 'd MMM, h:mm a') }}</time>
          </button>
        } @empty {
          <p class="menu-empty">No notifications yet. You'll see updates about your serials and sessions here.</p>
        }
      </div>
    }
  `,
})
export class NotificationBell {
  readonly center = inject(NotificationCenter);
  readonly menu = inject(Dropdown);
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);

  toggle() {
    this.menu.toggle();
    // Opening the list counts as reading it.
    if (this.menu.open()) void this.center.markAllRead();
  }

  openItem(n: NotificationItem) {
    this.menu.close();
    if (n.serialId) void this.router.navigateByUrl(this.auth.homeFor());
  }

  /** "just now", "5 min ago", "3 h ago"; older items fall back to a date. */
  ago(at: string): string | null {
    const minutes = Math.floor((Date.now() - new Date(at).getTime()) / 60000);
    if (minutes < 1) return 'just now';
    if (minutes < 60) return `${minutes} min ago`;
    if (minutes < 24 * 60) return `${Math.floor(minutes / 60)} h ago`;
    return null;
  }
}
