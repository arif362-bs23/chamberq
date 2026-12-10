import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { Api, problemMessage } from '../core/api';
import { Auth } from '../core/auth';
import { BookingFor, BookingForPicker } from '../core/booking-for';
import { PatientLocation, directionsUrl, distanceLabel } from '../core/location';
import { DoctorProfile, MySerial, UpcomingSession } from '../core/models';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { dayLabel } from './when';

/** "16:30" (chamber local time) → "4:30 PM". */
function clock(hhmm: string): string {
  const [h, m] = hhmm.split(':').map(Number);
  return `${((h + 11) % 12) + 1}:${String(m).padStart(2, '0')} ${h < 12 ? 'AM' : 'PM'}`;
}

/**
 * A doctor's full profile for patients: who they are, what they treat, where and when they sit, with
 * Take serial. Shown in the doctor popup on the patient page and on the shareable /patient/doctors/:id page.
 */
@Component({
  selector: 'app-doctor-details',
  imports: [DatePipe, DecimalPipe, Avatar, Icon, BookingForPicker],
  template: `
    <div class="doctor-details">
      @if (doctor(); as d) {
        <section class="card profile-hero">
          <app-avatar [name]="d.name" [src]="d.photoUrl" [size]="96" />
          <div>
            <h1>{{ d.name }}</h1>
            @if (d.qualifications) { <p class="quals">{{ d.qualifications }}</p> }
            <div class="doctor-tags"><span class="chip brand">{{ d.specialty }}</span><span class="chip">{{ d.category }}</span></div>
          </div>
        </section>

        <div class="tiles fact-tiles">
          <div class="tile"><span class="tile-label"><app-icon name="award" [size]="16" /> Experience</span>
            <span class="tile-value">{{ d.experienceYears ?? '—' }}@if (d.experienceYears) {<small>years</small>}</span></div>
          <div class="tile"><span class="tile-label"><app-icon name="wallet" [size]="16" /> Consultation fee</span>
            <span class="tile-value">{{ d.fee ? '৳' + (d.fee | number) : '—' }}</span></div>
          <div class="tile"><span class="tile-label"><app-icon name="globe" [size]="16" /> Speaks</span>
            <span class="tile-value tile-text">{{ d.languages || '—' }}</span></div>
          <div class="tile"><span class="tile-label"><app-icon name="shield" [size]="16" /> BMDC registration</span>
            <span class="tile-value tile-text">{{ d.registrationNo }}</span></div>
        </div>

        @if (today(); as t) {
          <section class="today-card" [class.none]="!t.length" aria-labelledby="today-title">
            <p class="eyebrow" id="today-title">Today · {{ now | date: 'EEEE d MMMM' }}</p>
            @for (s of t; track s.sessionId) {
              <div class="today-row">
                <div class="today-main">
                  <b class="today-time">{{ s.start | date: 'h:mm a' }} – {{ s.end | date: 'h:mm a' }}
                    @if (s.status === 'InProgress') { <span class="chip ok live"><span class="dot"></span>Sitting now{{ s.nowServing ? ' · seeing ' + s.nowServing : '' }}</span> }
                    @else if (s.status === 'Paused') { <span class="chip warn">On a break</span> }</b>
                  <span class="today-place"><app-icon name="building" [size]="15" /> <b>{{ s.chamber }}</b></span>
                  <span class="today-address">{{ chamber(s.chamberId)?.address }}{{ s.area ? ' · ' + s.area : '' }}</span>
                  <span class="today-left">{{ s.maxPatients - s.booked }} of {{ s.maxPatients }} serials left</span>
                </div>
                <div class="today-actions">
                  <button class="primary" type="button" [disabled]="busy() || auth.session().needsProfile || booking.holds(serials(), s.sessionId) || s.booked >= s.maxPatients"
                          (click)="take(s.sessionId)">{{ booking.action(serials(), s) }}</button>
                  @if (chamber(s.chamberId); as c) { <a class="btn" [href]="directionsUrl(c)" target="_blank" rel="noopener noreferrer"><app-icon name="mapPin" [size]="16" /> Directions</a> }
                </div>
              </div>
            } @empty {
              <p class="today-none"><b>Not sitting today.</b>
                @if (nextAfterToday(); as n) { Next: {{ dayLabel(n.start) }}, {{ n.start | date: 'h:mm a' }} at {{ n.chamber }}. }
                @else { No sittings in the next two weeks. }</p>
            }
          </section>
        }

        <section class="card stack" aria-labelledby="week-title">
          <div class="card-head-row"><div><h2 id="week-title">Next 7 days</h2><p class="muted small">When and where {{ d.name }} sits. Tap Take serial to book.</p></div>
            <app-booking-for class="inline-picker" /></div>
          <ol class="week-list">
            @for (day of week(); track day.key) {
              <li class="week-day" [class.is-today]="day.isToday" [class.off]="!day.sessions.length">
                <span class="week-date"><b>{{ day.date | date: 'EEE' }}</b><span>{{ day.date | date: 'd MMM' }}</span></span>
                <div class="week-sittings">
                  @for (s of day.sessions; track s.sessionId) {
                    <div class="week-sitting">
                      <div class="week-info">
                        <b>{{ s.start | date: 'h:mm a' }} – {{ s.end | date: 'h:mm a' }}</b>
                        <span><b>{{ s.chamber }}</b>{{ s.area ? ', ' + s.area : '' }}</span>
                        <span class="muted small">{{ chamber(s.chamberId)?.address }} · {{ s.maxPatients - s.booked }} serials left</span>
                      </div>
                      <button class="primary small-btn" type="button" [disabled]="busy() || auth.session().needsProfile || booking.holds(serials(), s.sessionId) || s.booked >= s.maxPatients"
                              (click)="take(s.sessionId)">{{ booking.holds(serials(), s.sessionId) ? 'Taken' : s.booked >= s.maxPatients ? 'Full' : 'Take serial' }}</button>
                    </div>
                  } @empty { <span class="muted">No sitting</span> }
                </div>
              </li>
            }
          </ol>
          @if (later().length) {
            <details class="later"><summary>{{ later().length }} more {{ later().length === 1 ? 'sitting' : 'sittings' }} in the following week</summary>
              @for (s of later(); track s.sessionId) {
                <div class="week-sitting">
                  <div class="week-info"><b>{{ dayLabel(s.start) }}, {{ s.start | date: 'h:mm a' }} – {{ s.end | date: 'h:mm a' }}</b>
                    <span><b>{{ s.chamber }}</b>{{ s.area ? ', ' + s.area : '' }}</span></div>
                  <button class="primary small-btn" type="button" [disabled]="busy() || auth.session().needsProfile || booking.holds(serials(), s.sessionId) || s.booked >= s.maxPatients"
                          (click)="take(s.sessionId)">{{ booking.holds(serials(), s.sessionId) ? 'Taken' : s.booked >= s.maxPatients ? 'Full' : 'Take serial' }}</button>
                </div>
              }
            </details>
          }
          @if (taken()) { <p class="notice ok" role="status"><app-icon name="check" [size]="18" /> Serial taken. Your expected call time is under <b>My serials</b>.</p> }
        </section>

        <section class="card stack" aria-labelledby="where-title">
          <div class="card-head-row"><h2 id="where-title">Chambers</h2>
            @if (!location.position() && location.state() !== 'unsupported') {
              <button type="button" class="small-btn" (click)="locate()"><app-icon name="mapPin" [size]="16" /> Distance from me</button>
            }</div>
          @for (c of d.chambers; track c.id; let first = $first) {
            <div class="chamber-block">
              <div class="chamber-block-head">
                <span class="category-icon"><app-icon name="building" [size]="18" /></span>
                <div><b>{{ c.name }}</b>@if (first && c.distanceKm !== null && d.chambers.length > 1) { <span class="chip ok">Nearest</span> }
                  <span class="muted small">{{ c.address }}{{ c.area ? ' · ' + c.area : '' }}</span></div>
                @if (c.distanceKm !== null) { <span class="distance">{{ distanceLabel(c.distanceKm) }}</span> }
                <a class="btn small-btn" [href]="directionsUrl(c)" target="_blank" rel="noopener noreferrer">Directions</a>
              </div>
              <div class="usual">
                <span class="usual-label">Usual hours</span>
                @for (u of usual(c.id); track u.days) { <span class="usual-slot"><b>{{ u.days }}</b> {{ u.time }}</span> }
                @empty { <span class="muted small">{{ sittings(c.id) }}</span> }
              </div>
            </div>
          }
          @if (location.state() === 'denied') { <p class="small muted">Location is off for this site, so distances aren't shown.</p> }
        </section>

        @if (d.bio) {
          <section class="card stack"><h2>About</h2><p class="bio">{{ d.bio }}</p></section>
        }

        <section class="card stack">
          <div><h2>Conditions treated</h2><p class="muted">Common problems this specialty sees. Not sure? Start with Medicine.</p></div>
          <div class="problem-chips static">@for (c of d.treatsConditions; track c) { <span class="chip">{{ c }}</span> }</div>
        </section>



      } @else if (!error()) {
        <div class="card empty-state">Loading…</div>
      }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    </div>
  `,
})
export class DoctorDetails {
  private readonly api = inject(Api);
  readonly auth = inject(Auth);
  readonly booking = inject(BookingFor);
  readonly location = inject(PatientLocation);
  readonly doctorId = input.required<string>();
  /** A serial was taken here, so the page can refresh the patient's serials. */
  readonly booked = output<void>();
  readonly doctor = signal<DoctorProfile | null>(null);
  readonly serials = signal<MySerial[]>([]);
  readonly busy = signal(false);
  readonly taken = signal(false);
  readonly error = signal<string | null>(null);
  readonly dayLabel = dayLabel;
  readonly now = new Date();

  /** Today's sittings (empty array = not sitting today). */
  readonly today = computed(() => this.week()[0]?.sessions ?? null);
  /** Seven days from today, each with its sittings, so days off show too. */
  readonly week = computed(() => {
    const d = this.doctor();
    if (!d) return [];
    const start = new Date(); start.setHours(0, 0, 0, 0);
    return Array.from({ length: 7 }, (_, i) => {
      const date = new Date(start); date.setDate(start.getDate() + i);
      const next = new Date(date); next.setDate(date.getDate() + 1);
      const sessions = d.sessions.filter((s) => { const t = new Date(s.start); return t >= date && t < next; });
      return { key: date.toDateString(), date, isToday: i === 0, sessions };
    });
  });
  /** Sittings after the 7-day window (the API looks two weeks ahead). */
  readonly later = computed(() => {
    const end = new Date(); end.setHours(0, 0, 0, 0); end.setDate(end.getDate() + 7);
    return (this.doctor()?.sessions ?? []).filter((s) => new Date(s.start) >= end);
  });
  readonly nextAfterToday = computed<UpcomingSession | null>(() => this.week().slice(1).flatMap((w) => w.sessions)[0] ?? this.later()[0] ?? null);

  chamber = (id: string) => this.doctor()?.chambers.find((c) => c.id === id) ?? null;

  /** Weekly hours at a chamber, grouping days with the same times: "Sat, Mon, Wed · 4:00 – 7:00 PM". */
  usual(chamberId: string): { days: string; time: string }[] {
    const groups = new Map<string, string[]>();
    for (const w of this.doctor()?.weeklySittings.filter((x) => x.chamberId === chamberId) ?? []) {
      const time = `${clock(w.start)} – ${clock(w.end)}`;
      groups.set(time, [...(groups.get(time) ?? []), w.day.slice(0, 3)]);
    }
    return [...groups].map(([time, days]) => ({ days: days.join(', '), time }));
  }
  readonly directionsUrl = directionsUrl;
  readonly distanceLabel = distanceLabel;

  /** "Sat, Mon" style summary of the days in the next two weeks this doctor sits at a chamber. */
  sittings(chamberId: string): string {
    const days = [...new Set((this.doctor()?.sessions ?? []).filter((s) => s.chamberId === chamberId)
      .map((s) => new Date(s.start).toLocaleDateString(undefined, { weekday: 'short' })))];
    return days.length ? `No fixed weekly hours · next on ${days.join(', ')}` : 'No sittings in the next two weeks';
  }

  async locate() {
    if (await this.location.request()) this.doctor.set(await this.api.doctorProfile(this.doctorId(), this.location.position()));
  }

  constructor() {
    effect(() => {
      const id = this.doctorId();
      untracked(() => void this.load(id));
    });
  }

  private async load(id: string) {
    this.doctor.set(null);
    this.taken.set(false);
    this.error.set(null);
    try {
      const [doctor, serials] = await Promise.all([this.api.doctorProfile(id, this.location.position()), this.api.mySerials(), this.booking.load()]);
      this.doctor.set(doctor);
      this.serials.set(serials);
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }

  async take(sessionId: string) {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.booking.take(sessionId);
      const [doctor, serials] = await Promise.all([this.api.doctorProfile(this.doctorId(), this.location.position()), this.api.mySerials()]);
      this.doctor.set(doctor);
      this.serials.set(serials);
      this.taken.set(true);
      this.booked.emit();
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
