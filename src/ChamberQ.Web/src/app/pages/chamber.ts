import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { ChamberAssignment, ChamberSessionSummary, StaffEntry, StaffQueueView } from '../core/models';
import { QueueHub } from '../core/queue-hub';
import { Icon } from '../shell/icon';

const STATUS_LABEL: Record<string, string> = { Open: 'Not started', InProgress: 'In progress', Paused: 'On a break', Closed: 'Closed', Cancelled: 'Cancelled' };
const STATUS_TONE: Record<string, string> = { Open: 'brand', InProgress: 'ok live', Paused: 'warn', Closed: '', Cancelled: 'danger' };

const isFinished = (s: ChamberSessionSummary) => s.status === 'Closed' || s.status === 'Cancelled';
const isRunning = (s: ChamberSessionSummary) => s.status === 'InProgress' || s.status === 'Paused';
/** Local calendar day, so "today" matches the chamber's wall clock rather than UTC. */
const dayKey = (d: Date) => `${d.getFullYear()}-${d.getMonth()}-${d.getDate()}`;

@Component({
  selector: 'app-chamber',
  imports: [DatePipe, FormsModule, Icon, NgTemplateOutlet],
  template: `
    <div class="console">
      <aside class="stack">
        <div class="card stack">
          <div class="card-head" style="margin-bottom:0"><h2>Sessions</h2></div>
          <details class="disclosure">
            <summary><app-icon name="plus" [size]="18" /> Open a new session</summary>
            <form class="stack" (ngSubmit)="openSession()" style="margin-top:8px">
              <div class="field"><label for="assignment">Doctor and chamber</label>
                <select id="assignment" name="assignment" [(ngModel)]="assignmentIndex">
                  @for (a of assignments(); track $index) { <option [ngValue]="$index">{{ a.doctorName }} · {{ a.chamberName }}</option> }
                </select></div>
              <div class="form-grid">
                <div class="field"><label for="startsIn">Starts in (min)</label><input id="startsIn" name="startsIn" type="number" min="0" max="10080" [(ngModel)]="startsIn"></div>
                <div class="field"><label for="duration">Length (min)</label><input id="duration" name="duration" type="number" min="15" max="720" [(ngModel)]="duration"></div>
                <div class="field span-2"><label for="capacity">Maximum patients</label><input id="capacity" name="capacity" type="number" min="1" max="300" [(ngModel)]="capacity"></div>
              </div>
              <button class="primary" type="submit" [disabled]="busy()">Open session</button>
            </form>
          </details>

          <div class="session-group">
            <h3 class="session-group-title">Today and in progress <span class="chip">{{ current().length }}</span></h3>
            <div class="session-list scroll" aria-label="Today's and in-progress sessions">
              @for (s of current(); track s.sessionId) {
                <ng-container *ngTemplateOutlet="pick; context: { $implicit: s }" />
              } @empty { <p class="muted small">No sessions today. Open one above.</p> }
            </div>
          </div>

          @if (upcoming().length) {
            <details class="disclosure session-group">
              <summary>Upcoming <span class="chip">{{ upcoming().length }}</span></summary>
              <div class="session-list scroll" aria-label="Upcoming sessions">
                @for (s of upcoming(); track s.sessionId) { <ng-container *ngTemplateOutlet="pick; context: { $implicit: s }" /> }
              </div>
            </details>
          }

          @if (closed().length) {
            <details class="disclosure session-group" [open]="selectedIsClosed()">
              <summary>Closed <span class="chip">{{ closed().length }}</span></summary>
              <div class="session-list scroll" aria-label="Closed sessions">
                @for (s of closed(); track s.sessionId) { <ng-container *ngTemplateOutlet="pick; context: { $implicit: s }" /> }
              </div>
            </details>
          }
        </div>

        <ng-template #pick let-s>
          <button type="button" class="session-pick" [class.active]="s.sessionId === selectedId()" (click)="select(s.sessionId)">
            <b>{{ s.scheduledStart | date: 'EEE, h:mm a' }}</b>
            <span>{{ s.doctorName }}</span>
            <span>{{ s.chamberName }} · {{ s.booked }}/{{ s.maxPatients }} serials</span>
            <span [class]="'chip ' + tone(s.status)">{{ label(s.status) }}</span>
          </button>
        </ng-template>
      </aside>

      @if (queue(); as q) {
        <section class="stack">
          <div class="page-head" style="margin-bottom:4px">
            <div>
              <p class="eyebrow">{{ q.chamberName }} · {{ q.scheduledStart | date: 'EEEE d MMM, h:mm a' }}</p>
              <h1>{{ q.doctorName }}</h1>
            </div>
            <div class="row">
              <span [class]="'chip ' + tone(q.status)"><span class="dot"></span>{{ label(q.status) }}</span>
              <span [class]="'chip ' + (hub.state() === 'live' ? 'ok' : 'warn')">{{ hub.state() === 'live' ? 'Live' : 'Reconnecting' }}</span>
            </div>
          </div>

          <div class="tiles">
            <div class="tile"><span class="tile-label"><app-icon name="users" [size]="18" /> Waiting</span>
              <span class="tile-value">{{ q.waiting.length }}</span>
              <span class="tile-note">{{ arrivedCount() }} arrived</span></div>
            <div class="tile"><span class="tile-label"><app-icon name="check" [size]="18" /> Seen</span>
              <span class="tile-value">{{ seenCount() }}</span>
              <span class="tile-note">of {{ q.maxPatients }} serials</span></div>
            <div class="tile"><span class="tile-label"><app-icon name="activity" [size]="18" /> Pace</span>
              <span class="tile-value">{{ paceMinutes(q) }}<small>min</small></span>
              <span class="tile-note">learned per patient</span></div>
            <div class="tile"><span class="tile-label"><app-icon name="clock" [size]="18" /> Last in queue</span>
              <span class="tile-value">{{ lastEta() ? (lastEta() | date: 'h:mm') : '—' }}<small>{{ lastEta() ? (lastEta() | date: 'a') : '' }}</small></span>
              <span class="tile-note">expected finish</span></div>
          </div>

          <div class="card">
            <div class="now-serving">
              @if (q.current; as c) {
                <div class="serial-no"><b>{{ c.tokenNo }}</b><span>Now</span></div>
                <div><p class="eyebrow">In consultation</p><h2>{{ c.patientName }}</h2>
                  <p class="muted">Called at {{ c.calledAt | date: 'h:mm a' }} · {{ source(c.source) }}</p></div>
              } @else {
                <div class="serial-no idle"><b>–</b><span>Now</span></div>
                <div><p class="eyebrow">In consultation</p><h2>Nobody</h2>
                  <p class="muted">{{ nextToCall() ? 'Next: serial ' + nextToCall()!.tokenNo + ', ' + nextToCall()!.patientName : q.waiting.length ? 'Nobody waiting has arrived yet.' : 'Nobody is waiting.' }}</p></div>
              }
            </div>

            <div class="actions">
              @switch (q.status) {
                @case ('Open') { <button class="primary xl" type="button" (click)="act('start')" [disabled]="busy()"><app-icon name="play" [size]="20" /> Start session</button> }
                @case ('InProgress') {
                  <button class="primary xl" type="button" (click)="callNext()" [disabled]="busy() || (!q.current && !nextToCall())">
                    {{ q.current || seenCount() ? 'Call next' : 'Call first patient' }}{{ nextToCall() ? ' · ' + nextToCall()!.tokenNo : '' }}
                    <app-icon name="arrowRight" [size]="20" />
                  </button>
                  @if (q.current) {
                    <button type="button" (click)="endCurrent()" [disabled]="busy()"><app-icon name="check" [size]="18" /> End consultation</button>
                    <button type="button" (click)="serial(q.current, 'skip')" [disabled]="busy()">Not present</button>
                  } @else {
                    <button type="button" (click)="pause()" [disabled]="busy()"><app-icon name="pause" [size]="18" /> Break 15 min</button>
                  }
                }
                @case ('Paused') { <button class="primary xl" type="button" (click)="act('resume')" [disabled]="busy()"><app-icon name="play" [size]="20" /> Resume</button> }
              }
              @if (q.status !== 'Closed' && q.status !== 'Cancelled') {
                @if (confirmClose()) {
                  <button class="danger" type="button" (click)="act('close')" [disabled]="busy()">Close now: {{ q.waiting.length + q.skipped.length }} not seen</button>
                  <button class="link" type="button" (click)="confirmClose.set(false)">Keep open</button>
                } @else { <button class="link" type="button" (click)="confirmClose.set(true)">Close session</button> }
              }
            </div>
            @if (error()) { <p class="error" role="alert" style="margin-top:12px">{{ error() }}</p> }
          </div>

          @if (q.status !== 'Closed' && q.status !== 'Cancelled') {
            <div class="card">
              <label class="switch" for="requireCheckIn">
                <input id="requireCheckIn" type="checkbox" [checked]="q.requiresCheckIn" [disabled]="busy()" (change)="setCheckInPolicy($any($event.target).checked)">
                <span><b>Call only patients who have arrived</b><br>
                  <span class="muted small">Patients who haven't checked in are skipped until they arrive. Also the default for this chamber's new sessions.</span></span>
              </label>
            </div>
          }

          <div class="card">
            <div class="card-head"><div><h2>Waiting</h2><p>In call order{{ q.requiresCheckIn ? ': patients who have arrived first' : '' }}</p></div>
              <span class="chip">{{ q.waiting.length }}</span></div>
            <div class="table-wrap">
              <table>
                <thead><tr><th>Serial</th><th>Patient</th><th>Status</th><th class="num">Expected</th><th><span class="sr-only">Actions</span></th></tr></thead>
                <tbody>
                  @for (e of q.waiting; track e.id) {
                    <tr>
                      <td><span class="token-pill">{{ e.tokenNo }}</span></td>
                      <td><div class="cell-main"><div><b>{{ e.patientName }}</b><span>{{ source(e.source) }}</span></div></div></td>
                      <td><span [class]="'chip ' + (e.status === 'CheckedIn' ? 'ok' : '')">{{ e.status === 'CheckedIn' ? 'Arrived' : 'Not arrived' }}</span></td>
                      <td class="num">{{ e.eta | date: 'h:mm a' }}</td>
                      <td class="row-actions">
                        @if (e.status === 'Booked') { <button class="link" type="button" (click)="serial(e, 'check-in')">Mark arrived</button> }
                        <button class="link danger-text" type="button" (click)="serial(e, 'cancel')">Cancel</button>
                      </td>
                    </tr>
                  } @empty { <tr><td colspan="5" class="empty-state">Nobody is waiting.</td></tr> }
                </tbody>
              </table>
            </div>
            @if (q.status !== 'Closed') {
              <form class="inline-form" (ngSubmit)="addWalkIn()">
                <label for="walkIn" class="sr-only">Walk-in patient name</label>
                <input id="walkIn" name="walkIn" placeholder="Walk-in patient's name" [(ngModel)]="walkInName" required>
                <button type="submit" [disabled]="busy()"><app-icon name="plus" [size]="18" /> Add walk-in</button>
              </form>
            }
          </div>

          <div class="grid-2">
            <div class="card">
              <div class="card-head"><h2>Not present</h2><span class="chip">{{ q.skipped.length }}</span></div>
              @for (e of q.skipped; track e.id) {
                <div class="row" style="justify-content:space-between; padding:8px 0; border-bottom:1px solid var(--line)">
                  <span><b>{{ e.tokenNo }}</b> · {{ e.patientName }}</span>
                  <button type="button" (click)="serial(e, 'recall')" [disabled]="busy()">Arrived: call next</button>
                </div>
              } @empty { <p class="muted">Nobody skipped.</p> }
            </div>
            <div class="card">
              <div class="card-head"><h2>Done</h2><span class="chip">{{ q.done.length }}</span></div>
              @for (e of q.done.slice(0, 8); track e.id) {
                <div class="row" style="justify-content:space-between; padding:8px 0; border-bottom:1px solid var(--line)">
                  <span><b>{{ e.tokenNo }}</b> · {{ e.patientName }}</span>
                  <span class="muted small">{{ e.status === 'Completed' ? 'Seen' : e.status === 'NoShow' ? 'Missed' : e.status }} {{ e.completedAt ? (e.completedAt | date: 'h:mm a') : '' }}</span>
                </div>
              } @empty { <p class="muted">No one seen yet.</p> }
            </div>
          </div>
        </section>
      } @else {
        <section class="card empty-state">
          <p><b>No session selected.</b></p><p>Choose a session, or open a new one.</p>
        </section>
      }
    </div>
  `,
})
export class ChamberPage implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  readonly hub = inject(QueueHub);
  readonly sessions = signal<ChamberSessionSummary[]>([]);
  readonly assignments = signal<ChamberAssignment[]>([]);
  readonly selectedId = signal<string | null>(null);
  readonly queue = signal<StaffQueueView | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly confirmClose = signal(false);
  /** The main list: sessions running now (whatever day they started) and today's sessions not yet finished. */
  readonly current = computed(() => {
    const today = dayKey(new Date());
    return this.sessions().filter((s) => isRunning(s) || (!isFinished(s) && dayKey(new Date(s.scheduledStart)) === today));
  });
  readonly upcoming = computed(() => {
    const shown = new Set(this.current().map((s) => s.sessionId));
    return this.sessions().filter((s) => !isFinished(s) && !shown.has(s.sessionId));
  });
  /** Latest first: the session just closed is at the top. */
  readonly closed = computed(() => this.sessions().filter(isFinished).reverse());
  readonly selectedIsClosed = computed(() => this.closed().some((s) => s.sessionId === this.selectedId()));
  readonly currentId = computed(() => this.queue()?.current?.id ?? null);
  /** Mirrors the server: the first patient in call order who may be called now. */
  readonly nextToCall = computed(() => {
    const q = this.queue();
    return q?.waiting.find((e) => !q.requiresCheckIn || e.status === 'CheckedIn') ?? null;
  });
  readonly arrivedCount = computed(() => this.queue()?.waiting.filter((e) => e.status === 'CheckedIn').length ?? 0);
  readonly seenCount = computed(() => this.queue()?.done.filter((e) => e.status === 'Completed').length ?? 0);
  readonly lastEta = computed(() => this.queue()?.waiting.at(-1)?.eta ?? null);
  assignmentIndex = 0;
  startsIn = 0;
  duration = 180;
  capacity = 40;
  walkInName = '';
  private readonly unsubscribe: (() => void)[] = [];

  async ngOnInit() {
    this.unsubscribe.push(
      // The broadcast has no names; staff refetch their own view when the version moves on.
      this.hub.onQueue((view) => {
        if (view.sessionId === this.selectedId() && view.queueVersion !== this.queue()?.queueVersion) void this.refreshQueue();
      }),
      this.hub.onResync(() => this.refreshQueue()),
    );
    const [sessions, assignments] = await Promise.all([this.api.chamberSessions(), this.api.assignments()]);
    this.sessions.set(sessions);
    this.assignments.set(assignments);
    // Start on the session that matters now: one running, else today's next, else the next upcoming.
    const first = this.current().find(isRunning) ?? this.current()[0] ?? this.upcoming()[0];
    if (first) await this.select(first.sessionId);
  }

  ngOnDestroy() { this.unsubscribe.forEach((u) => u()); }

  label = (status: string) => STATUS_LABEL[status] ?? status;
  tone = (status: string) => STATUS_TONE[status] ?? '';
  source = (s: StaffEntry['source']) => ({ App: 'Booked in app', WalkIn: 'Walk-in', Phone: 'Phone booking' })[s];
  paceMinutes = (q: StaffQueueView) => Math.round(q.paceSeconds / 6) / 10;

  setCheckInPolicy(required: boolean) { return this.run(() => this.api.setCheckInPolicy(this.selectedId()!, required)); }

  async select(sessionId: string) {
    this.selectedId.set(sessionId);
    this.confirmClose.set(false);
    await this.refreshQueue();
    await this.hub.watch([sessionId]).catch(() => undefined);
  }

  act(action: 'start' | 'resume' | 'close') { return this.run(() => this.api.sessionAction(this.selectedId()!, action)); }

  pause() { return this.run(() => this.api.pause(this.selectedId()!, 15)); }

  callNext() { return this.run(() => this.api.callNext(this.selectedId()!, this.currentId())); }

  endCurrent() { return this.run(() => this.api.endCurrent(this.selectedId()!, this.currentId()!)); }

  serial(e: StaffEntry, action: 'skip' | 'recall' | 'check-in' | 'cancel') {
    return this.run(() => this.api.serialAction(this.selectedId()!, e.id, action));
  }

  addWalkIn() {
    const name = this.walkInName.trim();
    return this.run(async () => { await this.api.addWalkIn(this.selectedId()!, name); this.walkInName = ''; });
  }

  openSession() {
    const a = this.assignments()[this.assignmentIndex];
    if (!a) return Promise.resolve();
    return this.run(async () => {
      const id = await this.api.openSession({ doctorId: a.doctorId, chamberId: a.chamberId, startsInMinutes: this.startsIn,
        durationMinutes: this.duration, maxPatients: this.capacity });
      this.sessions.set(await this.api.chamberSessions());
      await this.select(id);
    });
  }

  private async refreshQueue() {
    const id = this.selectedId();
    if (!id) return;
    this.queue.set(await this.api.staffQueue(id));
  }

  /** Every action refreshes the view afterwards, so a 409 (someone else moved the queue) shows the fresh state. */
  private async run(action: () => Promise<unknown>) {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
      this.confirmClose.set(false);
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      await this.refreshQueue().catch(() => undefined);
      this.sessions.set(await this.api.chamberSessions().catch(() => this.sessions()));
      this.busy.set(false);
    }
  }
}
