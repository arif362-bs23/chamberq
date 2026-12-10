import { Component, ElementRef, OnInit, inject, signal, viewChild } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Api, ChamberLocation, problemMessage } from '../core/api';
import { ChamberRow } from '../core/models';
import { Icon } from '../shell/icon';

@Component({
  selector: 'app-admin-chambers',
  imports: [FormsModule, NgTemplateOutlet, Icon],
  template: `
    <div class="page-head">
      <div><h1>Chambers</h1><p>Places where your doctors see patients.</p></div>
      <button class="primary" type="button" (click)="openForm()"><app-icon name="plus" [size]="18" /> Add chamber</button>
    </div>

    <div class="chamber-cards">
      @for (c of chambers(); track c.id) {
        <article class="card chamber-card">
          <div class="row" style="justify-content:space-between">
            <span class="marker" style="width:40px;height:40px;border-radius:12px;display:grid;place-items:center;background:var(--brand-soft);color:var(--brand)"><app-icon name="building" /></span>
            <span class="chip">{{ c.timeZone }}</span>
          </div>
          <div><h2>{{ c.name }}</h2><p class="muted small">{{ c.address }}</p></div>
          <div class="location-line">
            @if (c.latitude !== null) {
              <span class="chip ok"><app-icon name="mapPin" [size]="12" /> {{ c.area || 'On the map' }}</span>
            } @else {
              <span class="chip warn"><app-icon name="mapPin" [size]="12" /> No map location</span>
            }
            <button class="link small" type="button" (click)="openLocation(c)">{{ c.latitude !== null ? 'Edit location' : 'Set location' }}</button>
          </div>
          <div class="counts"><span><b>{{ c.doctors }}</b>doctors</span><span><b>{{ c.assistants }}</b>assistants</span></div>
          <label class="switch" [for]="'ci-' + c.id">
            <input [id]="'ci-' + c.id" type="checkbox" [checked]="c.requiresCheckIn" (change)="setCheckIn(c, $any($event.target).checked)">
            <span><b>Require check-in</b><br><span class="muted small">Default for new sessions: only patients who have arrived are called.</span></span>
          </label>
        </article>
      } @empty {
        <div class="card empty-state">No chambers yet. Add the first one to start adding doctors.</div>
      }
    </div>
    @if (error()) { <p class="error" role="alert" style="margin-top:12px">{{ error() }}</p> }

    <dialog #dialog aria-labelledby="chamber-dialog-title">
      <form class="dialog-body" (ngSubmit)="save()">
        <div class="dialog-head"><h2 id="chamber-dialog-title">Add a chamber</h2>
          <button class="ghost" type="button" (click)="close()" aria-label="Close"><app-icon name="x" [size]="18" /></button></div>
        <div class="field"><label for="c-name">Name</label><input id="c-name" name="name" [(ngModel)]="form.name" placeholder="Dhanmondi Chamber" required></div>
        <div class="field"><label for="c-address">Address</label><input id="c-address" name="address" [(ngModel)]="form.address" placeholder="Road 27, Dhanmondi, Dhaka" required></div>
        <ng-container *ngTemplateOutlet="locationFields; context: { $implicit: form, p: 'new' }" />
        <label class="switch" for="c-checkin"><input id="c-checkin" name="checkin" type="checkbox" [(ngModel)]="form.requiresCheckIn">
          <span><b>Require check-in</b><br><span class="muted small">Only patients who have arrived are called. You can change this later.</span></span></label>
        @if (formError()) { <p class="error" role="alert">{{ formError() }}</p> }
        <div class="dialog-actions"><button type="button" (click)="close()">Cancel</button><button class="primary" type="submit" [disabled]="busy()">Add chamber</button></div>
      </form>
    </dialog>

    <dialog #locationDialog aria-labelledby="loc-title">
      <form class="dialog-body" (ngSubmit)="saveLocation()">
        <div class="dialog-head"><h2 id="loc-title">Location of {{ editing()?.name }}</h2>
          <button class="ghost" type="button" (click)="locationDialog.close()" aria-label="Close"><app-icon name="x" [size]="18" /></button></div>
        <p class="muted">Patients use this to find the nearest chamber and get directions.</p>
        <ng-container *ngTemplateOutlet="locationFields; context: { $implicit: loc, p: 'edit' }" />
        @if (formError()) { <p class="error" role="alert">{{ formError() }}</p> }
        <div class="dialog-actions"><button type="button" (click)="locationDialog.close()">Cancel</button><button class="primary" type="submit" [disabled]="busy()">Save location</button></div>
      </form>
    </dialog>

    <ng-template #locationFields let-f let-p="p">
      <div class="field"><label [for]="p + '-area'">Area</label>
        <input [id]="p + '-area'" name="area" [(ngModel)]="f.area" placeholder="Dhanmondi" maxlength="80">
        <span class="hint">The neighbourhood patients search by.</span></div>
      <div class="form-grid">
        <div class="field"><label [for]="p + '-lat'">Latitude</label><input [id]="p + '-lat'" name="lat" type="number" step="any" min="-90" max="90" [(ngModel)]="f.latitude" placeholder="23.7542"></div>
        <div class="field"><label [for]="p + '-lng'">Longitude</label><input [id]="p + '-lng'" name="lng" type="number" step="any" min="-180" max="180" [(ngModel)]="f.longitude" placeholder="90.3735"></div>
      </div>
      <p class="small muted">At the chamber? <button class="link" type="button" (click)="useHere(f)">Use my current location</button>.
        Or in Google Maps, right-click the chamber and copy the numbers.</p>
      @if (locating()) { <p class="small muted" role="status">Getting your location…</p> }
    </ng-template>
  `,
})
export class AdminChambersPage implements OnInit {
  private readonly api = inject(Api);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly locationDialog = viewChild.required<ElementRef<HTMLDialogElement>>('locationDialog');
  readonly editing = signal<ChamberRow | null>(null);
  readonly locating = signal(false);
  loc: ChamberLocation = { area: null, latitude: null, longitude: null };
  readonly chambers = signal<ChamberRow[]>([]);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly formError = signal<string | null>(null);
  form: { name: string; address: string; requiresCheckIn: boolean } & ChamberLocation = this.blank();

  async ngOnInit() { await this.load(); }

  openForm() {
    this.form = this.blank();
    this.formError.set(null);
    this.dialog().nativeElement.showModal();
  }

  close() { this.dialog().nativeElement.close(); }

  openLocation(c: ChamberRow) {
    this.editing.set(c);
    this.loc = { area: c.area, latitude: c.latitude, longitude: c.longitude };
    this.formError.set(null);
    this.locationDialog().nativeElement.showModal();
  }

  async saveLocation() {
    const c = this.editing();
    if (!c) return;
    this.busy.set(true);
    this.formError.set(null);
    try {
      await this.api.setChamberLocation(c.id, this.clean(this.loc));
      this.locationDialog().nativeElement.close();
      await this.load();
    } catch (e) {
      this.formError.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  /** The admin's own position, full precision: this is the chamber's address, not a patient's. */
  useHere(f: ChamberLocation) {
    if (!('geolocation' in navigator)) { this.formError.set('This browser cannot share its location.'); return; }
    this.locating.set(true);
    navigator.geolocation.getCurrentPosition(
      (p) => { f.latitude = +p.coords.latitude.toFixed(6); f.longitude = +p.coords.longitude.toFixed(6); this.locating.set(false); },
      () => { this.formError.set('Location is blocked for this site. Allow it in the browser settings, or type the numbers.'); this.locating.set(false); },
      { enableHighAccuracy: true, timeout: 15_000 });
  }

  private blank() { return { name: '', address: '', requiresCheckIn: false, area: null, latitude: null, longitude: null }; }

  /** Empty inputs mean "no value"; the server needs both coordinates or neither. */
  private clean(l: ChamberLocation): ChamberLocation {
    const num = (v: unknown) => (v === null || v === undefined || v === '' ? null : Number(v));
    return { area: l.area?.trim() || null, latitude: num(l.latitude), longitude: num(l.longitude) };
  }

  async save() {
    this.busy.set(true);
    this.formError.set(null);
    try {
      await this.api.createChamber({ ...this.form, ...this.clean(this.form) });
      this.close();
      await this.load();
    } catch (e) {
      this.formError.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  async setCheckIn(c: ChamberRow, required: boolean) {
    this.error.set(null);
    try {
      await this.api.setChamberCheckInDefault(c.id, required);
    } catch (e) {
      this.error.set(problemMessage(e));
    }
    await this.load();
  }

  private async load() { this.chambers.set(await this.api.adminChambers()); }
}
