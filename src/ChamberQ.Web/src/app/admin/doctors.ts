import { Component, ElementRef, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { CatalogueView, ChamberRow, CreatedStaff, DoctorRow } from '../core/models';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { OneTimePassword } from './one-time-password';
import { DoctorProfessionalForm } from '../pages/doctor-professional';

@Component({
  selector: 'app-admin-doctors',
  imports: [FormsModule, Avatar, Icon, OneTimePassword, DoctorProfessionalForm],
  template: `
    <div class="page-head">
      <div><h1>Doctors</h1><p>Doctors who run sessions at your chambers.</p></div>
      <button class="primary" type="button" (click)="openForm()" [disabled]="!chambers().length"><app-icon name="plus" [size]="18" /> Add doctor</button>
    </div>
    @if (!chambers().length) { <p class="notice warn">Add a chamber first; every doctor works at one or more chambers.</p> }

    <section class="card">
      <div class="table-wrap">
        <table>
          <thead><tr><th>Doctor</th><th>Registration</th><th>Chambers</th><th class="num">Pace</th><th>Account</th><th><span class="sr-only">Actions</span></th></tr></thead>
          <tbody>
            @for (d of doctors(); track d.doctorId) {
              <tr>
                <td><div class="cell-main"><app-avatar [name]="d.name" [size]="38" /><div><b>{{ d.name }}</b><span>{{ d.specialty }} · {{ d.email }}</span></div></div></td>
                <td class="num">{{ d.registrationNo }}</td>
                <td><div class="row" style="gap:6px">@for (c of d.chambers; track c.chamberId) { <span class="chip">{{ c.chamberName }}</span> }</div></td>
                <td class="num">{{ d.paceMinutes }} min</td>
                <td>@if (d.lockedOut) { <span class="chip danger">Locked</span> } @else if (d.mustChangePassword) { <span class="chip warn">Invited</span> } @else { <span class="chip ok">Active</span> }</td>
                <td class="row-actions"><button class="link" type="button" (click)="editProfile(d)">Edit profile</button>
                  <button class="link" type="button" (click)="reset(d)">Reset password</button></td>
              </tr>
            } @empty { <tr><td colspan="6" class="empty-state">No doctors yet.</td></tr> }
          </tbody>
        </table>
      </div>
    </section>

    <dialog #profileDialog class="wide-dialog" aria-labelledby="profile-dialog-title" (close)="editing.set(null)">
      <div class="dialog-body">
        <div class="dialog-head"><div><h2 id="profile-dialog-title">{{ editing()?.name }}</h2>
          <p class="muted small">Experience, fee and the rest of the profile patients see.</p></div>
          <button class="ghost" type="button" (click)="profileDialog.close()" aria-label="Close"><app-icon name="x" [size]="18" /></button></div>
        @if (editing(); as d) {
          <app-doctor-professional [doctorId]="d.doctorId" [embedded]="true" (saved)="profileSaved()" (cancelled)="profileDialog.close()" />
        }
      </div>
    </dialog>

    <dialog #dialog (close)="closed()" aria-labelledby="doctor-dialog-title">
      <div class="dialog-body">
        <div class="dialog-head">
          <div><h2 id="doctor-dialog-title">{{ created() ? created()!.name : 'Add a doctor' }}</h2>
            @if (!created()) { <p class="muted small">They'll get a sign-in account with a temporary password.</p> }</div>
          <button class="ghost" type="button" (click)="close()" aria-label="Close"><app-icon name="x" [size]="18" /></button>
        </div>
        @if (created(); as c) {
          <app-one-time-password [staff]="c" [heading]="resetMode() ? 'Password reset' : 'Doctor added'" (done)="close()" />
        } @else {
          <form class="stack" (ngSubmit)="save()">
            <div class="form-grid">
              <div class="field span-2"><label for="d-name">Full name</label><input id="d-name" name="name" [(ngModel)]="form.fullName" placeholder="Dr. Kamal Uddin" required></div>
              <div class="field"><label for="d-spec">Specialty</label>
                <select id="d-spec" name="spec" [(ngModel)]="form.specialty" required>
                  <option value="" disabled>Choose a specialty</option>
                  @for (group of specialtyGroups(); track group.category) {
                    <optgroup [label]="group.category">@for (sp of group.items; track sp.key) { <option [value]="sp.key">{{ sp.name }}</option> }</optgroup>
                  }
                </select></div>
              <div class="field"><label for="d-reg">BMDC registration no.</label><input id="d-reg" name="reg" [(ngModel)]="form.registrationNo" placeholder="A-12345" required></div>
              <div class="field span-2"><label for="d-email">Sign-in email</label><input id="d-email" name="email" type="email" [(ngModel)]="form.email" required></div>
              <div class="field span-2"><span class="label">Chambers</span>
                <div class="check-list">
                  @for (c of chambers(); track c.id) {
                    <label class="check-pill"><input type="checkbox" [checked]="form.chamberIds.includes(c.id)" (change)="toggleChamber(c.id)"> {{ c.name }}</label>
                  }
                </div></div>
              <div class="field"><label for="d-pace">Starting pace (min per patient)</label><input id="d-pace" name="pace" type="number" min="2" max="60" [(ngModel)]="form.paceMinutes">
                <span class="hint">ChamberQ learns the real pace from each session.</span></div>
            </div>
            @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
            <div class="dialog-actions">
              <button type="button" (click)="close()">Cancel</button>
              <button class="primary" type="submit" [disabled]="busy()">Add doctor</button>
            </div>
          </form>
        }
      </div>
    </dialog>
  `,
})
export class AdminDoctorsPage implements OnInit {
  private readonly api = inject(Api);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  readonly doctors = signal<DoctorRow[]>([]);
  readonly chambers = signal<ChamberRow[]>([]);
  readonly created = signal<CreatedStaff | null>(null);
  readonly resetMode = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  form = this.blank();
  readonly catalogue = signal<CatalogueView | null>(null);
  /** Specialties grouped by category for the select. */
  readonly specialtyGroups = computed(() => {
    const c = this.catalogue();
    return c ? c.categories.map((category) => ({ category, items: c.specialties.filter((s) => s.category === category) })) : [];
  });

  async ngOnInit() { await this.load(); }

  openForm() {
    this.form = this.blank();
    this.form.chamberIds = this.chambers().length === 1 ? [this.chambers()[0].id] : [];
    this.created.set(null);
    this.resetMode.set(false);
    this.error.set(null);
    this.dialog().nativeElement.showModal();
  }

  toggleChamber(id: string) {
    this.form.chamberIds = this.form.chamberIds.includes(id) ? this.form.chamberIds.filter((c) => c !== id) : [...this.form.chamberIds, id];
  }

  async save() {
    this.busy.set(true);
    this.error.set(null);
    try {
      this.created.set(await this.api.createDoctor({ ...this.form, paceMinutes: Number(this.form.paceMinutes) }));
      await this.load();
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  readonly editing = signal<DoctorRow | null>(null);
  private readonly profileDialog = viewChild.required<ElementRef<HTMLDialogElement>>('profileDialog');

  editProfile(d: DoctorRow) {
    this.editing.set(d);
    this.profileDialog().nativeElement.showModal();
  }

  async profileSaved() {
    this.profileDialog().nativeElement.close();
    await this.load();
  }

  async reset(d: DoctorRow) {
    try {
      this.created.set(await this.api.resetStaffPassword(d.userId));
      this.resetMode.set(true);
      this.dialog().nativeElement.showModal();
      await this.load();
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }

  close() { this.dialog().nativeElement.close(); }

  /** Forget the one-time password as soon as the dialog closes. */
  closed() { this.created.set(null); }

  private async load() {
    const [doctors, chambers, catalogue] = await Promise.all([this.api.adminDoctors(), this.api.adminChambers(), this.api.catalogue()]);
    this.catalogue.set(catalogue);
    this.doctors.set(doctors);
    this.chambers.set(chambers);
  }

  private blank() { return { fullName: '', specialty: '', registrationNo: '', email: '', chamberIds: [] as string[], paceMinutes: 8 }; }
}
