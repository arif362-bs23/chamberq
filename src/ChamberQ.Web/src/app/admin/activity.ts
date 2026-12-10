import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { ActivityRow } from '../core/models';
import { Icon } from '../shell/icon';

@Component({
  selector: 'app-admin-activity',
  imports: [DatePipe, Icon],
  template: `
    <div class="page-head"><div><h1>Audit log</h1><p>Every administrative change, with who made it and when. Entries can't be edited.</p></div></div>
    <section class="card">
      <ul class="activity">
        @for (a of rows(); track a.id) {
          <li><span class="marker"><app-icon [name]="icon(a.action)" [size]="16" /></span>
            <div><span>{{ a.summary }}</span><br><time [attr.datetime]="a.at">{{ a.actor }} · {{ a.at | date: 'EEE d MMM, h:mm a' }}</time></div></li>
        } @empty { <li class="muted">No activity yet.</li> }
      </ul>
    </section>
  `,
})
export class AdminActivityPage implements OnInit {
  private readonly api = inject(Api);
  readonly rows = signal<ActivityRow[]>([]);

  async ngOnInit() { this.rows.set(await this.api.adminActivity()); }

  icon(action: string): string {
    if (action.startsWith('doctor')) return 'stethoscope';
    if (action.startsWith('assistant')) return 'users';
    if (action.startsWith('chamber')) return 'building';
    if (action.includes('password')) return 'key';
    return 'activity';
  }
}
