import { Component, ElementRef, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { DoctorRow, ScheduleRow, Weekday } from '../core/models';
import { Icon } from '../shell/icon';

const WEEK: Weekday[] = ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];

@Component({
  selector: 'app-admin-schedules',
  imports: [FormsModule, Icon],
  template: `
    <div class="page-head">
      <div><h1>Weekly schedules</h1><p>Sessions open automatically a week ahead, so nobody has to create them each day.</p></div>
      <button class="primary" type="button" (click)="openForm()" [disabled]="!pairs().length"><app-icon name="plus" [size]="18" /> Add sitting</button>
    </div>
    @if (!pairs().length) { <p class="notice warn">Add a doctor and their chamber first.</p> }

    <section class="card">
      <div class="table-wrap"><table>
        <thead><tr><th>Doctor</th><th>Chamber</th><th>Day</th><th>Time</th><th class="num">Length</th><th class="num">Serials</th><th><span class="sr-only">Actions</span></th></tr></thead>
        <tbody>
          @for (s of rows(); track s.id) {
            <tr>
              <td><b>{{ s.doctor }}</b></td><td>{{ s.chamber }}</td><td>{{ s.day }}</td><td>{{ clock(s.startTime) }}</td>
              <td class="num">{{ hours(s.durationMinutes) }}</td><td class="num">{{ s.maxPatients }}</td>
              <td class="row-actions"><button class="link danger-text" type="button" (click)="remove(s)">Remove</button></td>
            </tr>
          } @empty { <tr><td colspan="7" class="empty-state">No weekly sittings yet. Add one and its sessions open automatically.</td></tr> }
        </tbody>
      </table></div>
      @if (error()) { <p class="error" role="alert" style="margin-top:12px">{{ error() }}</p> }
    </section>

    <dialog #dialog aria-labelledby="schedule-title">
      <form class="dialog-body" (ngSubmit)="save()">
        <div class="dialog-head"><h2 id="schedule-title">Add a weekly sitting</h2>
          <button class="ghost" type="button" (click)="close()" aria-label="Close"><app-icon name="x" [size]="18" /></button></div>
        <div class="field"><label for="s-pair">Doctor and chamber</label>
          <select id="s-pair" name="pair" [(ngModel)]="form.pair">
            @for (p of pairs(); track $index) { <option [ngValue]="$index">{{ p.doctorName }} · {{ p.chamberName }}</option> }
          </select></div>
        <div class="field"><span class="label">Days</span>
          <div class="day-picks">
            @for (d of week; track d) {
              <label class="check-pill"><input type="checkbox" [checked]="form.days.includes(d)" (change)="toggle(d)"> {{ d.slice(0, 3) }}</label>
            }
          </div></div>
        <div class="form-grid">
          <div class="field"><label for="s-time">Starts at</label><input id="s-time" name="time" type="time" [(ngModel)]="form.startTime" required></div>
          <div class="field"><label for="s-length">Length (minutes)</label><input id="s-length" name="length" type="number" min="15" max="720" [(ngModel)]="form.durationMinutes"></div>
          <div class="field"><label for="s-cap">Serials per session</label><input id="s-cap" name="cap" type="number" min="1" max="300" [(ngModel)]="form.maxPatients"></div>
        </div>
        @if (formError()) { <p class="error" role="alert">{{ formError() }}</p> }
        <div class="dialog-actions"><button type="button" (click)="close()">Cancel</button><button class="primary" type="submit" [disabled]="busy()">Add sitting</button></div>
      </form>
    </dialog>
  `,
})
export class AdminSchedulesPage implements OnInit {
  private readonly api = inject(Api);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  readonly week = WEEK;
  readonly rows = signal<ScheduleRow[]>([]);
  readonly doctors = signal<DoctorRow[]>([]);
  readonly pairs = computed(() => this.doctors().flatMap((d) => d.chambers.map((c) => ({ doctorId: d.doctorId, doctorName: d.name, chamberId: c.chamberId, chamberName: c.chamberName }))));
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly formError = signal<string | null>(null);
  form = this.blank();

  async ngOnInit() { await this.load(); }

  clock(t: string) {
    const [h, m] = t.split(':').map(Number);
    return `${h % 12 === 0 ? 12 : h % 12}:${String(m).padStart(2, '0')} ${h < 12 ? 'AM' : 'PM'}`;
  }

  hours = (m: number) => (m % 60 === 0 ? `${m / 60} h` : `${Math.floor(m / 60)} h ${m % 60} min`);

  toggle(d: Weekday) { this.form.days = this.form.days.includes(d) ? this.form.days.filter((x) => x !== d) : [...this.form.days, d]; }

  openForm() { this.form = this.blank(); this.formError.set(null); this.dialog().nativeElement.showModal(); }

  close() { this.dialog().nativeElement.close(); }

  async save() {
    const pair = this.pairs()[this.form.pair];
    this.busy.set(true);
    this.formError.set(null);
    try {
      await this.api.createSchedule({ doctorId: pair.doctorId, chamberId: pair.chamberId, days: this.form.days,
        startTime: this.form.startTime.length === 5 ? `${this.form.startTime}:00` : this.form.startTime,
        durationMinutes: Number(this.form.durationMinutes), maxPatients: Number(this.form.maxPatients) });
      this.close();
      await this.load();
    } catch (e) {
      this.formError.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  async remove(s: ScheduleRow) {
    this.error.set(null);
    try { await this.api.removeSchedule(s.id); await this.load(); } catch (e) { this.error.set(problemMessage(e)); }
  }

  private async load() {
    const [rows, doctors] = await Promise.all([this.api.schedules(), this.api.adminDoctors()]);
    this.rows.set(rows);
    this.doctors.set(doctors);
  }

  private blank() { return { pair: 0, days: ['Sunday', 'Tuesday', 'Thursday'] as Weekday[], startTime: '17:00', durationMinutes: 180, maxPatients: 40 }; }
}
