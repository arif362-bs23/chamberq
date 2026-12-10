/** Shared display helpers for the report pages. */
export const minutes = (v: number | null | undefined) => (v === null || v === undefined ? '—' : `${v} min`);
export const percent = (v: number | null | undefined) => (v === null || v === undefined ? '—' : `${v}%`);
export const share = (part: number, whole: number) => (whole ? `${Math.round((100 * part) / whole)}%` : '—');

/** Positive = late, negative = early. */
export const delay = (v: number | null | undefined) =>
  v === null || v === undefined ? '—' : v > 0.5 ? `${v} min late` : v < -0.5 ? `${Math.abs(v)} min early` : 'on time';

const STATUS: Record<string, string> = {
  Open: 'Not started', InProgress: 'In progress', Paused: 'On a break', Closed: 'Closed', Cancelled: 'Cancelled', Scheduled: 'Scheduled',
  Booked: 'Booked', CheckedIn: 'Arrived', Called: 'In consultation', Completed: 'Seen', Skipped: 'Not present', NoShow: 'Missed',
};
const TONE: Record<string, string> = { InProgress: 'ok', Paused: 'warn', Completed: 'ok', NoShow: 'danger', Cancelled: 'danger', Called: 'brand', Skipped: 'warn' };
export const statusLabel = (s: string) => STATUS[s] ?? s;
export const statusTone = (s: string) => TONE[s] ?? '';

const SOURCE: Record<string, string> = { App: 'App', WalkIn: 'Walk-in', Phone: 'Phone' };
export const sourceLabel = (s: string) => SOURCE[s] ?? s;

const ACTIVITY: Record<string, [string, string]> = {
  SerialTaken: ['took serial', ''], SerialCancelled: ['cancelled serial', 'warn'], SessionStarted: ['started the session', 'ok'],
  SessionPaused: ['paused for a break', 'warn'], SessionResumed: ['resumed the session', 'ok'], SessionClosed: ['closed the session', 'muted'],
  PatientCalled: ['called serial', ''], ConsultationEnded: ['ended the consultation of serial', 'ok'], PatientSkipped: ['marked not present: serial', 'warn'],
  PatientRequeued: ['recalled serial', ''], PatientCheckedIn: ['checked in serial', ''], CheckInPolicyChanged: ['changed the check-in rule', 'muted'],
};
export const activityText = (type: string, token: number | null) => `${(ACTIVITY[type]?.[0] ?? type)}${token !== null ? ' ' + token : ''}`;
export const activityTone = (type: string) => ACTIVITY[type]?.[1] ?? '';
