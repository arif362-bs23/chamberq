import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { CatalogueView, MyDoctorProfile } from '../core/models';

/** The doctor's public profile: what patients see when they choose a doctor. */
@Component({
  selector: 'app-doctor-professional',
  imports: [FormsModule],
  template: `
    @if (form(); as f) {
      <form [class]="embedded() ? 'stack' : 'card narrow stack'" (ngSubmit)="save()">
        @if (!embedded()) {
          <div><h2>Professional profile</h2><p class="muted">Patients see this when they look for a doctor. A complete profile gets more serials.</p></div>
        }
        <div class="form-grid">
          <div class="field"><label for="p-spec">Specialty</label>
            <select id="p-spec" name="spec" [(ngModel)]="f.specialtyKey" required>
              @for (g of groups(); track g.category) {
                <optgroup [label]="g.category">@for (s of g.items; track s.key) { <option [value]="s.key">{{ s.name }}</option> }</optgroup>
              }
            </select></div>
          <div class="field"><label for="p-exp">Years of experience</label>
            <input id="p-exp" name="exp" type="number" inputmode="numeric" min="0" max="75" step="1" [(ngModel)]="experience" placeholder="12">
            <span class="hint">{{ sinceHint() }}</span></div>
        </div>
        <div class="field"><label for="p-quals">Qualifications</label>
          <input id="p-quals" name="quals" maxlength="200" [(ngModel)]="f.qualifications" placeholder="MBBS, FCPS (Medicine)"></div>
        <div class="field"><label for="p-bio">About you</label>
          <textarea id="p-bio" name="bio" rows="4" maxlength="1000" [(ngModel)]="f.bio" placeholder="Your experience, special interests and the hospitals you've worked at."></textarea>
          <span class="hint">{{ (f.bio ?? '').length }}/1000</span></div>
        <div class="form-grid">
          <div class="field"><label for="p-fee">Consultation fee (৳)</label>
            <input id="p-fee" name="fee" type="number" min="0" max="100000" step="50" [(ngModel)]="f.consultationFee" placeholder="800"></div>
          <div class="field"><label for="p-gender">Gender</label>
            <select id="p-gender" name="gender" [(ngModel)]="f.gender">
              <option [ngValue]="null">Prefer not to say</option><option value="female">Female</option><option value="male">Male</option>
            </select><span class="hint">Some patients prefer a female or male doctor.</span></div>
        </div>
        <div class="field"><label for="p-lang">Languages</label>
          <input id="p-lang" name="lang" maxlength="100" [(ngModel)]="f.languages" placeholder="Bangla, English"></div>
        <p class="small muted">BMDC registration: <b>{{ f.registrationNo }}</b>{{ doctorId() ? '' : ' (ask your admin to correct it)' }}.</p>
        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
        @if (saved()) { <p class="ok-text" role="status">Saved. Patients see the update straight away.</p> }
        <div class="row" style="gap:10px; justify-content:flex-end">
          @if (embedded()) { <button type="button" (click)="cancelled.emit()">Cancel</button> }
          <button class="primary" type="submit" [disabled]="busy()">Save profile</button>
        </div>
      </form>
    }
  `,
})
export class DoctorProfessionalForm implements OnInit {
  private readonly api = inject(Api);
  /** Set when an admin edits one of their doctors; empty = the signed-in doctor's own profile. */
  readonly doctorId = input<string | null>(null);
  /** Inside a dialog: no card or heading, and a Cancel button. */
  readonly embedded = input(false);
  readonly saved$ = output<void>({ alias: 'saved' });
  readonly cancelled = output<void>();
  /** Entered in years; stored as the year practice began, so it grows by itself every January. */
  experience: number | null = null;
  readonly form = signal<MyDoctorProfile | null>(null);
  readonly catalogue = signal<CatalogueView | null>(null);
  readonly groups = computed(() => {
    const c = this.catalogue();
    return c ? c.categories.map((category) => ({ category, items: c.specialties.filter((s) => s.category === category) })) : [];
  });
  readonly busy = signal(false);
  readonly saved = signal(false);
  readonly error = signal<string | null>(null);
  readonly year = new Date().getFullYear();

  sinceHint(): string {
    const years = this.experience === null || (this.experience as unknown) === '' ? null : Number(this.experience);
    return years === null || Number.isNaN(years) ? 'Shown to patients, e.g. "12 yrs experience".'
      : `Practising since ${this.year - years}. It goes up by itself every year.`;
  }

  async ngOnInit() {
    try {
      const id = this.doctorId();
      const [profile, catalogue] = await Promise.all([id ? this.api.doctorProfileForAdmin(id) : this.api.myDoctorProfile(), this.api.catalogue()]);
      this.catalogue.set(catalogue);
      this.form.set({ ...profile });
      this.experience = profile.practiceSinceYear ? this.year - profile.practiceSinceYear : null;
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }

  async save() {
    const f = this.form();
    if (!f) return;
    this.busy.set(true);
    this.saved.set(false);
    this.error.set(null);
    const num = (v: unknown) => (v === null || v === undefined || v === '' ? null : Number(v));
    const text = (v: string | null) => v?.trim() || null;
    const years = num(this.experience);
    const body = {
      specialtyKey: f.specialtyKey, qualifications: text(f.qualifications), practiceSinceYear: years === null ? null : this.year - years, bio: text(f.bio),
      languages: text(f.languages), consultationFee: num(f.consultationFee), gender: f.gender || null,
    };
    try {
      const id = this.doctorId();
      await (id ? this.api.updateDoctorProfileForAdmin(id, body) : this.api.updateMyDoctorProfile(body));
      this.saved.set(true);
      this.saved$.emit();
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
