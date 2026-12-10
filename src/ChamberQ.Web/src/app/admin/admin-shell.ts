import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Api } from '../core/api';
import { Icon } from '../shell/icon';

@Component({
  selector: 'app-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon],
  template: `
    <div class="admin">
      <nav class="side-nav" aria-label="Administration">
        <div class="org"><span class="eyebrow">Organisation</span><b>{{ org() }}</b></div>
        @for (item of nav; track item.path) {
          <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: item.exact }">
            <app-icon [name]="item.icon" [size]="19" /> {{ item.label }}
          </a>
        }
      </nav>
      <div><router-outlet /></div>
    </div>
  `,
})
export class AdminShell implements OnInit {
  private readonly api = inject(Api);
  readonly org = signal('');
  readonly nav = [
    { path: '/admin', label: 'Overview', icon: 'home', exact: true },
    { path: '/admin/reports', label: 'Reports', icon: 'activity', exact: false },
    { path: '/admin/sessions', label: 'Sessions', icon: 'clock', exact: false },
    { path: '/admin/patients', label: 'Patients', icon: 'user', exact: false },
    { path: '/admin/doctors', label: 'Doctors', icon: 'stethoscope', exact: false },
    { path: '/admin/schedules', label: 'Schedules', icon: 'calendar', exact: false },
    { path: '/admin/assistants', label: 'Assistants', icon: 'users', exact: false },
    { path: '/admin/chambers', label: 'Chambers', icon: 'building', exact: false },
    { path: '/admin/activity', label: 'Audit log', icon: 'shield', exact: false },
    { path: '/admin/billing', label: 'Plan and billing', icon: 'wallet', exact: false },
  ];

  async ngOnInit() {
    this.org.set((await this.api.adminOverview().catch(() => null))?.organization ?? '');
  }
}
