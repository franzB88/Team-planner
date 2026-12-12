/**
 * Measuring instruments of Team Planner (docs/field-planner.md, "Measuring instruments"; Franz,
 * 2026-12-07): the list that was kept in SharePoint, who has which instrument, taking and returning
 * by typing the inventory number, and calibration. What somebody may do comes from the server
 * (`canManage`, `canImport`), never from a role decided here.
 */
import { request, upload } from './http';

export type InstrumentStatus = 'Ok' | 'AtCalibration' | 'OutOfService' | 'Lost' | 'Retired';
export type CalibrationKind = 'Unknown' | 'Accredited' | 'Traceable' | 'NotRequired';
export type CalibrationState = 'NotRequired' | 'Missing' | 'Valid' | 'DueSoon' | 'Expired';

export interface Instrument {
  id: string;
  number: string;
  name: string;
  area: string;
  model: string;
  manufacturer: string;
  purpose: string;
  accuracy: string;
  range: string;
  responsible: string;
  calibrationKind: CalibrationKind;
  calibrationLab: string;
  certificateNumber: string;
  intervalMonths: number | null;
  lastCalibrated: string | null;
  validUntil: string | null;
  calibration: CalibrationState;
  /** Days from today to the last valid day; negative once expired. */
  days: number | null;
  status: InstrumentStatus;
  holderPersonId: string | null;
  /** Who has it: the planned person's name, or the name the imported list gave. Empty: nobody. */
  holder: string;
  takenOn: string | null;
  storage: string;
  location: string;
  sentOn: string | null;
  expectedBack: string | null;
  order: string;
  invoice: string;
  note: string;
  sourceId: number | null;
}

export interface InstrumentList {
  instruments: Instrument[];
  myPersonId: string | null;
  canManage: boolean;
  canImport: boolean;
  /** Who a manager can book an instrument for. */
  people: { id: string; name: string }[];
}

export type InstrumentEventKind = 'Imported' | 'Updated' | 'Edited' | 'Taken' | 'Returned' | 'SentToCalibration' | 'Calibrated' | 'Moved';

export interface InstrumentDetail {
  instrument: Instrument;
  history: { at: string; kind: InstrumentEventKind; by: string; person: string; detail: string }[];
}

export type InstrumentInput = Pick<Instrument, 'number' | 'name' | 'area' | 'model' | 'manufacturer' | 'purpose' | 'accuracy' | 'range' | 'responsible'
  | 'calibrationKind' | 'calibrationLab' | 'certificateNumber' | 'intervalMonths' | 'lastCalibrated' | 'validUntil' | 'status' | 'storage' | 'location' | 'invoice' | 'note'>;

export interface InstrumentImportResult {
  lines: { row: number; number: string; name: string; action: 'New' | 'Changed' | 'Same'; changed: string[]; problems: string[]; holder: string | null; holderUnknown: boolean }[];
  skipped: { row: number; number: string; reason: string }[];
  missing: string[];
  applied: boolean;
}

export const FIELD_PLANNER_INSTRUMENTS_PATH = '/fieldplanner/instruments';

/** The number as the server compares it: its letters and digits in upper case ("cts 0004" is "CTS - 0004"). */
export const instrumentKey = (number: string) => number.toUpperCase().replace(/[^\p{L}\p{N}]/gu, '');

/** Lent: usable and with somebody. */
export const isLent = (i: Pick<Instrument, 'status' | 'holder'>) => i.status === 'Ok' && i.holder.length > 0;

/** How much of the calibration interval is left, 0 to 1; null when there is nothing to show. */
export function calibrationLeft(i: Pick<Instrument, 'calibration' | 'days' | 'intervalMonths'>): number | null {
  if (i.calibration === 'NotRequired' || i.calibration === 'Missing' || i.days === null) return null;
  if (i.days < 0) return 0;
  const total = (i.intervalMonths ?? 12) * 30.4;
  return Math.max(0, Math.min(1, i.days / total));
}

/** One holder's inventory: the person (or the name the list gave) and the instruments with them. */
export interface Inventory {
  key: string;
  name: string;
  personId: string | null;
  mine: boolean;
  instruments: Instrument[];
}

/** Everybody who has instruments, the signed-in person first (even with nothing), then by name. */
export function inventories(list: Instrument[], myPersonId: string | null, myName: string): Inventory[] {
  const by = new Map<string, Inventory>();
  if (myPersonId) by.set(myPersonId, { key: myPersonId, name: myName, personId: myPersonId, mine: true, instruments: [] });
  for (const i of list) {
    if (!isLent(i)) continue;
    const key = i.holderPersonId ?? `name:${i.holder.toLowerCase()}`;
    let entry = by.get(key);
    if (!entry) by.set(key, entry = { key, name: i.holder, personId: i.holderPersonId, mine: false, instruments: [] });
    if (entry.mine && i.holder) entry.name = i.holder;
    entry.instruments.push(i);
  }
  return [...by.values()].sort((a, b) => (a.mine !== b.mine ? (a.mine ? -1 : 1) : a.name.localeCompare(b.name)));
}

export const instruments = {
  list: () => request<InstrumentList>('GET', '/api/fieldplanner/instruments'),
  detail: (id: string) => request<InstrumentDetail>('GET', `/api/fieldplanner/instruments/${id}`),
  take: (number: string, personId?: string | null, location?: string) =>
    request<{ id: string }>('POST', '/api/fieldplanner/instruments/take', { number, personId: personId ?? null, location: location ?? null }),
  giveBack: (number: string, location?: string) => request<{ id: string }>('POST', '/api/fieldplanner/instruments/return', { number, location: location ?? null }),
  sendToCalibration: (input: { ids: string[]; lab: string; sentOn: string | null; expectedBack: string | null; order: string }) =>
    request<{ count: number }>('POST', '/api/fieldplanner/instruments/calibration', input),
  remove: (ids: string[]) => request<{ count: number }>('POST', '/api/fieldplanner/instruments/delete', { ids }),
  calibrated: (id: string, input: { calibratedOn: string | null; validUntil: string | null; certificateNumber: string; lab: string }) =>
    request<{ id: string }>('POST', `/api/fieldplanner/instruments/${id}/calibrated`, input),
  put: (id: string | null, input: InstrumentInput) =>
    request<{ id: string }>(id ? 'PUT' : 'POST', `/api/fieldplanner/instruments${id ? `/${id}` : ''}`, input),
  importList: (file: Blob, apply: boolean) =>
    upload<InstrumentImportResult>(`/api/fieldplanner/instruments/import${apply ? '?apply=true' : ''}`, file, undefined, 'application/octet-stream'),
  /** Address of the Excel download with the columns of the SharePoint list. */
  workbook: '/api/fieldplanner/instruments.xlsx',
};
