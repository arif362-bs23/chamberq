import { Component, computed, effect, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { AnalyticsReport } from '../core/models';
import { Icon } from '../shell/icon';
import { BarChart, BarDatum } from './bar-chart';
import { delay, minutes, percent, share } from './format';
import { ReportFilterBar, ReportFilterState } from './report-filter';

@Component({
  selector: 'app-admin-reports',
  imports: [RouterLink, Icon, BarChart, ReportFilterBar],
  template: `
    <div class="page-head">
      <div><h1>Reports</h1><p>Patients, waiting times and doctor performance for any period.</p></div>
      <div class="export-row" aria-label="Download CSV">
        <a class="btn" [href]="api.exportUrl('Daily', filter())" download><app-icon name="download" [size]="16" /> Daily</a>
        <a class="btn" [href]="api.exportUrl('Doctors', filter())" download><app-icon name="download" [size]="16" /> Doctors</a>
        <a class="btn" [href]="api.exportUrl('Chambers', filter())" download><app-icon name="download" [size]="16" /> Chambers</a>
      </div>
    </div>

    <app-report-filter />

    @if (report(); as r) {
      <div class="tiles three">
        <div class="tile"><span class="tile-label"><app-icon name="check" [size]="18" /> Patients seen</span>
          <span class="tile-value">{{ r.seen }}</span>
          <span class="kpi-sub"><span>{{ r.serials }} serials</span><span>{{ r.sessions }} sessions</span></span></div>
        <div class="tile"><span class="tile-label"><app-icon name="x" [size]="18" /> No-show rate</span>
          <span class="tile-value">{{ percent(r.noShowRate) }}</span>
          <span class="kpi-sub"><span>{{ r.noShows }} missed</span><span>{{ r.cancelled }} cancelled</span></span></div>
        <div class="tile"><span class="tile-label"><app-icon name="clock" [size]="18" /> Median wait</span>
          <span class="tile-value">{{ r.waitMinutes.median ?? '—' }}<small>{{ r.waitMinutes.median !== null ? 'min' : '' }}</small></span>
          <span class="kpi-sub"><span>average {{ minutes(r.waitMinutes.average) }}</span><span>9 in 10 within {{ minutes(r.waitMinutes.p90) }}</span></span></div>
        <div class="tile"><span class="tile-label"><app-icon name="stethoscope" [size]="18" /> Median consultation</span>
          <span class="tile-value">{{ r.consultMinutes.median ?? '—' }}<small>{{ r.consultMinutes.median !== null ? 'min' : '' }}</small></span>
          <span class="kpi-sub"><span>average {{ minutes(r.consultMinutes.average) }}</span><span>9 in 10 within {{ minutes(r.consultMinutes.p90) }}</span></span></div>
        <div class="tile"><span class="tile-label"><app-icon name="users" [size]="18" /> Patients</span>
          <span class="tile-value">{{ r.uniquePatients }}</span>
          <span class="kpi-sub"><span>{{ r.newPatients }} new</span><span>{{ r.returningPatients }} returning</span></span></div>
        <div class="tile"><span class="tile-label"><app-icon name="activity" [size]="18" /> Session starts</span>
          <span class="tile-value" style="font-size:1.375rem">{{ delay(r.averageStartDelayMinutes) }}</span>
          <span class="kpi-sub"><span>average against schedule</span></span></div>
      </div>

      <div class="grid-2">
        <section class="card chart-card">
          <div class="card-head"><div><h2>Patients seen per day</h2><p>{{ rangeLabel() }}</p></div></div>
          <app-bar-chart [data]="daily()" unit="seen" highlight="max" />
        </section>
        <section class="card chart-card">
          <div class="card-head"><div><h2>Busiest hours</h2><p>Patients called, by hour of the day</p></div></div>
          <app-bar-chart [data]="hours()" unit="called" highlight="max" />
        </section>
      </div>

      <section class="card" style="margin-top:16px">
        <div class="card-head"><div><h2>How patients booked</h2><p>Share of {{ r.serials }} serials in the period</p></div></div>
        <div class="tiles" style="margin-bottom:0">
          <div class="tile" style="min-height:auto"><span class="tile-label">In the app</span><span class="tile-value">{{ share(r.bookedInApp, r.serials) }}</span><span class="tile-note">{{ r.bookedInApp }} serials</span></div>
          <div class="tile" style="min-height:auto"><span class="tile-label">Walk-in</span><span class="tile-value">{{ share(r.walkIns, r.serials) }}</span><span class="tile-note">{{ r.walkIns }} serials</span></div>
          <div class="tile" style="min-height:auto"><span class="tile-label">By phone</span><span class="tile-value">{{ share(r.phoneBookings, r.serials) }}</span><span class="tile-note">{{ r.phoneBookings }} serials</span></div>
        </div>
      </section>

      <section class="card" style="margin-top:16px">
        <div class="card-head"><div><h2>Doctor performance</h2><p>Select a doctor to see their sessions</p></div></div>
        <div class="table-wrap"><table>
          <thead><tr><th>Doctor</th><th class="num">Sessions</th><th class="num">Seen</th><th class="num">No-show rate</th>
            <th class="num">Avg consultation</th><th class="num">Avg wait</th><th>Starts</th></tr></thead>
          <tbody>
            @for (d of r.doctors; track d.doctorId) {
              <tr class="clickable" tabindex="0" (click)="openDoctor(d.doctorId)" (keydown.enter)="openDoctor(d.doctorId)">
                <td><div class="cell-main"><div><b>{{ d.name }}</b><span>{{ d.specialty }}</span></div></div></td>
                <td class="num">{{ d.sessions }}</td><td class="num">{{ d.seen }}</td><td class="num">{{ percent(d.noShowRate) }}</td>
                <td class="num">{{ minutes(d.averageConsultMinutes) }}</td><td class="num">{{ minutes(d.averageWaitMinutes) }}</td>
                <td>{{ delay(d.averageStartDelayMinutes) }}</td>
              </tr>
            } @empty { <tr><td colspan="7" class="empty-state">No sessions in this period.</td></tr> }
          </tbody>
        </table></div>
      </section>

      <section class="card" style="margin-top:16px">
        <div class="card-head"><div><h2>Chambers</h2><p>Capacity used = serials taken as a share of serials offered</p></div></div>
        <div class="table-wrap"><table>
          <thead><tr><th>Chamber</th><th class="num">Sessions</th><th class="num">Serials</th><th class="num">Seen</th><th class="num">No-show rate</th><th class="num">Avg wait</th><th class="num">Capacity used</th></tr></thead>
          <tbody>
            @for (c of r.chambers; track c.chamberId) {
              <tr><td><b>{{ c.name }}</b></td><td class="num">{{ c.sessions }}</td><td class="num">{{ c.serials }}</td><td class="num">{{ c.seen }}</td>
                <td class="num">{{ percent(c.noShowRate) }}</td><td class="num">{{ minutes(c.averageWaitMinutes) }}</td><td class="num">{{ percent(c.utilisation) }}</td></tr>
            } @empty { <tr><td colspan="7" class="empty-state">No sessions in this period.</td></tr> }
          </tbody>
        </table></div>
      </section>
      <p class="muted small" style="margin-top:12px">Waiting time counts from when the doctor started (or from booking, if later) until the patient was called.
        <a routerLink="/admin/sessions">See every session</a>.</p>
    } @else if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    } @else {
      <p class="muted">Loading…</p>
    }
  `,
})
export class AdminReportsPage {
  readonly api = inject(Api);
  private readonly state = inject(ReportFilterState);
  private readonly router = inject(Router);
  readonly filter = this.state.filter;
  readonly report = signal<AnalyticsReport | null>(null);
  readonly error = signal<string | null>(null);
  readonly minutes = minutes;
  readonly percent = percent;
  readonly share = share;
  readonly delay = delay;

  readonly rangeLabel = computed(() => {
    const f = this.filter();
    const fmt = (d: string) => new Date(d + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
    return f.from === f.to ? fmt(f.from) : `${fmt(f.from)} to ${fmt(f.to)}`;
  });

  /** Long periods label every few days so the axis stays readable; the tooltip and table give every date. */
  readonly daily = computed<BarDatum[]>(() => {
    const days = this.report()?.daily ?? [];
    const step = Math.ceil(days.length / 6); // about six labels, never overlapping
    return days.map((d, i) => {
      const date = new Date(d.day + 'T12:00:00');
      return {
        label: i % step === 0 ? date.toLocaleDateString('en-GB', days.length <= 7 ? { weekday: 'short' } : { day: 'numeric', month: 'short' }) : '',
        detail: date.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' }),
        value: d.seen,
      };
    });
  });

  readonly hours = computed<BarDatum[]>(() => {
    const all = this.report()?.peakHours ?? [];
    const used = all.filter((h) => h.called > 0).map((h) => h.hour);
    const from = used.length ? Math.max(0, Math.min(...used) - 1) : 8;
    const to = used.length ? Math.min(23, Math.max(...used) + 1) : 22;
    const clock = (h: number) => `${h % 12 === 0 ? 12 : h % 12} ${h < 12 ? 'AM' : 'PM'}`;
    return all.filter((h) => h.hour >= from && h.hour <= to).map((h, i) => ({ label: i % 2 === 0 ? clock(h.hour) : '', detail: `${clock(h.hour)} to ${clock((h.hour + 1) % 24)}`, value: h.called }));
  });

  constructor() {
    effect(() => { void this.load(this.filter()); });
  }

  openDoctor(doctorId: string) {
    this.state.set({ doctorId });
    void this.router.navigateByUrl('/admin/sessions');
  }

  private async load(f: ReturnType<typeof this.filter>) {
    this.error.set(null);
    try {
      this.report.set(await this.api.analytics(f));
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }
}
