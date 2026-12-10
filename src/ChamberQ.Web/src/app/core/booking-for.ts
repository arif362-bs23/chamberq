import { Component, ElementRef, Injectable, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from './api';
import { MySerial, PersonOption } from './models';
import { Icon } from '../shell/icon';

/** Who the patient is taking serials for (themselves or a family member), shared across the patient screens. */
@Injectable({ providedIn: 'root' })
export class BookingFor {
  private readonly api = inject(Api);
  readonly people = signal<PersonOption[]>([]);
  readonly selected = signal<string | null>(null);

  async load() {
    const people = await this.api.people().catch(() => []);
    this.people.set(people);
    if (!people.some((p) => p.patientId === this.selected())) {
      this.selected.set(people.find((p) => p.relation === 'self')?.patientId ?? people[0]?.patientId ?? null);
    }
  }

  /** Mirrors the server rule: one serial per person per session unless it was cancelled or missed. */
  holds = (serials: MySerial[], sessionId: string) => serials.some((s) => s.sessionId === sessionId && s.patientId === this.selected()
    && s.status !== 'Cancelled' && s.status !== 'NoShow');

  /** Button text for a bookable session. */
  action = (serials: MySerial[], s: { sessionId: string; booked: number; maxPatients: number }) => {
    if (this.holds(serials, s.sessionId)) return 'Serial taken';
    if (s.booked >= s.maxPatients) return 'Full';
    const p = this.person();
    return p && p.relation !== 'self' ? `Take serial for ${p.name.split(' ')[0]}` : 'Take serial';
  };

  take = (sessionId: string) => this.api.takeSerial(sessionId, this.selected());

  person = () => this.people().find((p) => p.patientId === this.selected()) ?? null;
  label = (p: PersonOption) => (p.relation === 'self' ? `Me (${p.name})` : `${p.name} (${p.relation})`);
}

@Component({
  selector: 'app-booking-for',
  imports: [FormsModule, Icon],
  template: `
    @if (booking.people().length) {
      <div class="field"><label for="for">Booking for</label>
        <select id="for" [value]="booking.selected() ?? ''" (change)="choose($any($event.target))">
          @for (p of booking.people(); track p.patientId) { <option [value]="p.patientId">{{ booking.label(p) }}</option> }
          <option value="__add">+ Add family member…</option>
        </select></div>
    }
    <dialog #family aria-labelledby="family-title" (close)="error.set(null)">
      <form class="dialog-body" (ngSubmit)="add()">
        <div class="dialog-head"><h2 id="family-title">Add a family member</h2>
          <button class="ghost" type="button" (click)="family.close()" aria-label="Close"><app-icon name="x" [size]="18" /></button></div>
        <p class="muted">Take serials for them from your account. They don't need a phone of their own.</p>
        <div class="field"><label for="fam-name">Full name</label><input id="fam-name" name="famName" [(ngModel)]="name" required></div>
        <div class="field"><label for="fam-rel">Relation</label>
          <select id="fam-rel" name="famRel" [(ngModel)]="relation">
            <option value="child">Child</option><option value="parent">Parent</option><option value="spouse">Spouse</option>
            <option value="sibling">Sibling</option><option value="other">Other</option>
          </select></div>
        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
        <div class="dialog-actions"><button type="button" (click)="family.close()">Cancel</button><button class="primary" type="submit">Add</button></div>
      </form>
    </dialog>
  `,
})
export class BookingForPicker {
  private readonly api = inject(Api);
  readonly booking = inject(BookingFor);
  readonly error = signal<string | null>(null);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('family');
  name = '';
  relation = 'child';

  choose(select: HTMLSelectElement) {
    if (select.value === '__add') {
      select.value = this.booking.selected() ?? '';
      this.name = '';
      this.relation = 'child';
      this.dialog().nativeElement.showModal();
      return;
    }
    this.booking.selected.set(select.value);
  }

  async add() {
    this.error.set(null);
    try {
      const person = await this.api.addFamilyMember(this.name.trim(), this.relation);
      this.booking.people.update((list) => [...list, person]);
      this.booking.selected.set(person.patientId);
      this.dialog().nativeElement.close();
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }
}
