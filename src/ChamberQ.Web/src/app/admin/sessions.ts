import { DatePipe } from '@angular/common';
import { Component, effect, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { Page, SessionReportRow } from '../core/models';
import { Icon } from '../shell/icon';
import { delay, minutes, statusLabel, statusTone } from './format';
import { ReportFilterBar, ReportFilterState } from './report-filter';

@Component({
  selector: 'app-admin-sessions',
  imports: [DatePipe, Icon, ReportFilterBar],
  template: `
    <div class="page-head">
      <div><h1>Sessions</h1><p>Every session in the period. Select one to see each patient and everything that happened.</p></div>
      <a class="btn" [href]="api.exportUrl('Sessions', state.filter())" download><app-icon name="download" [size]="16" /> Export CSV</a>
    </div>
    <app-report-filter />
    <section class="card">
      <div class="table-wrap"><table>
        <thead><tr><th>Session</th><th>Doctor</th><th>Status</th><th class="num">Serials</th><th class="num">Seen</th><th class="num">Missed</th>
          <th>Start</th><th class="num">Length</th><th class="num">Avg wait</th></tr></thead>
        <tbody>
          @for (s of page()?.rows ?? []; track s.sessionId) {
            <tr class="clickable" tabindex="0" (click)="open(s)" (keydown.enter)="open(s)">
              <td><b>{{ s.scheduledStart | date: 'EEE d MMM, h:mm a' }}</b><br><span class="muted small">{{ s.chamber }}</span></td>
              <td>{{ s.doctor }}</td>
              <td><span [class]="'chip ' + tone(s.status)">{{ label(s.status) }}</span></td>
              <td class="num">{{ s.serials }}</td><td class="num">{{ s.seen }}</td><td class="num">{{ s.noShows }}</td>
              <td>{{ delay(s.startDelayMinutes) }}</td><td class="num">{{ minutes(s.durationMinutes) }}</td><td class="num">{{ minutes(s.averageWaitMinutes) }}</td>
            </tr>
          } @empty { <tr><td colspan="9" class="empty-state">{{ error() ?? 'No sessions in this period.' }}</td></tr> }
        </tbody>
      </table></div>
      @if (page(); as p) {
        @if (p.total > p.pageSize) {
          <div class="pager">
            <span class="muted small">{{ p.page * p.pageSize + 1 }}–{{ min(p.total, (p.page + 1) * p.pageSize) }} of {{ p.total }}</span>
            <div class="row"><button type="button" [disabled]="p.page === 0" (click)="go(p.page - 1)">Previous</button>
              <button type="button" [disabled]="(p.page + 1) * p.pageSize >= p.total" (click)="go(p.page + 1)">Next</button></div>
          </div>
        }
      }
    </section>
  `,
})
export class AdminSessionsPage {
  readonly api = inject(Api);
  readonly state = inject(ReportFilterState);
  private readonly router = inject(Router);
  readonly page = signal<Page<SessionReportRow> | null>(null);
  readonly error = signal<string | null>(null);
  readonly label = statusLabel;
  readonly tone = statusTone;
  readonly minutes = minutes;
  readonly delay = delay;
  readonly min = Math.min;

  constructor() {
    effect(() => { this.state.filter(); void this.go(0); });
  }

  async go(page: number) {
    this.error.set(null);
    try {
      this.page.set(await this.api.sessionReports(this.state.filter(), page));
    } catch (e) {
      this.error.set(problemMessage(e));
      this.page.set(null);
    }
  }

  open(s: SessionReportRow) { void this.router.navigate(['/admin/sessions', s.sessionId]); }
}
