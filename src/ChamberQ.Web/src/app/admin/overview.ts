import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { ActivityRow, AdminOverview } from '../core/models';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { BarChart, BarDatum } from './bar-chart';

@Component({
  selector: 'app-admin-overview',
  imports: [DatePipe, RouterLink, Avatar, Icon, BarChart],
  template: `
    <div class="page-head">
      <div><h1>Overview</h1><p>{{ today | date: 'EEEE d MMMM' }} · live figures for every chamber in your organisation.</p></div>
      <div class="row"><a class="btn" routerLink="/admin/reports"><app-icon name="activity" [size]="18" /> Reports</a>
        <a class="btn primary" routerLink="/admin/doctors"><app-icon name="plus" [size]="18" /> Add doctor</a></div>
    </div>

    @if (data(); as o) {
      <div class="tiles">
        <div class="tile"><span class="tile-label"><app-icon name="activity" [size]="18" /> Live sessions</span>
          <span class="tile-value">{{ o.liveSessions }}</span><span class="tile-note">{{ o.sessionsToday }} scheduled today</span></div>
        <div class="tile"><span class="tile-label"><app-icon name="users" [size]="18" /> Waiting now</span>
          <span class="tile-value">{{ o.waitingNow }}</span><span class="tile-note">across live sessions</span></div>
        <div class="tile"><span class="tile-label"><app-icon name="check" [size]="18" /> Seen today</span>
          <span class="tile-value">{{ o.seenToday }}</span><span class="tile-note">of {{ o.patientsToday }} serials · {{ o.noShowsToday }} missed</span></div>
        <div class="tile"><span class="tile-label"><app-icon name="clock" [size]="18" /> Average wait</span>
          <span class="tile-value">{{ o.averageWaitMinutes ?? '—' }}<small>{{ o.averageWaitMinutes !== null ? 'min' : '' }}</small></span>
          <span class="tile-note">consultation {{ o.averageConsultMinutes !== null ? o.averageConsultMinutes + ' min' : '—' }}</span></div>
      </div>

      <div class="grid-2">
        <section class="card chart-card">
          <div class="card-head"><div><h2>Patients seen per day</h2><p>Last 7 days, all chambers</p></div></div>
          <app-bar-chart [data]="chart()" />
        </section>
        <section class="card">
          <div class="card-head"><div><h2>Recent activity</h2><p>Changes made by administrators</p></div>
            <a routerLink="/admin/activity" class="small">View all</a></div>
          <ul class="activity">
            @for (a of activity().slice(0, 5); track a.id) {
              <li><span class="marker"><app-icon name="activity" [size]="16" /></span>
                <div><span>{{ a.summary }}</span><br><time [attr.datetime]="a.at">{{ a.actor }} · {{ a.at | date: 'd MMM, h:mm a' }}</time></div></li>
            } @empty { <li class="muted">Nothing yet. Adding doctors, assistants and chambers is recorded here.</li> }
          </ul>
        </section>
      </div>

      <section class="card" style="margin-top:16px">
        <div class="card-head"><div><h2>Doctors today</h2><p>{{ o.doctors }} doctors · {{ o.assistants }} assistants · {{ o.chambers }} chambers</p></div></div>
        <div class="table-wrap">
          <table>
            <thead><tr><th>Doctor</th><th>Status</th><th class="num">Sessions</th><th class="num">Seen</th><th class="num">Waiting</th></tr></thead>
            <tbody>
              @for (d of o.doctorsToday; track d.doctorId) {
                <tr>
                  <td><div class="cell-main"><app-avatar [name]="d.name" [size]="36" /><div><b>{{ d.name }}</b><span>{{ d.specialty }}</span></div></div></td>
                  <td>@if (d.live) { <span class="chip ok live"><span class="dot"></span>In session</span> } @else { <span class="chip">Not in session</span> }</td>
                  <td class="num">{{ d.sessions }}</td><td class="num">{{ d.seen }}</td><td class="num">{{ d.waiting }}</td>
                </tr>
              } @empty { <tr><td colspan="5" class="empty-state">No doctors yet. <a routerLink="/admin/doctors">Add your first doctor</a>.</td></tr> }
            </tbody>
          </table>
        </div>
      </section>
    } @else if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
})
export class AdminOverviewPage implements OnInit {
  private readonly api = inject(Api);
  readonly today = new Date();
  readonly data = signal<AdminOverview | null>(null);
  readonly activity = signal<ActivityRow[]>([]);
  readonly error = signal<string | null>(null);
  readonly chart = computed<BarDatum[]>(() => (this.data()?.lastSevenDays ?? []).map((d, i, all) => {
    const date = new Date(d.day + 'T12:00:00');
    return {
      label: i === all.length - 1 ? 'Today' : date.toLocaleDateString('en-GB', { weekday: 'short' }),
      detail: date.toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'short' }),
      value: d.seen,
    };
  }));

  async ngOnInit() {
    try {
      const [overview, activity] = await Promise.all([this.api.adminOverview(), this.api.adminActivity()]);
      this.data.set(overview);
      this.activity.set(activity);
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }
}
