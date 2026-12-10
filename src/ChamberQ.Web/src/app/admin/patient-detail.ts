import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { PatientHistory, PatientVisit } from '../core/models';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { minutes, percent, sourceLabel, statusLabel, statusTone } from './format';

@Component({
  selector: 'app-admin-patient-detail',
  imports: [DatePipe, RouterLink, Avatar, Icon],
  template: `
    <a class="back-link" routerLink="/admin/patients"><app-icon name="arrowLeft" [size]="16" /> All patients</a>
    @if (data(); as p) {
      <div class="page-head">
        <div class="row"><app-avatar [name]="p.name" [size]="56" /><div><h1>{{ p.name }}</h1>
          <p>{{ p.kind === 'App' ? 'Uses the app' : 'Walk-in patient' }}{{ p.phone ? ' · ' + p.phone : '' }}</p></div></div>
      </div>
      <div class="tiles">
        <div class="tile"><span class="tile-label">Visits</span><span class="tile-value">{{ p.visits }}</span><span class="tile-note">with your organisation</span></div>
        <div class="tile"><span class="tile-label">Seen</span><span class="tile-value">{{ p.seen }}</span></div>
        <div class="tile"><span class="tile-label">No-show rate</span><span class="tile-value">{{ percent(p.noShowRate) }}</span><span class="tile-note">{{ p.noShows }} missed</span></div>
      </div>
      <section class="card">
        <div class="card-head"><div><h2>Visit history</h2><p>Select a visit to open its session</p></div></div>
        <div class="table-wrap"><table>
          <thead><tr><th>Date</th><th>Doctor</th><th>Serial</th><th>Status</th><th>Booked via</th><th class="num">Wait</th><th class="num">Consultation</th></tr></thead>
          <tbody>
            @for (v of p.visitList; track v.sessionId + v.tokenNo) {
              <tr class="clickable" tabindex="0" (click)="open(v)" (keydown.enter)="open(v)">
                <td><b>{{ v.scheduledStart | date: 'EEE d MMM yyyy' }}</b><br><span class="muted small">{{ v.chamber }}</span></td>
                <td>{{ v.doctor }}</td><td><span class="token-pill">{{ v.tokenNo }}</span></td>
                <td><span [class]="'chip ' + tone(v.status)">{{ label(v.status) }}</span></td><td>{{ source(v.source) }}</td>
                <td class="num">{{ minutes(v.waitMinutes) }}</td><td class="num">{{ minutes(v.consultMinutes) }}</td>
              </tr>
            }
          </tbody>
        </table></div>
      </section>
      <p class="muted small" style="margin-top:12px">Viewing this history has been recorded in the audit log.</p>
    } @else if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
})
export class AdminPatientDetailPage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly id = input.required<string>();
  readonly data = signal<PatientHistory | null>(null);
  readonly error = signal<string | null>(null);
  readonly label = statusLabel;
  readonly tone = statusTone;
  readonly source = sourceLabel;
  readonly minutes = minutes;
  readonly percent = percent;

  async ngOnInit() {
    try { this.data.set(await this.api.patientHistory(this.id())); } catch (e) { this.error.set(problemMessage(e)); }
  }

  open(v: PatientVisit) { void this.router.navigate(['/admin/sessions', v.sessionId]); }
}
