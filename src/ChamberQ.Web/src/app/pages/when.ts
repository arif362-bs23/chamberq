/** "Today", "Tomorrow" or a short weekday and date, in the viewer's time zone. */
export function dayLabel(iso: string): string {
  const day = new Date(iso);
  const start = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
  const diff = Math.round((start(day) - start(new Date())) / 86_400_000);
  if (diff === 0) return 'Today';
  if (diff === 1) return 'Tomorrow';
  return day.toLocaleDateString(undefined, { weekday: 'short', day: 'numeric', month: 'short' });
}

/** How far ahead patients can see sessions; matches DoctorDirectory.DaysAhead on the server. */
export const DAYS_AHEAD = 14;

export const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;

/** The viewer's local date, `offsetDays` from today, as yyyy-MM-dd (the format of <input type="date">). */
export function localIsoDate(offsetDays = 0): string {
  const d = new Date();
  d.setDate(d.getDate() + offsetDays);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}
