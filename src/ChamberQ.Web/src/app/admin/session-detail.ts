import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { SessionReportDetail } from '../core/models';
import { Icon } from '../shell/icon';
import { activityText, activityTone, minutes, sourceLabel, statusLabel, statusTone } from './format';

@Component({
  selector: 'app-admin-session-detail',
  imports: [DatePipe, RouterLink, Icon],
  template: `
    <a class="back-link" routerLink="/admin/sessions"><app-icon name="arrowLeft" [size]="16" /> All sessions</a>
    @if (data(); as s) {
      <div class="page-head">
        <div><p class="eyebrow">{{ s.chamber }} · {{ s.scheduledStart | date: 'EEEE d MMMM, h:mm a' }}</p><h1>{{ s.doctor }}</h1></div>
        <span [class]="'chip ' + tone(s.status)">{{ label(s.status) }}</span>
      </div>
      <div class="tiles">
        <div class="tile"><span class="tile-label">Serials</span><span class="tile-value">{{ s.patients.length }}</span>
          <span class="tile-note">{{ seen() }} seen · {{ missed() }} missed</span></div>
        <div class="tile"><span class="tile-label">Started</span><span class="tile-value" style="font-size:1.375rem">{{ s.startedAt ? (s.startedAt | date: 'h:mm a') : 'Not started' }}</span>
          <span class="tile-note">scheduled {{ s.scheduledStart | date: 'h:mm a' }}</span></div>
        <div class="tile"><span class="tile-label">Closed</span><span class="tile-value" style="font-size:1.375rem">{{ s.closedAt ? (s.closedAt | date: 'h:mm a') : '—' }}</span>
          <span class="tile-note">learned pace {{ round(s.paceSeconds / 60) }} min/patient</span></div>
        <div class="tile"><span class="tile-label">Average wait</span><span class="tile-value">{{ avgWait() ?? '—' }}<small>{{ avgWait() !== null ? 'min' : '' }}</small></span>
          <span class="tile-note">{{ s.requiresCheckIn ? 'check-in required' : 'check-in optional' }}</span></div>
      </div>

      <section class="card">
        <div class="card-head"><div><h2>Patients</h2><p>Times are in the chamber's time zone</p></div></div>
        <div class="table-wrap"><table>
          <thead><tr><th>Serial</th><th>Patient</th><th>Status</th><th>Booked</th><th>Arrived</th><th>Called</th><th>Done</th><th class="num">Wait</th><th class="num">Consultation</th></tr></thead>
          <tbody>
            @for (p of s.patients; track p.entryId) {
              <tr>
                <td><span class="token-pill">{{ p.tokenNo }}</span></td>
                <td><div class="cell-main"><div><b>{{ p.patientName }}</b><span>{{ source(p.source) }}</span></div></div></td>
                <td><span [class]="'chip ' + tone(p.status)">{{ label(p.status) }}</span></td>
                <td>{{ p.bookedAt | date: sameDay(p.bookedAt, s.scheduledStart) ? 'h:mm a' : 'd MMM, h:mm a' }}</td><td>{{ p.checkedInAt ? (p.checkedInAt | date: 'h:mm a') : '—' }}</td>
                <td>{{ p.calledAt ? (p.calledAt | date: 'h:mm a') : '—' }}</td><td>{{ p.completedAt ? (p.completedAt | date: 'h:mm a') : '—' }}</td>
                <td class="num">{{ minutes(p.waitMinutes) }}</td><td class="num">{{ minutes(p.consultMinutes) }}</td>
              </tr>
            } @empty { <tr><td colspan="9" class="empty-state">No serials.</td></tr> }
          </tbody>
        </table></div>
      </section>

      <section class="card" style="margin-top:16px">
        <div class="card-head"><div><h2>Activity</h2><p>Everything that happened in this session, and who did it</p></div></div>
        <ul class="timeline">
          @for (a of s.activity; track $index) {
            <li><time [attr.datetime]="a.at">{{ a.at | date: 'h:mm:ss a' }}</time><span [class]="'tl-dot ' + activityTone(a.type)"></span>
              <span><b>{{ a.actor }}</b> {{ activityText(a.type, a.tokenNo) }}</span></li>
          } @empty { <li class="muted" style="display:block">No activity recorded. Sessions before activity tracking began show patient times only.</li> }
        </ul>
      </section>
    } @else if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
})
export class AdminSessionDetailPage implements OnInit {
  private readonly api = inject(Api);
  readonly id = input.required<string>();
  readonly data = signal<SessionReportDetail | null>(null);
  readonly error = signal<string | null>(null);
  readonly seen = computed(() => this.data()?.patients.filter((p) => p.status === 'Completed').length ?? 0);
  readonly missed = computed(() => this.data()?.patients.filter((p) => p.status === 'NoShow').length ?? 0);
  readonly avgWait = computed(() => {
    const w = (this.data()?.patients ?? []).map((p) => p.waitMinutes).filter((v): v is number => v !== null);
    return w.length ? Math.round((w.reduce((a, b) => a + b, 0) / w.length) * 10) / 10 : null;
  });
  readonly label = statusLabel;
  readonly tone = statusTone;
  readonly source = sourceLabel;
  readonly minutes = minutes;
  readonly activityText = activityText;
  readonly activityTone = activityTone;
  readonly round = (v: number) => Math.round(v * 10) / 10;
  /** Bookings made on an earlier day show their date. */
  readonly sameDay = (a: string, b: string) => new Date(a).toDateString() === new Date(b).toDateString();

  async ngOnInit() {
    try { this.data.set(await this.api.sessionReport(this.id())); } catch (e) { this.error.set(problemMessage(e)); }
  }
}
