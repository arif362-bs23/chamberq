import { Component, Injectable, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api } from '../core/api';
import { ChamberRow, DoctorRow, ReportFilter } from '../core/models';

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
const daysAgo = (n: number) => { const d = new Date(); d.setDate(d.getDate() - n); return iso(d); };

export type Preset = 'today' | '7d' | '30d' | 'month' | '90d' | 'custom';

/** The report filter, shared by every report page so it stays put as the admin moves between them. */
@Injectable({ providedIn: 'root' })
export class ReportFilterState {
  readonly preset = signal<Preset>('30d');
  readonly filter = signal<ReportFilter>({ from: daysAgo(29), to: daysAgo(0), doctorId: null, chamberId: null });

  apply(preset: Preset, custom?: { from: string; to: string }) {
    const today = daysAgo(0);
    const start = new Date(); start.setDate(1);
    const range = { today: [today, today], '7d': [daysAgo(6), today], '30d': [daysAgo(29), today], '90d': [daysAgo(89), today],
      month: [iso(start), today], custom: [custom?.from ?? today, custom?.to ?? today] }[preset];
    this.preset.set(preset);
    this.filter.update((f) => ({ ...f, from: range[0], to: range[1] }));
  }

  set(part: Partial<ReportFilter>) { this.filter.update((f) => ({ ...f, ...part })); }
}

@Component({
  selector: 'app-report-filter',
  imports: [FormsModule],
  template: `
    <div class="filter-bar card" role="search" aria-label="Report filters">
      <div class="field"><label for="f-period">Period</label>
        <select id="f-period" [ngModel]="state.preset()" (ngModelChange)="choose($event)">
          <option value="today">Today</option><option value="7d">Last 7 days</option><option value="30d">Last 30 days</option>
          <option value="month">This month</option><option value="90d">Last 90 days</option><option value="custom">Custom dates</option>
        </select></div>
      @if (state.preset() === 'custom') {
        <div class="field"><label for="f-from">From</label><input id="f-from" type="date" [ngModel]="state.filter().from" (ngModelChange)="state.set({ from: $event })"></div>
        <div class="field"><label for="f-to">To</label><input id="f-to" type="date" [ngModel]="state.filter().to" (ngModelChange)="state.set({ to: $event })"></div>
      }
      @if (showScope()) {
        <div class="field"><label for="f-doctor">Doctor</label>
          <select id="f-doctor" [ngModel]="state.filter().doctorId" (ngModelChange)="state.set({ doctorId: $event })">
            <option [ngValue]="null">All doctors</option>
            @for (d of doctors(); track d.doctorId) { <option [ngValue]="d.doctorId">{{ d.name }}</option> }
          </select></div>
        <div class="field"><label for="f-chamber">Chamber</label>
          <select id="f-chamber" [ngModel]="state.filter().chamberId" (ngModelChange)="state.set({ chamberId: $event })">
            <option [ngValue]="null">All chambers</option>
            @for (c of chambers(); track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
          </select></div>
      }
    </div>
  `,
})
export class ReportFilterBar implements OnInit {
  private readonly api = inject(Api);
  readonly state = inject(ReportFilterState);
  readonly doctors = signal<DoctorRow[]>([]);
  readonly chambers = signal<ChamberRow[]>([]);
  readonly showScope = signal(true);

  async ngOnInit() {
    const [doctors, chambers] = await Promise.all([this.api.adminDoctors().catch(() => []), this.api.adminChambers().catch(() => [])]);
    this.doctors.set(doctors);
    this.chambers.set(chambers);
  }

  choose(preset: Preset) { this.state.apply(preset, this.state.filter()); }
}
