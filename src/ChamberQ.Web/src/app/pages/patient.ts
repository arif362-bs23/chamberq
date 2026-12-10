import { DatePipe } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { Auth } from '../core/auth';
import { directionsUrl } from '../core/location';
import { InAppNotification, MySerial, PublicQueueView } from '../core/models';
import { PushNotifications } from '../core/push';
import { QueueHub } from '../core/queue-hub';
import { Avatar } from '../shell/avatar';
import { Icon } from '../shell/icon';
import { FindDoctor } from './find-doctor';

const ACTIVE = ['Booked', 'CheckedIn', 'Called', 'Skipped'];

function readFlag(key: string): boolean {
  try { return localStorage.getItem(key) === '1'; } catch { return false; }
}

@Component({
  selector: 'app-patient',
  imports: [DatePipe, FormsModule, Avatar, Icon, FindDoctor],
  template: `
    @if (called(); as c) {
      <div class="called-overlay" role="alertdialog" aria-labelledby="called-title" aria-describedby="called-desc">
        <div class="serial-no"><b>{{ c.tokenNo }}</b><span>Serial</span></div>
        <h1 id="called-title">Please come in now</h1>
        <p id="called-desc">{{ c.doctorName }} is calling you.</p>
        <button class="xl" type="button" (click)="dismissCalled()">I'm on my way</button>
      </div>
    }

    @if (toast(); as t) {
      <div class="toast" [class.urgent]="t.urgent" role="status"><b>{{ t.title }}</b><span>{{ t.body }}</span></div>
    }

    <div class="patient">
      @if (auth.session().needsProfile) {
        <form class="card stack" (ngSubmit)="saveName()">
          <div><h2>What's your name?</h2><p class="muted">The doctor's assistant sees this when you take a serial.</p></div>
          <div class="field"><label for="fullName">Full name</label>
            <input id="fullName" name="fullName" [(ngModel)]="fullName" autocomplete="name" required></div>
          <button class="primary" type="submit" [disabled]="busy()">Save</button>
        </form>
      }

      <app-find-doctor [serials]="serials()" (booked)="load()">
        <div hero-top class="hero-top">
          <span class="hero-greeting">{{ greeting() }}</span>
          <span class="hero-live" [class.off]="hub.state() !== 'live'" [title]="updatedAt() ? 'Updated ' + (updatedAt() | date: 'h:mm:ss a') : ''">
            <span class="dot"></span>{{ hub.state() === 'live' ? 'Live' : hub.state() === 'reconnecting' ? 'Reconnecting' : 'Offline' }}</span>
        </div>
        <div after-hero class="after-hero">
      @if (!pushDismissed()) {
        @switch (push.state()) {
          @case ('off') {
            <div class="push-bar"><span class="push-icon"><app-icon name="bell" [size]="18" /></span>
              <span><b>Get called on this phone.</b> We'll notify you when it's your turn.</span>
              <span class="push-actions"><button class="ghost" type="button" (click)="dismissPush()">Not now</button>
                <button class="primary" type="button" (click)="push.enable()">Turn on</button></span></div>
          }
          @case ('needs-install') {
            <div class="push-bar"><span class="push-icon"><app-icon name="download" [size]="18" /></span>
              <span>On iPhone, tap Share, then <b>Add to Home Screen</b>, and open ChamberQ from there to get notifications.</span>
              <span class="push-actions"><button class="ghost" type="button" (click)="dismissPush()">Got it</button></span></div>
          }
          @case ('blocked') {
            <div class="push-bar"><span class="push-icon"><app-icon name="bell" [size]="18" /></span>
              <span>Notifications are blocked. Allow them in the browser's site settings, then reload. You'll still get an SMS when you're called.</span>
              <span class="push-actions"><button class="ghost" type="button" (click)="dismissPush()">Got it</button></span></div>
          }
          @default {}
        }
      }

      @for (s of waiting(); track s.serialId) {
        <a class="serial-strip" [class.is-called]="s.status === 'Called'" href="#serial-{{ s.serialId }}" (click)="jump($event, s.serialId)">
          <span class="serial-strip-no">{{ s.tokenNo }}</span>
          <span><b>{{ s.status === 'Called' ? 'Your turn: please come in' : s.eta ? 'Around ' + (s.eta | date: 'h:mm a') : 'Serial taken' }}</b>
            <span class="muted"> · {{ s.doctorName }}, {{ s.chamberName }}{{ s.ahead !== null && s.status !== 'Called' ? ' · ' + s.ahead + ' ahead' : '' }}</span></span>
          <app-icon name="chevron" [size]="18" />
        </a>
      }
        </div>
      </app-find-doctor>

      @if (serials().length) {
      <section class="stack" aria-labelledby="my-serials">
        <div class="section-title"><h2 id="my-serials">My serials</h2></div>
        @for (s of serials(); track s.serialId) {
          <article class="ticket" [id]="'serial-' + s.serialId" [class.is-called]="s.status === 'Called'">
            <div class="ticket-top">
              <div class="ticket-doctor">
                <app-avatar [name]="s.doctorName" [size]="42" />
                <div><b>{{ s.doctorName }}</b><span>{{ s.chamberName }} · {{ s.scheduledStart | date: 'EEE d MMM, h:mm a' }}</span></div>
              </div>
              <span [class]="'chip ' + statusTone(s)"><span class="dot"></span>{{ statusLabel(s) }}</span>
            </div>

            <div class="ticket-main">
              <div class="serial-no"><b>{{ s.tokenNo }}</b><span>Serial</span></div>
              <div class="eta-block">
                @if (s.status === 'Booked' || s.status === 'CheckedIn') {
                  <p class="eyebrow">Expected call time</p>
                  <p class="eta-time">{{ s.eta ? 'around ' + (s.eta | date: 'h:mm a') : 'Not yet known' }}</p>
                  <p class="eta-sub">{{ s.ahead === 0 ? 'You are next' : s.ahead + (s.ahead === 1 ? ' patient' : ' patients') + ' ahead of you' }}{{ s.nowServing ? ' · now seeing ' + s.nowServing : '' }}</p>
                  @if (s.ahead !== null && s.ahead < 15) {
                    <div class="queue-track" aria-hidden="true">
                      @if (s.nowServing) { <i class="now"></i> }
                      @for (n of range(s.ahead); track n) { <i></i> }
                      <i class="you"></i>
                    </div>
                  }
                } @else if (s.status === 'Called') {
                  <p class="eyebrow">It's your turn</p>
                  <p class="eta-time">Please come in now</p>
                  <p class="eta-sub">The doctor is calling you.</p>
                } @else if (s.status === 'Completed') {
                  <p class="eyebrow">Seen</p>
                  <p class="eta-time">Thank you</p>
                  <p class="eta-sub">Get well soon.</p>
                } @else if (s.status === 'Skipped') {
                  <p class="eyebrow">You were called</p>
                  <p class="eta-time">Tell the assistant</p>
                  <p class="eta-sub">You'll be called next once you're checked in.</p>
                } @else {
                  <p class="eta-time">{{ s.status === 'NoShow' ? 'Missed' : s.status }}</p>
                }
              </div>
            </div>

            @if (s.status === 'Booked' && s.requiresCheckIn) {
              <p class="notice warn arrival">When you reach the chamber, tell the assistant your serial number. You can only be called after you've checked in.</p>
            } @else if (s.status === 'CheckedIn') {
              <p class="notice ok arrival"><app-icon name="check" [size]="18" /> You're checked in at the chamber.</p>
            }

            <div class="ticket-steps" aria-label="Progress">
              @for (step of steps; track step; let i = $index) {
                <div [class.done]="stepIndex(s) > i" [class.current]="stepIndex(s) === i">{{ step }}</div>
              }
            </div>
            @if (s.status === 'Booked' || s.status === 'CheckedIn' || s.status === 'Called' || s.status === 'Skipped') {
              <div class="ticket-where">
                <app-icon name="mapPin" [size]="18" />
                <div><b>{{ s.chamberName }}</b><span>{{ s.chamberAddress }}</span></div>
                <a class="btn" [href]="directions(s)" target="_blank" rel="noopener noreferrer">Directions</a>
              </div>
            }
            <div class="ticket-foot">
              <span>{{ s.patientName }}</span>
              @if (s.status === 'Booked' || s.status === 'CheckedIn') { <button class="link danger-text" type="button" (click)="cancel(s)">Cancel serial</button> }
            </div>
          </article>
        }
      </section>
      }


      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    </div>
  `,
})
export class PatientPage implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  readonly auth = inject(Auth);
  readonly hub = inject(QueueHub);
  readonly push = inject(PushNotifications);
  readonly serials = signal<MySerial[]>([]);
  readonly toast = signal<InAppNotification | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly updatedAt = signal<Date | null>(null);
  readonly calledId = signal<string | null>(null);
  readonly called = computed(() => this.serials().find((s) => s.serialId === this.calledId()) ?? null);
  readonly greeting = computed(() => {
    const first = (this.auth.session().name ?? '').split(' ')[0];
    const hour = new Date().getHours();
    const part = hour < 12 ? 'Good morning' : hour < 17 ? 'Good afternoon' : 'Good evening';
    return first ? `${part}, ${first}` : part;
  });
  readonly steps = ['Booked', 'Arrived', 'Called', 'Seen'];
  /** "Not now" on the notification prompt, remembered on this device only. */
  readonly pushDismissed = signal(readFlag('cq.push-dismissed'));
  /** Serials still in play, summarised at the top because the serial cards sit below Take a serial. */
  readonly waiting = computed(() => this.serials().filter((s) => ['Booked', 'CheckedIn', 'Called'].includes(s.status) && s.sessionStatus !== 'Closed'));
  fullName = '';
  private readonly unsubscribe: (() => void)[] = [];
  private toastTimer?: ReturnType<typeof setTimeout>;

  async ngOnInit() {
    this.unsubscribe.push(
      this.hub.onQueue((view) => this.applyQueue(view)),
      this.hub.onNotification((n) => this.onNotification(n)),
      this.hub.onResync(() => this.load()),
    );
    await this.load();
    await this.push.init().catch(() => undefined);
  }

  ngOnDestroy() {
    this.unsubscribe.forEach((u) => u());
    clearTimeout(this.toastTimer);
  }

  range = (n: number) => Array.from({ length: n }, (_, i) => i);

  directions = (s: MySerial) => directionsUrl({ name: s.chamberName, address: s.chamberAddress, latitude: s.chamberLatitude, longitude: s.chamberLongitude });

  jump(event: Event, serialId: string) {
    event.preventDefault();
    document.getElementById(`serial-${serialId}`)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  stepIndex(s: MySerial): number {
    switch (s.status) {
      case 'Completed': return 4;
      case 'Called': return 2;
      case 'CheckedIn': case 'Skipped': return 1;
      default: return 0;
    }
  }

  statusLabel(s: MySerial): string {
    if (s.status === 'Called') return 'Your turn';
    if (s.status === 'Completed') return 'Seen';
    if (s.sessionStatus === 'Paused') return 'Doctor on a break';
    if (s.sessionStatus === 'InProgress') return 'In progress';
    if (s.sessionStatus === 'Closed') return 'Closed';
    return 'Not started';
  }

  statusTone(s: MySerial): string {
    if (s.status === 'Called') return 'brand live';
    if (s.status === 'Completed') return 'ok';
    if (s.sessionStatus === 'Paused') return 'warn';
    if (s.sessionStatus === 'InProgress') return 'ok live';
    return '';
  }

  async load() {
    try {
      const serials = await this.api.mySerials();
      // Active serials first, then the rest (seen, missed).
      this.serials.set([...serials].sort((a, b) => Number(!ACTIVE.includes(a.status)) - Number(!ACTIVE.includes(b.status))));
      this.updatedAt.set(new Date());
      const live = [...new Set(serials.filter((s) => s.sessionStatus !== 'Closed').map((s) => s.sessionId))];
      await this.hub.watch(live).catch(() => undefined);
    } catch (e) {
      this.error.set(problemMessage(e));
    }
  }

  async saveName() {
    await this.run(async () => {
      this.auth.set(await this.api.updateProfile(this.fullName));
      await this.load();
    });
  }

  cancel(s: MySerial) { return this.run(async () => { await this.api.cancelSerial(s.serialId); await this.load(); }); }

  dismissPush() {
    this.pushDismissed.set(true);
    try { localStorage.setItem('cq.push-dismissed', '1'); } catch { /* storage blocked: hide for this visit only */ }
  }

  dismissCalled() { this.calledId.set(null); }

  /** A live update only moves times; a status change (called, seen, arrived) needs the full record. */
  private applyQueue(view: PublicQueueView) {
    const mine = this.serials().filter((s) => s.sessionId === view.sessionId);
    const statusChanged = mine.some((s) => {
      const slot = view.waiting.find((w) => w.tokenNo === s.tokenNo);
      const waiting = s.status === 'Booked' || s.status === 'CheckedIn';
      return waiting !== !!slot || (!!slot && slot.arrived !== (s.status === 'CheckedIn'));
    });
    if (statusChanged || view.status !== mine[0]?.sessionStatus || view.requiresCheckIn !== mine[0]?.requiresCheckIn) {
      void this.load();
      return;
    }
    this.serials.update((list) => list.map((s) => {
      if (s.sessionId !== view.sessionId) return s;
      const slot = view.waiting.find((w) => w.tokenNo === s.tokenNo);
      return { ...s, nowServing: view.nowServing, ahead: slot?.ahead ?? s.ahead, eta: slot?.eta ?? s.eta };
    }));
    this.updatedAt.set(new Date());
  }

  private onNotification(n: InAppNotification) {
    this.toast.set(n);
    clearTimeout(this.toastTimer);
    this.toastTimer = setTimeout(() => this.toast.set(null), n.urgent ? 15000 : 6000);
    if (n.type === 'Called' && n.serialId) {
      this.calledId.set(n.serialId);
      navigator.vibrate?.([300, 100, 300, 100, 300]);
      this.beep();
    }
    void this.load();
  }

  private beep() {
    try {
      const ctx = new AudioContext();
      const osc = ctx.createOscillator();
      osc.frequency.value = 880;
      osc.connect(ctx.destination);
      osc.start();
      osc.stop(ctx.currentTime + 0.6);
    } catch { /* audio not allowed until the user has interacted; vibration and the overlay still show */ }
  }

  private async run(action: () => Promise<void>) {
    this.busy.set(true);
    this.error.set(null);
    try { await action(); } catch (e) { this.error.set(problemMessage(e)); } finally { this.busy.set(false); }
  }
}
