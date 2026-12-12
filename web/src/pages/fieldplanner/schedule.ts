/**
 * Day arithmetic and layout of the Field Planner schedule (docs/field-planner.md). Days are ISO
 * dates without a time ("2027-03-01"); everything is computed in UTC so that no time zone or
 * summer time moves a bar.
 */
const DAY = 86_400_000;

/** Days since 1970-01-01. */
export const dayNumber = (iso: string): number => Math.round(Date.parse(`${iso}T00:00:00Z`) / DAY);

export const isoDay = (n: number): string => new Date(n * DAY).toISOString().slice(0, 10);

export const addDays = (iso: string, days: number): string => isoDay(dayNumber(iso) + days);

/** The Monday of the week the day lies in. */
export function mondayOf(iso: string): string {
  const n = dayNumber(iso);
  // 1970-01-01 was a Thursday: day 4 was the first Monday.
  return isoDay(n - ((((n - 4) % 7) + 7) % 7));
}

export const today = (): string => new Date().toISOString().slice(0, 10);

export interface Span {
  id: string;
  firstDay: string;
  lastDay: string;
}

/**
 * Puts bars that overlap in time into lanes below each other, the earlier one on top. Returns
 * the lane of every bar and how many lanes the line needs (at least one).
 */
export function lanes(bars: Span[]): { lane: Map<string, number>; count: number } {
  const lane = new Map<string, number>();
  const ends: number[] = []; // last day of the last bar in each lane
  for (const bar of [...bars].sort((a, b) => dayNumber(a.firstDay) - dayNumber(b.firstDay) || a.id.localeCompare(b.id))) {
    const first = dayNumber(bar.firstDay);
    let i = ends.findIndex((end) => end < first);
    if (i < 0) i = ends.length;
    ends[i] = dayNumber(bar.lastDay);
    lane.set(bar.id, i);
  }
  return { lane, count: Math.max(1, ends.length) };
}

export type DragMode = 'move' | 'start' | 'end';

/** The days of a bar after it was dragged by so many days; stretching never turns it inside out. */
export function dragged(bar: Span, mode: DragMode, days: number): { firstDay: string; lastDay: string } {
  const first = dayNumber(bar.firstDay);
  const last = dayNumber(bar.lastDay);
  if (mode === 'move') return { firstDay: isoDay(first + days), lastDay: isoDay(last + days) };
  if (mode === 'start') return { firstDay: isoDay(Math.min(first + days, last)), lastDay: bar.lastDay };
  return { firstDay: bar.firstDay, lastDay: isoDay(Math.max(last + days, first)) };
}

/**
 * The days planned by dragging from one day to another, in either direction. Where a day is only
 * a few pixels wide (months, quarters) the days snap to whole weeks, Monday to Sunday.
 */
export function madeRange(from: string, to: string, wholeWeeks: boolean): { firstDay: string; lastDay: string } {
  const [first, last] = dayNumber(from) <= dayNumber(to) ? [from, to] : [to, from];
  return wholeWeeks ? { firstDay: mondayOf(first), lastDay: addDays(mondayOf(last), 6) } : { firstDay: first, lastDay: last };
}

/** Axis steps for a chart that has to show values up to <paramref name="max"/>: about five round steps. */
export function ticks(max: number): number[] {
  const rough = Math.max(max, 1) / 5;
  const power = 10 ** Math.floor(Math.log10(rough));
  const step = [1, 2, 5, 10].map((m) => m * power).find((s) => s >= rough) ?? 10 * power;
  const list: number[] = [];
  for (let v = 0; v < max + step; v += step) list.push(Math.round(v * 100) / 100);
  return list;
}

/** How near the edge of the shown plan the pointer has to be for the plan to run along, in pixels. */
export const EDGE_ZONE = 48;
/**
 * How far the plan scrolls in one frame while something is pulled to its edge: nothing in the
 * middle, faster the nearer the edge and beyond it, at most 24 pixels; negative towards the left.
 */
export function edgeSpeed(x: number, left: number, right: number): number {
  const into = (depth: number) => Math.ceil(Math.min(1, depth / EDGE_ZONE) * 24);
  if (x > right - EDGE_ZONE) return into(x - (right - EDGE_ZONE));
  if (x < left + EDGE_ZONE) return -into(left + EDGE_ZONE - x);
  return 0;
}

/** How far the pointer has to be pulled towards an edge since it was pressed before the plan runs along there, in pixels. */
export const EDGE_ARM = 8;
/**
 * `edgeSpeed`, but only once the pointer was pulled towards that edge since it was pressed at `pressedAt`.
 * The plan opens with today at its left edge: without this, pulling days open there (this week, the
 * most usual place) made the plan run back into the past at once, and weeks nobody chose were taken.
 */
export function edgeRun(x: number, left: number, right: number, pressedAt: number): number {
  const by = edgeSpeed(x, left, right);
  const towards = by < 0 ? pressedAt - x : x - pressedAt;
  return towards >= EDGE_ARM ? by : 0;
}

/** How far ahead missing travel data is flagged: flights are booked about a month before. */
export const TRAVEL_DUE_DAYS = 28;
/**
 * Whether missing travel data of an assignment is worth a mark today: only for assignments that
 * start within the next four weeks or are running, not for ones that are over or far ahead
 * (UX review 2026-12-07: the plan was full of marks nobody could act on yet).
 */
export function travelDue(a: { travelMissing?: boolean | null; firstDay: string; lastDay: string }, now: string): boolean {
  return a.travelMissing === true && a.lastDay >= now && a.firstDay <= addDays(now, TRAVEL_DUE_DAYS);
}
