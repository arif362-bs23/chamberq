import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { Page, PatientReportRow } from '../core/models';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { ReportFilterState } from './report-filter';

@Component({
  selector: 'app-admin-patients',
  imports: [DatePipe, FormsModule, Avatar, Icon],
  template: `
    <div class="page-head">
      <div><h1>Patients</h1><p>Everyone who has taken a serial with your organisation. Phone numbers are masked; opening a patient's history is recorded in the audit log.</p></div>
      <a class="btn" [href]="api.exportUrl('Patients', state.filter())" download><app-icon name="download" [size]="16" /> Export CSV</a>
    </div>
    <form class="filter-bar card" role="search" (ngSubmit)="go(0)">
      <div class="field"><label for="p-search">Search by name</label><input id="p-search" name="search" [(ngModel)]="search" maxlength="100" placeholder="e.g. Rahman"></div>
      <button class="primary" type="submit">Search</button>
    </form>
    <section class="card">
      <div class="table-wrap"><table>
        <thead><tr><th>Patient</th><th>Booked via</th><th class="num">Visits</th><th class="num">Seen</th><th class="num">Missed</th><th>First visit</th><th>Last visit</th></tr></thead>
        <tbody>
          @for (p of page()?.rows ?? []; track p.patientId) {
            <tr class="clickable" tabindex="0" (click)="open(p)" (keydown.enter)="open(p)">
              <td><div class="cell-main"><app-avatar [name]="p.name" [size]="34" /><div><b>{{ p.name }}</b><span>{{ p.phone ?? 'No phone (walk-in)' }}</span></div></div></td>
              <td><span class="chip">{{ p.kind }}</span></td>
              <td class="num">{{ p.visits }}</td><td class="num">{{ p.seen }}</td><td class="num">{{ p.noShows }}</td>
              <td>{{ p.firstVisit | date: 'd MMM yyyy' }}</td><td>{{ p.lastVisit | date: 'd MMM yyyy' }}</td>
            </tr>
          } @empty { <tr><td colspan="7" class="empty-state">{{ error() ?? 'No patients found.' }}</td></tr> }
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
export class AdminPatientsPage implements OnInit {
  readonly api = inject(Api);
  readonly state = inject(ReportFilterState);
  private readonly router = inject(Router);
  readonly page = signal<Page<PatientReportRow> | null>(null);
  readonly error = signal<string | null>(null);
  readonly min = Math.min;
  search = '';

  async ngOnInit() { await this.go(0); }

  async go(page: number) {
    this.error.set(null);
    try { this.page.set(await this.api.patientReports(this.search.trim(), page)); } catch (e) { this.error.set(problemMessage(e)); this.page.set(null); }
  }

  open(p: PatientReportRow) { void this.router.navigate(['/admin/patients', p.patientId]); }
}
