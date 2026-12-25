import type { ContactMethod, HoldingArrangement, IdentifierType, ItemType, ReportStatus } from '@shared/api-types';

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** Formats an ISO date (yyyy-MM-dd) or date-time as "5 Nov 2026" without time-zone shifting date-only values. */
export function formatDate(value: string | null | undefined): string {
  if (!value) return '—';
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(value);
  if (!m) return value;
  if (value.length > 10) {
    const d = new Date(/[zZ]|[+-]\d{2}:?\d{2}$/.test(value) ? value : `${value}Z`);
    if (!Number.isNaN(d.getTime())) return `${d.getDate()} ${MONTHS[d.getMonth()]} ${d.getFullYear()}`;
  }
  return `${Number(m[3])} ${MONTHS[Number(m[2]) - 1]} ${m[1]}`;
}

/** Relative time for notifications ("just now", "5 min ago", "3 h ago", else a date). */
export function relativeTime(value: string, now: Date = new Date()): string {
  const d = new Date(/[zZ]|[+-]\d{2}:?\d{2}$/.test(value) ? value : `${value}Z`);
  const diff = (now.getTime() - d.getTime()) / 1000;
  if (Number.isNaN(diff)) return value;
  if (diff < 60) return 'just now';
  if (diff < 3600) return `${Math.floor(diff / 60)} min ago`;
  if (diff < 86400) return `${Math.floor(diff / 3600)} h ago`;
  if (diff < 7 * 86400) return `${Math.floor(diff / 86400)} d ago`;
  return formatDate(value);
}

/** Local calendar date as yyyy-MM-dd (date-only, no UTC conversion). */
export function toIsoDate(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

export function fromIsoDate(s: string): Date {
  const [y, m, d] = s.split('-').map(Number);
  return new Date(y, (m ?? 1) - 1, d ?? 1);
}

export const statusLabel: Record<ReportStatus, string> = {
  Active: 'Open',
  Matched: 'Possible match confirmed',
  Claimed: 'Claim accepted',
  Recovered: 'Recovered / returned',
  Withdrawn: 'Withdrawn',
  Removed: 'Removed by moderator',
};

export const typeLabel: Record<ItemType, string> = { Lost: 'Lost', Found: 'Found' };

export const contactLabel: Record<ContactMethod, string> = { Email: 'Email', Phone: 'Phone', EmailOrPhone: 'Email or phone', InApp: 'Nothing, only messages in FindBack' };

/** What to share with the other person once a claim is accepted. */
export const CONTACT_OPTIONS: { value: ContactMethod; label: string }[] = [
  { value: 'InApp', label: 'Nothing, we write in FindBack' }, { value: 'Email', label: 'Email' }, { value: 'Phone', label: 'Phone number' }, { value: 'EmailOrPhone', label: 'Email and phone' },
];

export const holdingLabel: Record<HoldingArrangement, string> = {
  WithFinder: 'With the finder',
  HandedToOffice: 'Handed to an office or desk',
  HandedToSecurity: 'Handed to security staff',
  Other: 'Other arrangement',
};

export const identifierLabel: Record<IdentifierType, string> = {
  SerialNumber: 'Serial number',
  Imei: 'IMEI',
  DocumentNumber: 'Document number',
  Other: 'Other unique number',
};

export function isOpen(status: ReportStatus): boolean {
  return status === 'Active' || status === 'Matched' || status === 'Claimed';
}

/** A place text that looks like somebody's home. Listings are public, so the form warns about it. */
export function looksLikeHomeAddress(...texts: (string | null | undefined)[]): boolean {
  const t = texts.filter(Boolean).join(' \n ');
  return /\b(my|our|his|her|their)\s+(home|house|flat|apartment|room)\b/i.test(t)
    || /\b(house|flat|apartment|apt|room)\s*(no\.?|number|#)?\s*\d/i.test(t)
    || /\b\d+[a-z]?,?\s+([\p{L}'.-]+\s+){1,3}(street|st|road|rd|avenue|ave|lane|ln|drive|marg|tole|galli)\b/iu.test(t);
}

export const formatTime = (value: string): string => new Date(/Z|[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`).toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' });
