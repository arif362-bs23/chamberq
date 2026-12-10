import { Component, ElementRef, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { AssistantRow, CreatedStaff, DoctorRow } from '../core/models';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { OneTimePassword } from './one-time-password';

@Component({
  selector: 'app-admin-assistants',
  imports: [FormsModule, Avatar, Icon, OneTimePassword],
  template: `
    <div class="page-head">
      <div><h1>Assistants</h1><p>Chamber assistants check patients in, add walk-ins and can run the queue.</p></div>
      <button class="primary" type="button" (click)="openForm()" [disabled]="!pairs().length"><app-icon name="plus" [size]="18" /> Add assistant</button>
    </div>
    @if (!pairs().length) { <p class="notice warn">Add a doctor first; every assistant works for a doctor at a chamber.</p> }

    <section class="card">
      <div class="table-wrap">
        <table>
          <thead><tr><th>Assistant</th><th>Works for</th><th>Account</th><th><span class="sr-only">Actions</span></th></tr></thead>
          <tbody>
            @for (a of assistants(); track a.userId + a.chamberName) {
              <tr>
                <td><div class="cell-main"><app-avatar [name]="a.name" [size]="38" /><div><b>{{ a.name }}</b><span>{{ a.email }}</span></div></div></td>
                <td>{{ a.doctorName }}<br><span class="muted small">{{ a.chamberName }}</span></td>
                <td>@if (a.lockedOut) { <span class="chip danger">Locked</span> } @else if (a.mustChangePassword) { <span class="chip warn">Invited</span> } @else { <span class="chip ok">Active</span> }</td>
                <td class="row-actions"><button class="link" type="button" (click)="reset(a)">Reset password</button></td>
              </tr>
            } @empty { <tr><td colspan="4" class="empty-state">No assistants yet.</td></tr> }
          </tbody>
        </table>
      </div>
    </section>

    <dialog #dialog (close)="created.set(null)" aria-labelledby="assistant-dialog-title">
      <div class="dialog-body">
        <div class="dialog-head">
          <h2 id="assistant-dialog-title">{{ created() ? created()!.name : 'Add an assistant' }}</h2>
          <button class="ghost" type="button" (click)="close()" aria-label="Close"><app-icon name="x" [size]="18" /></button>
        </div>
        @if (created(); as c) {
          <app-one-time-password [staff]="c" [heading]="resetMode() ? 'Password reset' : 'Assistant added'" (done)="close()" />
        } @else {
          <form class="stack" (ngSubmit)="save()">
            <div class="form-grid">
              <div class="field span-2"><label for="a-name">Full name</label><input id="a-name" name="name" [(ngModel)]="form.fullName" required></div>
              <div class="field span-2"><label for="a-email">Sign-in email</label><input id="a-email" name="email" type="email" [(ngModel)]="form.email" required></div>
              <div class="field span-2"><label for="a-pair">Works for</label>
                <select id="a-pair" name="pair" [(ngModel)]="form.pair">
                  @for (p of pairs(); track $index) { <option [ngValue]="$index">{{ p.doctorName }} · {{ p.chamberName }}</option> }
                </select></div>
            </div>
            @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
            <div class="dialog-actions"><button type="button" (click)="close()">Cancel</button>
              <button class="primary" type="submit" [disabled]="busy()">Add assistant</button></div>
          </form>
        }
      </div>
    </dialog>
  `,
})
export class AdminAssistantsPage implements OnInit {
  private readonly api = inject(Api);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  readonly assistants = signal<AssistantRow[]>([]);
  readonly doctors = signal<DoctorRow[]>([]);
  readonly created = signal<CreatedStaff | null>(null);
  readonly resetMode = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  /** Every doctor-at-chamber combination an assistant can be assigned to. */
  readonly pairs = computed(() => this.doctors().flatMap((d) =>
    d.chambers.map((c) => ({ doctorId: d.doctorId, doctorName: d.name, chamberId: c.chamberId, chamberName: c.chamberName }))));
  form = { fullName: '', email: '', pair: 0 };

  async ngOnInit() { await this.load(); }

  openForm() {
    this.form = { fullName: '', email: '', pair: 0 };
    this.created.set(null);
    this.resetMode.set(false);
    this.error.set(null);
    this.dialog().nativeElement.showModal();
  }

  async save() {
    const pair = this.pairs()[this.form.pair];
    this.busy.set(true);
    this.error.set(null);
    try {
      this.created.set(await this.api.createAssistant({ fullName: this.form.fullName, email: this.form.email, doctorId: pair.doctorId, chamberId: pair.chamberId }));
      await this.load();
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  async reset(a: AssistantRow) {
    try {
      this.created.set(await this.api.resetStaffPassword(a.userId));
      this.resetMode.set(true);
      this.dialog().nativeElement.showModal();
      await this.load();
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }

  close() { this.dialog().nativeElement.close(); }

  private async load() {
    const [assistants, doctors] = await Promise.all([this.api.adminAssistants(), this.api.adminDoctors()]);
    this.assistants.set(assistants);
    this.doctors.set(doctors);
  }
}
