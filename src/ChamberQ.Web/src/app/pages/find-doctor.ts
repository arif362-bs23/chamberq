import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, ElementRef, OnDestroy, OnInit, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { Auth } from '../core/auth';
import { BookingFor, BookingForPicker } from '../core/booking-for';
import { PatientLocation, directionsUrl, distanceLabel } from '../core/location';
import { CatalogueView, DoctorCard, DoctorSearch, MySerial, SpecialtyView } from '../core/models';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { DoctorDetails } from './doctor-details';
import { DAYS_AHEAD, ISO_DATE, dayLabel, localIsoDate } from './when';

/** Common reasons people visit a doctor: one tap searches by health problem. */
const COMMON_PROBLEMS = ['Fever', 'Cough', 'Chest pain', 'Back pain', 'Skin rash', 'Diabetes', 'Toothache', 'Anxiety'];

/**
 * Doctor discovery for patients: search by doctor, specialty or health problem, browse by category,
 * filter by day, gender and fee, and take a serial from the result or the doctor's profile.
 */
@Component({
  selector: 'app-find-doctor',
  imports: [DatePipe, DecimalPipe, RouterLink, Avatar, Icon, BookingForPicker, DoctorDetails],
  template: `
    <section class="finder" aria-labelledby="find-title">
      <div class="hero">
        <ng-content select="[hero-top]" />
        <h2 id="find-title" class="hero-title">Who would you like to see?</h2>
        <div class="search-box">
          <app-icon name="search" [size]="20" />
          <input type="search" aria-label="Search doctors, specialties or health problems" placeholder="Search a doctor, specialty or health problem"
                 [value]="query()" (input)="type($any($event.target).value)">
          @if (query()) { <button class="ghost" type="button" aria-label="Clear search" (click)="type('')"><app-icon name="x" [size]="16" /></button> }
        </div>
        <div class="hero-chips" aria-label="Common health problems">
          @for (p of problems; track p) {
            <button type="button" [class.active]="query().toLowerCase() === p.toLowerCase()" (click)="type(query().toLowerCase() === p.toLowerCase() ? '' : p)">{{ p }}</button>
          }
        </div>
      </div>
      <ng-content select="[after-hero]" />

      @if (catalogue()) {
        <div class="section-title"><h2>Browse by specialty</h2>
          @if (category()) { <button class="link small" type="button" (click)="pickCategory(category()!)">Show all</button> }</div>
        <div class="category-row" role="list" aria-label="Browse by category">
          @for (c of categories(); track c.name) {
            <button type="button" role="listitem" class="category-tile" [class.active]="category() === c.name" [attr.aria-pressed]="category() === c.name"
                    (click)="pickCategory(c.name)">
              <span class="category-icon"><app-icon [name]="c.icon" [size]="20" /></span>
              <span class="category-text"><b>{{ c.name }}</b><span>{{ c.doctors }} {{ c.doctors === 1 ? 'doctor' : 'doctors' }}</span></span>
            </button>
          }
        </div>
        @if (category()) {
          <div class="specialty-chips" aria-label="Specialties">
            <button type="button" class="chip-button" [class.active]="!specialty()" (click)="pickSpecialty(null)">All</button>
            @for (s of specialtiesInCategory(); track s.key) {
              <button type="button" class="chip-button" [class.active]="specialty() === s.key" (click)="pickSpecialty(s.key)">
                {{ s.name }} <span class="count">{{ s.doctors }}</span></button>
            }
          </div>
        }
      }

      <div class="toolbar" role="toolbar" aria-label="Sort and filter doctors">
        <button type="button" class="filter-toggle" [class.on]="moreOpen() || moreCount()" [attr.aria-expanded]="moreOpen()" aria-controls="more-filters"
                (click)="moreOpen.set(!moreOpen())">
          <app-icon name="sliders" [size]="16" /> Filters @if (moreCount()) { <span class="count-badge">{{ moreCount() }}</span> }
        </button>
      </div>
      @if (moreOpen()) {
        <div class="more-filters" id="more-filters">
          <div class="field"><span class="label" id="sort-label">Show first</span>
            <div class="segmented" role="group" aria-labelledby="sort-label">
              <button type="button" [class.active]="sort() === 'soonest'" [attr.aria-pressed]="sort() === 'soonest'" (click)="sortBy('soonest')">
                <app-icon name="clock" [size]="15" /> Soonest</button>
              <button type="button" [class.active]="sort() === 'nearest'" [attr.aria-pressed]="sort() === 'nearest'" (click)="sortBy('nearest')">
                <app-icon name="mapPin" [size]="15" /> Nearest</button>
            </div>
          </div>
          <div class="field span-2"><span class="label" id="when-label">When</span>
            <div class="segmented three when-filter" role="group" aria-labelledby="when-label">
              <!-- "Any day" shows every day; tapping it also opens a calendar to narrow to one date, which then becomes its label. -->
              <span class="any-day">
                <button type="button" [class.active]="when() === 'any' || pickedDate()" [attr.aria-pressed]="when() === 'any' || !!pickedDate()"
                        [attr.aria-label]="pickedDate() ? 'Day: ' + pickedLabel() + '. Choose another date' : 'Any day. Choose a date'" (click)="openCalendar()">
                  <app-icon name="calendar" [size]="15" /> {{ pickedDate() ? pickedLabel() : 'Any day' }}
                </button>
                <input #calendar type="date" tabindex="-1" aria-hidden="true" [min]="dateRange().min" [max]="dateRange().max" [value]="pickedDate() ?? ''"
                       (change)="pickDate($any($event.target).value)">
              </span>
              <button type="button" [class.active]="when() === 'today'" [attr.aria-pressed]="when() === 'today'" (click)="set(when, 'today')">Today</button>
              <button type="button" [class.active]="when() === 'tomorrow'" [attr.aria-pressed]="when() === 'tomorrow'" (click)="set(when, 'tomorrow')">Tomorrow</button>
            </div>
          </div>
          @if (catalogue()?.areas?.length) {
            <div class="field"><label for="area">Area</label>
              <select id="area" [value]="area()" (change)="set(area, $any($event.target).value)">
                <option value="">All areas</option>
                @for (a of catalogue()!.areas; track a) { <option [value]="a">{{ a }}</option> }
              </select></div>
          }
          <div class="field"><label for="gender">Doctor</label>
            <select id="gender" [value]="gender()" (change)="set(gender, $any($event.target).value)">
              <option value="">Any</option><option value="female">Female doctor</option><option value="male">Male doctor</option>
            </select></div>
          <div class="field"><label for="fee">Fee up to</label>
            <select id="fee" [value]="maxFee() ?? ''" (change)="set(maxFee, $any($event.target).value ? +$any($event.target).value : null)">
              <option value="">Any fee</option>
              @for (f of fees; track f) { <option [value]="f">৳{{ f | number }}</option> }
            </select></div>
        </div>
      }
      @switch (location.state()) {
        @case ('asking') { <p class="notice" role="status">Finding your location…</p> }
        @case ('denied') { <p class="notice warn" role="status">Location is off for this site, so we can't sort by distance. Choose an area under Filters, or allow location in the browser's site settings.</p> }
        @case ('unsupported') { @if (sort() === 'nearest') { <p class="notice warn" role="status">This browser can't share your location. Choose an area under Filters.</p> } }
        @default {}
      }

      <div class="results-head">
        <p aria-live="polite"><b>{{ loading() ? 'Searching…' : doctors().length + (doctors().length === 1 ? ' doctor' : ' doctors') }}</b>
          @if (summary()) { <span class="muted"> · {{ summary() }}</span> }
          @if (filtered()) { <button class="link small" type="button" (click)="reset()">Clear</button> }</p>
        <app-booking-for class="inline-picker" />
      </div>

      <div class="doctor-list">
      @for (d of doctors(); track d.doctorId) {
        <article class="doctor-card">
          <a class="doctor-main" [href]="'/patient/doctors/' + d.doctorId" (click)="show($event, d)" aria-haspopup="dialog" [attr.aria-label]="'View details of ' + d.name">
            <app-avatar [name]="d.name" [src]="d.photoUrl" [size]="60" />
            <div class="doctor-info">
              <b class="doctor-name">{{ d.name }}</b>
              <span class="doctor-spec">{{ d.specialty }}</span>
              <span class="doctor-facts">
                @if (d.experienceYears) { <span><app-icon name="award" [size]="14" /> {{ d.experienceYears }} yrs</span> }
                @if (d.fee) { <span><app-icon name="wallet" [size]="14" /> ৳{{ d.fee | number }}</span> }
                @if (d.qualifications) { <span class="quals-inline">{{ d.qualifications }}</span> }
              </span>
            </div>
          </a>
          @if (d.chambers[0]; as c) {
            <div class="chamber-row">
              <app-icon name="mapPin" [size]="15" />
              <span class="chamber-text"><b>{{ c.name }}</b>{{ c.area ? ' · ' + c.area : '' }}
                @if (d.chambers.length > 1) { <span class="muted"> · +{{ d.chambers.length - 1 }} more</span> }</span>
              @if (c.distanceKm !== null) { <span class="distance">{{ distanceLabel(c.distanceKm) }}</span> }
              <a [href]="directionsUrl(c)" target="_blank" rel="noopener noreferrer">Directions</a>
            </div>
          }
          <div class="doctor-next">
            @if (d.nextSession; as n) {
              <span class="next-label">Next session</span>
              <b class="next-when">{{ dayLabel(n.start) }}, {{ n.start | date: 'h:mm a' }}</b>
              <span class="next-meta">{{ n.chamber }} · {{ n.maxPatients - n.booked }} serials left{{ n.nowServing ? ' · now seeing ' + n.nowServing : '' }}</span>
              <button class="primary" type="button" [disabled]="busy() || auth.session().needsProfile || booking.holds(serials(), n.sessionId) || n.booked >= n.maxPatients"
                      (click)="take(n.sessionId)">{{ booking.action(serials(), n) }}</button>
              @if (d.upcomingSessions > 1) { <a class="small" [href]="'/patient/doctors/' + d.doctorId" (click)="show($event, d)" aria-haspopup="dialog">{{ d.upcomingSessions - 1 }} more sessions</a> }
            } @else {
              <span class="next-meta">No sessions in the next two weeks</span>
              <a class="btn" [href]="'/patient/doctors/' + d.doctorId" (click)="show($event, d)" aria-haspopup="dialog">View details</a>
            }
          </div>
        </article>
      } @empty {
        @if (!loading()) {
          <div class="card empty-state">
            <p><b>No doctor matches.</b></p>
            <p>Try another word, a different day or fee, or <button class="link" type="button" (click)="reset()">see all doctors</button>.</p>
          </div>
        }
      }
      </div>
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    </section>

    <dialog #details class="doctor-dialog" [attr.aria-label]="(selected()?.name ?? 'Doctor') + ' details'" (close)="closed()"
            (click)="backdropClose($event)">
      <div class="doctor-dialog-bar">
        <a class="small" [routerLink]="['/patient/doctors', selected()?.doctorId]" (click)="details.close()">Open as a page</a>
        <button class="ghost" type="button" (click)="details.close()" aria-label="Close"><app-icon name="x" [size]="20" /></button>
      </div>
      @if (selected(); as d) { <app-doctor-details [doctorId]="d.doctorId" (booked)="changed = true" /> }
    </dialog>
  `,
})
export class FindDoctor implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  readonly auth = inject(Auth);
  readonly booking = inject(BookingFor);
  readonly location = inject(PatientLocation);
  /** The patient's serials, so a session they already hold shows as taken. */
  readonly serials = input<MySerial[]>([]);
  readonly booked = output<void>();

  readonly problems = COMMON_PROBLEMS;
  readonly fees = [500, 800, 1000, 1500];
  readonly dayLabel = dayLabel;
  readonly directionsUrl = directionsUrl;
  readonly distanceLabel = distanceLabel;

  readonly catalogue = signal<CatalogueView | null>(null);
  readonly doctors = signal<DoctorCard[]>([]);
  readonly query = signal('');
  readonly category = signal<string | null>(null);
  readonly specialty = signal<string | null>(null);
  /** 'any', 'today', 'tomorrow' or a picked date as yyyy-MM-dd. */
  readonly when = signal('any');
  readonly pickedDate = computed(() => (ISO_DATE.test(this.when()) ? this.when() : null));
  /** Sessions are listed two weeks ahead (DoctorDirectory.DaysAhead), so the picker offers today to 13 days on. */
  readonly pickedLabel = computed(() => (this.pickedDate() ? dayLabel(`${this.pickedDate()}T12:00:00`) : ''));
  readonly dateRange = computed(() => ({ min: localIsoDate(0), max: localIsoDate(DAYS_AHEAD - 1) }));
  readonly gender = signal('');
  readonly maxFee = signal<number | null>(null);
  readonly area = signal('');
  readonly sort = signal<'soonest' | 'nearest'>('soonest');
  readonly moreOpen = signal(false);
  /** How many of the filters behind the Filters button are set. */
  /** How many filters in the panel differ from their defaults (soonest, any day, all areas, any doctor, any fee). */
  readonly moreCount = computed(() =>
    [this.sort() === 'nearest', this.when() !== 'any', this.area(), this.gender(), this.maxFee()].filter((v) => !!v).length);
  /** The doctor shown in the details popup. */
  readonly selected = signal<DoctorCard | null>(null);
  private readonly details = viewChild.required<ElementRef<HTMLDialogElement>>('details');
  /** Only present while the Filters panel is open. */
  private readonly calendar = viewChild<ElementRef<HTMLInputElement>>('calendar');
  /** A serial was taken in the popup: refresh when it closes. */
  changed = false;
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  /** One tile per category, with the first specialty's icon and the doctors across it. */
  readonly categories = computed(() => {
    const cat = this.catalogue();
    if (!cat) return [];
    return cat.categories.map((name) => {
      const specs = cat.specialties.filter((s) => s.category === name);
      return { name, icon: specs[0]?.icon ?? 'stethoscope', doctors: specs.reduce((n, s) => n + s.doctors, 0) };
    }).filter((c) => c.doctors > 0);
  });
  readonly specialtiesInCategory = computed<SpecialtyView[]>(() =>
    (this.catalogue()?.specialties ?? []).filter((s) => s.category === this.category()));
  readonly filtered = computed(() => !!(this.query() || this.category() || this.when() !== 'any' || this.gender() || this.maxFee() || this.area()));
  readonly summary = computed(() => {
    const parts: string[] = [];
    const spec = this.catalogue()?.specialties.find((s) => s.key === this.specialty());
    if (spec) parts.push(spec.name); else if (this.category()) parts.push(this.category()!);
    if (this.query()) parts.push(`“${this.query()}”`);
    if (this.area()) parts.push(`in ${this.area()}`);
    if (this.sort() === 'nearest' && this.location.position()) parts.push('nearest first');
    const picked = this.pickedDate();
    if (picked) parts.push(dayLabel(`${picked}T12:00:00`));
    else if (this.when() !== 'any') parts.push(this.when());
    return parts.join(' · ');
  });

  private timer?: ReturnType<typeof setTimeout>;
  private request = 0;

  async ngOnInit() {
    await Promise.all([this.booking.load(), this.api.catalogue().then((c) => this.catalogue.set(c)).catch(() => undefined), this.search()]);
  }

  ngOnDestroy() { clearTimeout(this.timer); }

  type(value: string) {
    this.query.set(value);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.search(), 250);
  }

  set<T>(target: { set(v: T): void }, value: T) {
    target.set(value);
    void this.search();
  }

  /**
   * "Any day": show every day, and open the calendar so the patient can narrow to one date.
   * Closing the calendar without choosing leaves the search on any day.
   */
  openCalendar() {
    if (this.when() !== 'any' && !this.pickedDate()) this.set(this.when, 'any');
    const input = this.calendar()?.nativeElement;
    if (!input) return;
    try {
      input.showPicker();
    } catch {
      input.focus(); // Older browsers without showPicker(): the field takes the focus instead.
    }
  }

  /** A picked date that is today or tomorrow selects that button instead; clearing the picker means any day. */
  pickDate(value: string) {
    if (!ISO_DATE.test(value)) return this.set(this.when, 'any');
    this.set(this.when, value === localIsoDate(0) ? 'today' : value === localIsoDate(1) ? 'tomorrow' : value);
  }

  async sortBy(sort: 'soonest' | 'nearest') {
    this.sort.set(sort);
    if (sort === 'nearest' && !(await this.location.request())) {
      this.sort.set('soonest');
    }
    void this.search();
  }

  /** Plain click opens the popup; Ctrl/Cmd/middle click still opens the shareable page in a new tab. */
  show(event: MouseEvent, d: DoctorCard) {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
    event.preventDefault();
    this.selected.set(d);
    this.changed = false;
    this.details().nativeElement.showModal();
  }

  /** A click on the dimmed backdrop (the dialog element itself, outside its content) closes it. */
  backdropClose(event: MouseEvent) {
    if (event.target === this.details().nativeElement) this.details().nativeElement.close();
  }

  closed() {
    if (this.changed) {
      this.changed = false;
      this.booked.emit();
      void this.search();
    }
  }

  pickCategory(name: string) {
    this.category.set(this.category() === name ? null : name);
    this.specialty.set(null);
    void this.search();
  }

  pickSpecialty(key: string | null) {
    this.specialty.set(key);
    void this.search();
  }

  reset() {
    this.query.set('');
    this.category.set(null);
    this.specialty.set(null);
    this.when.set('any');
    this.gender.set('');
    this.maxFee.set(null);
    this.area.set('');
    void this.search();
  }

  async take(sessionId: string) {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.booking.take(sessionId);
      this.booked.emit();
      await this.search();
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  /** Latest request wins, so a slow earlier search can't overwrite a newer one. */
  async search() {
    const id = ++this.request;
    const s: DoctorSearch = {
      q: this.query().trim(), specialty: this.specialty() ?? undefined, category: this.specialty() ? undefined : this.category() ?? undefined,
      gender: this.gender(), when: this.when(), maxFee: this.maxFee(), area: this.area(),
    };
    const near = this.location.position();
    if (near) Object.assign(s, { lat: near.lat, lng: near.lng, sort: this.sort() });
    this.loading.set(true);
    try {
      const found = await this.api.findDoctors(s);
      if (id === this.request) this.doctors.set(found);
    } catch (e) {
      if (id === this.request) this.error.set(problemMessage(e));
    } finally {
      if (id === this.request) this.loading.set(false);
    }
  }
}
