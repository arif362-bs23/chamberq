import { Component, computed, input, signal } from '@angular/core';

export interface BarDatum { label: string; detail: string; value: number; }


/**
 * Single-series column chart (patients seen per day). Follows the chart rules: one validated hue
 * (--chart), columns at most 24px wide with a 4px rounded top and a square baseline, hairline grid,
 * clean tick values, text in text colours, a hover tooltip per column, and the same numbers as a table.
 */
@Component({
  selector: 'app-bar-chart',
  template: `
    <div class="chart-wrap">
      <svg [attr.viewBox]="'0 0 ' + W + ' ' + H" width="100%" role="img" [attr.aria-label]="summary()">
        @for (t of ticks(); track t) {
          <line [attr.x1]="padL" [attr.x2]="W - padR" [attr.y1]="y(t)" [attr.y2]="y(t)" stroke="var(--chart-grid)" stroke-width="1" />
          <text [attr.x]="padL - 8" [attr.y]="y(t) + 4" text-anchor="end" font-size="12" fill="var(--muted)">{{ t }}</text>
        }
        @for (d of data(); track d.detail; let i = $index) {
          <!-- Hit target: the full column band, larger than the mark. -->
          <rect [attr.x]="bandX(i)" [attr.y]="padT" [attr.width]="band()" [attr.height]="plotH" fill="transparent"
                (mouseenter)="hover.set(i)" (mouseleave)="hover.set(null)" (focus)="hover.set(i)" (blur)="hover.set(null)"
                tabindex="0" [attr.aria-label]="d.detail + ': ' + d.value + ' seen'" />
          @if (d.value > 0) {
            <path [attr.d]="column(i, d.value)" fill="var(--chart)" [attr.opacity]="hover() === null || hover() === i ? 1 : 0.55" pointer-events="none" />
          }
          @if (d.label) {
            <text [attr.x]="cx(i)" [attr.y]="H - 8" text-anchor="middle" font-size="12" [attr.fill]="i === labelled() ? 'var(--ink)' : 'var(--muted)'"
                  [attr.font-weight]="i === labelled() ? 600 : 400">{{ d.label }}</text>
          }
        }
        <!-- One direct label only: today's column, or the peak. -->
        @if (labelled() >= 0 && data()[labelled()].value > 0) {
          <text [attr.x]="cx(labelled())" [attr.y]="y(data()[labelled()].value) - 8" text-anchor="middle" font-size="13" font-weight="600" fill="var(--ink)">{{ data()[labelled()].value }}</text>
        }
        <line [attr.x1]="padL" [attr.x2]="W - padR" [attr.y1]="y(0)" [attr.y2]="y(0)" stroke="var(--line-strong)" stroke-width="1" />
      </svg>
      @if (hover() !== null) {
        <div class="chart-tooltip" [style.left.%]="(cx(hover()!) / W) * 100" [style.top.%]="(y(data()[hover()!].value) / H) * 100">
          {{ data()[hover()!].detail }} · <b>{{ data()[hover()!].value }}</b> {{ unit() }}
        </div>
      }
    </div>
    <details class="disclosure small"><summary>View as table</summary>
      <table><thead><tr><th>{{ unit() === 'seen' ? 'Day' : 'Period' }}</th><th class="num">Patients {{ unit() }}</th></tr></thead>
        <tbody>@for (d of data(); track d.detail) { <tr><td>{{ d.detail }}</td><td class="num">{{ d.value }}</td></tr> }</tbody></table>
    </details>
  `,
})
export class BarChart {
  readonly data = input.required<BarDatum[]>();
  /** What a value counts, for the tooltip and table ("seen", "called"). */
  readonly unit = input('seen');
  /** Direct-label the last column (today) or the tallest (a peak). */
  readonly highlight = input<'last' | 'max'>('last');
  readonly hover = signal<number | null>(null);
  // Drawn at roughly its on-screen size, so 12px text renders at 12px.
  readonly W = 440;
  readonly H = 210;
  readonly padL = 36;
  readonly padR = 8;
  readonly padT = 24;
  readonly padB = 28;
  readonly plotH = this.H - this.padT - this.padB;

  readonly max = computed(() => {
    const top = Math.max(1, ...this.data().map((d) => d.value));
    const step = this.step(top);
    return Math.ceil(top / step) * step;
  });
  readonly ticks = computed(() => {
    const step = this.step(this.max());
    return Array.from({ length: Math.round(this.max() / step) + 1 }, (_, i) => i * step);
  });
  readonly band = computed(() => (this.W - this.padL - this.padR) / Math.max(1, this.data().length));
  readonly labelled = computed(() => {
    const data = this.data();
    if (!data.length) return -1;
    if (this.highlight() === 'last') return data.length - 1;
    return data.reduce((best, d, i) => (d.value > data[best].value ? i : best), 0);
  });
  readonly summary = computed(() => `Patients ${this.unit()}: ${this.data().map((d) => `${d.detail} ${d.value}`).join(', ')}`);

  y = (v: number) => this.padT + this.plotH - (v / this.max()) * this.plotH;
  bandX = (i: number) => this.padL + i * this.band();
  cx = (i: number) => this.bandX(i) + this.band() / 2;

  /** Column with a 4px rounded top and a square base, width capped at 24px. */
  column(i: number, value: number): string {
    const w = Math.min(24, this.band() * 0.6);
    const x = this.cx(i) - w / 2;
    const top = this.y(value);
    const base = this.y(0);
    const r = Math.min(4, (base - top) / 2, w / 2);
    return `M${x},${base} V${top + r} Q${x},${top} ${x + r},${top} H${x + w - r} Q${x + w},${top} ${x + w},${top + r} V${base} Z`;
  }

  /** Clean tick spacing: 1, 2, 5 × 10ⁿ, about four gridlines. */
  private step(top: number): number {
    const raw = top / 4;
    const pow = 10 ** Math.floor(Math.log10(Math.max(raw, 1)));
    return [1, 2, 5, 10].map((m) => m * pow).find((s) => s >= raw) ?? pow * 10;
  }
}
