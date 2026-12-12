/**
 * The timeline of the Field Planner schedule (docs/field-planner.md, "Planning by dragging"):
 * header with months and weeks (zoomed in far enough, every single day), lines with bars in lanes. The plan zooms without steps
 * (Ctrl + wheel, two fingers, or the slider of the page) and moves in time by scrolling sideways. Whoever plans drags across an empty
 * spot to create, drags a bar to move it and its ends to make it longer or shorter; a click on a
 * bar opens it. What the person may do is the server's answer (`Schedule.canEdit`, `own`, `mine`).
 */
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type PointerEvent as ReactPointerEvent, type ReactNode } from 'react';
import type { CodeEntry, PlannedAssignment, Schedule, SchedulePerson, ScheduleView } from '../../lib/api';
import { useLanguage, useT } from '../../i18n';
import { addDays, dayNumber, dragged, edgeRun, lanes, madeRange, today, travelDue, type DragMode } from './schedule';
import { moved as reordered } from './personalView';
import { fitLabel, projectLabels } from './projectLabel';

/** The views of the schedule page, plus the two of the detail pages: one project, one person. */
export type BoardView = ScheduleView | 'project' | 'person';
/** What work is booked on. */
export type Target = { projectId?: string; costCenterId?: string };
/** Pixels per day: how far the plan zooms out and in, and where it starts. */
export const DAY_WIDTH = { min: 2.5, max: 44, start: 9 };
export const clampDayWidth = (px: number) => Math.min(DAY_WIDTH.max, Math.max(DAY_WIDTH.min, px));
/** From this width on a day has its own cell in the header and is planned day by day; below it, week by week. */
const DAYS_FROM = 18;
/** From this width on every day has its thin line. */
const DAY_LINES_FROM = 5;
const LANE = 26;

/** A line added to a project that has no days yet: function and person are chosen in the line itself. */
export interface FreshLine {
  id: string;
  target: Target;
  /** "COM:ME", or empty. */
  code: string;
  personId: string | null;
}

/** Days dragged on an empty spot. Without a target the page asks what to plan there. */
export interface CreateRequest {
  personId: string | null;
  firstDay: string;
  lastDay: string;
  target?: Target;
  function?: string;
  field?: string;
  /** The WBS element of the block the line stands in. */
  wbsElementId?: string;
  /** The fresh line the days were dragged on; it becomes a real line. */
  freshId?: string;
  /** Where the pointer was let go, for the list of choices. */
  x: number;
  y: number;
}
type LineSetup = Omit<CreateRequest, 'firstDay' | 'lastDay' | 'x' | 'y'>;

export function useDay() {
  const language = useLanguage();
  return useCallback((iso: string, options: Intl.DateTimeFormatOptions = { day: '2-digit', month: '2-digit', year: 'numeric' }) =>
    new Date(`${iso}T00:00:00Z`).toLocaleDateString(language, { timeZone: 'UTC', ...options }), [language]);
}

interface Drag { id: string; mode: DragMode; startX: number; days: number }
interface Making { key: string; from: number; to: number }

export function Timeline({ schedule, start, weeks, dayWidth, onZoom, openAt, compact = false, filter, view, order, onOrder, scopeId, shownProjects, fresh, codes, onFresh, onAddLine, onOpen, onCreate, onDrop, onOpenProject, onOpenPerson }: {
  schedule: Schedule;
  start: string;
  weeks: number;
  /** Pixels per day. */
  dayWidth: number;
  /** The person zooms (Ctrl + wheel, two fingers); without it the plan keeps its width. */
  onZoom?: (dayWidth: number) => void;
  /** The day (counted from `start`) that stands at the left edge when the plan opens. */
  openAt?: number;
  /** Low lines and bars, where the plan is one tile among others (the dashboard). */
  compact?: boolean;
  filter: string;
  view: BoardView;
  /** The planned people in the order the person put their lines; the rest follows by name. */
  order: string[];
  onOrder: ((personIds: string[]) => void) | null;
  /** The project of the view "project", the planned person of the view "person". */
  scopeId?: string;
  /** Projects shown as a block although nothing is planned there yet. */
  shownProjects: { id: string; label: string; colour?: number }[];
  fresh: FreshLine[];
  /** Functions and fields a fresh line chooses from; null for whoever only reads. */
  codes: { functions: CodeEntry[]; fields: CodeEntry[] } | null;
  onFresh: (line: FreshLine, remove?: boolean) => void;
  onAddLine: (target: Target) => void;
  onOpen: (a: PlannedAssignment) => void;
  onCreate: (request: CreateRequest) => void;
  onDrop: (a: PlannedAssignment, days: { firstDay: string; lastDay: string }) => void;
  onOpenProject?: (projectId: string) => void;
  onOpenPerson?: (person: SchedulePerson) => void;
}) {
  const t = useT();
  const p = t.fieldPlanner.plan;
  const day = useDay();
  const px = dayWidth;
  const first = dayNumber(start);
  const days = weeks * 7;
  const width = days * px;
  const [drag, setDrag] = useState<Drag | null>(null);
  const [making, setMaking] = useState<Making | null>(null);
  const moved = useRef(false);
  /** Where the pointer is while days are pulled open or a bar is dragged, and the line the days are pulled open in. */
  const pointerX = useRef<number | null>(null);
  /** Where the pointer was pressed, on the screen: the plan runs along only once it is pulled from there towards an edge. */
  const pressedX = useRef(0);
  const makingTrack = useRef<Element | null>(null);
  const touch = useRef(false);
  const canEdit = schedule.canEdit;
  // Whoever is planned in the department may enter the own days in the office; not on a plan that is only shown.
  const ownOffice = !compact && schedule.people.some((x) => x.self);
  // A project can hold fifty people (Franz, 2026-12-03): there every line is one low line of text.
  const slim = view === 'project' || view === 'byProject';
  const [rowMin, barTop] = compact ? [22, 3] : slim ? [30, 4] : [44, 11];
  const laneHeight = compact ? 18 : LANE;

  // The lines in the person's own order; whoever is not in it follows as the server sorted them.
  const people = useMemo(() => {
    const at = (x: SchedulePerson) => { const i = order.indexOf(x.personId); return i < 0 ? order.length : i; };
    return [...schedule.people].sort((a, b) => at(a) - at(b));
  }, [schedule.people, order]);
  const shown = useMemo(() => schedule.assignments.filter((a) => !filter || a.kind !== 'Work' || a.projectId === filter || a.costCenterId === filter), [schedule, filter]);
  const months = useMemo(() => {
    const list: { left: number; width: number; label: string }[] = [];
    for (let d = 0; d < days;) {
      const iso = addDays(start, d);
      const next = Math.min(days, d + new Date(Date.UTC(Number(iso.slice(0, 4)), Number(iso.slice(5, 7)), 0)).getUTCDate() - Number(iso.slice(8)) + 1);
      list.push({ left: d * px, width: (next - d) * px, label: day(iso, { month: px < 6 ? 'short' : 'long', year: 'numeric' }) });
      d = next;
    }
    return list;
  }, [start, days, px, day]);
  const todayDay = today();
  const now = dayNumber(todayDay) - first;
  // Days since the Monday before the first day: the weekly pattern behind the lines starts there.
  const sinceMonday = (((first - 4) % 7) + 7) % 7;
  const withDays = px >= DAYS_FROM;
  const dayCells = useMemo(() => (withDays ? Array.from({ length: days }, (_, d) => {
    const iso = addDays(start, d);
    return { weekday: day(iso, { weekday: 'narrow' }), number: Number(iso.slice(8)), full: day(iso, { weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' }), weekend: (sinceMonday + d) % 7 >= 5 };
  }) : []), [withDays, days, start, day, sinceMonday]);
  // Narrow weeks name only every second or fourth Monday.
  const weekEvery = 7 * px >= 19 ? 1 : 7 * px >= 9.5 ? 2 : 4;

  // Zooming without steps (Franz, 2026-12-03): the day under the pointer stays where it is.
  const scroller = useRef<HTMLDivElement>(null);
  // The first day in sight, so that a bar cut at the left edge still shows what it is: its text
  // starts where the bar comes into view (UX review 2026-12-07). Counted in steps of about 12 px.
  const [seenFrom, setSeenFrom] = useState(0);
  useEffect(() => {
    const el = scroller.current;
    if (!el) return undefined;
    const step = Math.max(1, Math.ceil(12 / px));
    const read = () => setSeenFrom(Math.ceil(el.scrollLeft / px / step) * step);
    read();
    el.addEventListener('scroll', read, { passive: true });
    return () => el.removeEventListener('scroll', read);
  }, [px]);
  const anchor = useRef<{ day: number; x: number } | null>(null);
  const shownPx = useRef(px);
  const live = useRef({ px, onZoom });
  live.current = { px, onZoom };
  useLayoutEffect(() => {
    const el = scroller.current;
    if (!el || shownPx.current === px) return;
    // Zoomed from outside (the slider): the left edge stays.
    const at = anchor.current ?? { day: el.scrollLeft / shownPx.current, x: 0 };
    el.scrollLeft = at.day * px - at.x;
    anchor.current = null;
    shownPx.current = px;
  }, [px]);
  useLayoutEffect(() => {
    if (openAt !== undefined && scroller.current) scroller.current.scrollLeft = openAt * live.current.px;
  }, [openAt]);
  useEffect(() => {
    const el = scroller.current;
    if (!el) return undefined;
    const zoomAt = (clientX: number, factor: number) => {
      const { px: now, onZoom: zoomTo } = live.current;
      const next = clampDayWidth(now * factor);
      if (!zoomTo || next === now) return;
      const name = (el.querySelector('.plan-name') as HTMLElement | null)?.offsetWidth ?? 0;
      const x = Math.max(0, clientX - el.getBoundingClientRect().left - name);
      // Several steps before the next drawing start from the same day.
      anchor.current = anchor.current ?? { day: (el.scrollLeft + x) / shownPx.current, x };
      zoomTo(next);
    };
    // A pinch on a touchpad arrives as a wheel with Ctrl held.
    const wheel = (e: WheelEvent) => {
      if (!e.ctrlKey && !e.metaKey) return;
      e.preventDefault();
      zoomAt(e.clientX, Math.exp(-e.deltaY * (e.deltaMode === 1 ? 0.05 : 0.0025)));
    };
    let pinch = 0;
    const gap = (e: TouchEvent) => Math.abs(e.touches[0].clientX - e.touches[1].clientX) || 1;
    const touchStart = (e: TouchEvent) => { pinch = e.touches.length === 2 ? gap(e) : 0; };
    const touchMove = (e: TouchEvent) => {
      if (e.touches.length !== 2 || !pinch) return;
      e.preventDefault();
      const now = gap(e);
      zoomAt((e.touches[0].clientX + e.touches[1].clientX) / 2, now / pinch);
      pinch = now;
    };
    el.addEventListener('wheel', wheel, { passive: false });
    el.addEventListener('touchstart', touchStart, { passive: true });
    el.addEventListener('touchmove', touchMove, { passive: false });
    return () => { el.removeEventListener('wheel', wheel); el.removeEventListener('touchstart', touchStart); el.removeEventListener('touchmove', touchMove); };
  }, []);
  const marked = view === 'project' ? scopeId : filter;
  const milestones = marked ? (schedule.projects.find((x) => x.id === marked)?.milestones ?? []).filter((m) => m.date && dayNumber(m.date) >= first && dayNumber(m.date) < first + days) : [];

  // Every project has its colour (Franz, 2026-12-02); cost centers, absences and the plans of other departments keep theirs.
  const colourOf = useMemo(() => new Map(schedule.projects.map((x) => [x.id, x.colour])), [schedule.projects]);
  // With room a bar names the customer, the site, the project and its number; with less, the rear parts go first (Franz, 2026-12-03).
  const labelsOf = useMemo(() => new Map(schedule.projects.map((x) => [x.id, projectLabels(x)])), [schedule.projects]);
  const barColour = (a: PlannedAssignment) => {
    const colour = a.kind === 'Work' && a.own && a.projectId ? colourOf.get(a.projectId) : undefined;
    if (colour === undefined) return {};
    return a.personId ? { background: `var(--plan-c${colour})` } : { color: `var(--plan-c${colour})`, borderColor: `var(--plan-c${colour})` };
  };
  /** The bar behind the stays of an assignment: the colour of the project, pale. */
  const paleColour = (a: PlannedAssignment) => {
    const colour = a.projectId ? colourOf.get(a.projectId) : undefined;
    return { background: `color-mix(in srgb, ${colour === undefined ? 'var(--accent)' : `var(--plan-c${colour})`} 26%, var(--surface))` };
  };

  // The lead moves every row of the department, a team member the own work and the own days in the office.
  const movable = (a: PlannedAssignment) => a.own && (canEdit || (a.mine && (a.kind === 'Work' || a.kind === 'Office')));
  function down(e: ReactPointerEvent, a: PlannedAssignment, mode: DragMode) {
    if (!movable(a) || e.button !== 0) return;
    e.stopPropagation();
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    moved.current = false;
    pointerX.current = e.clientX;
    pressedX.current = e.clientX;
    setDrag({ id: a.id, mode, startX: e.clientX + (scroller.current?.scrollLeft ?? 0), days: 0 });
  }
  function move(e: ReactPointerEvent) {
    if (!drag) return;
    pointerX.current = e.clientX;
    // Counted with the place the plan is scrolled to, so that the bar follows when the plan runs along.
    const d = Math.round((e.clientX + (scroller.current?.scrollLeft ?? 0) - drag.startX) / px);
    if (d !== 0) moved.current = true;
    if (d !== drag.days) setDrag({ ...drag, days: d });
  }
  // An end's own "up" stops there: it used to reach the bar as well, the change was saved twice and the person got two notices of it.
  function up(a: PlannedAssignment) {
    if (!drag) return;
    const result = dragged(a, drag.mode, drag.days);
    setDrag(null);
    if (result.firstDay !== a.firstDay || result.lastDay !== a.lastDay) onDrop(a, result);
  }

  // Creating: press on an empty spot, pull across the days, let go. A finger taps instead, so that it can still scroll the plan.
  const dayAt = (e: { clientX: number; currentTarget: Element }) =>
    Math.max(0, Math.min(days - 1, Math.floor((e.clientX - e.currentTarget.getBoundingClientRect().left) / px)));
  // Pulled to the edge of what is shown, the plan runs along (Franz, 2026-12-07), so that a longer time can be chosen
  // than fits on the screen: while days are pulled open and while a bar is moved or stretched. The nearer the edge, the faster.
  const active = making !== null || drag !== null;
  useEffect(() => {
    if (!active) return;
    let frame = 0;
    const step = () => {
      frame = requestAnimationFrame(step);
      const el = scroller.current;
      const x = pointerX.current;
      if (!el || x === null) return;
      const box = el.getBoundingClientRect();
      const left = box.left + (el.querySelector<HTMLElement>('.plan-name')?.offsetWidth ?? 0);
      const by = edgeRun(x, left, box.right, pressedX.current);
      if (by === 0) return;
      const before = el.scrollLeft;
      el.scrollLeft = before + by;
      if (el.scrollLeft === before) return;
      const track = makingTrack.current;
      if (track) {
        const d = Math.max(0, Math.min(days - 1, Math.floor((x - track.getBoundingClientRect().left) / px)));
        setMaking((m) => (m && m.to !== d ? { ...m, to: d } : m));
      }
      setDrag((g) => {
        if (!g) return g;
        const d = Math.round((x + el.scrollLeft - g.startX) / px);
        if (d !== 0) moved.current = true;
        return d === g.days ? g : { ...g, days: d };
      });
    };
    frame = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frame);
  }, [active, days, px]);
  useEffect(() => { if (!making) makingTrack.current = null; }, [making]);

  const request = (setup: LineSetup, from: number, to: number, e: { clientX: number; clientY: number }) =>
    onCreate({ ...setup, ...madeRange(addDays(start, from), addDays(start, to), !withDays), x: e.clientX, y: e.clientY });

  function line(key: string, name: ReactNode, bars: PlannedAssignment[], setup: LineSetup | null, sortable?: SchedulePerson, extraClass = '') {
    const { lane, count } = lanes(bars);
    const ghost = making?.key === key ? madeRange(addDays(start, making.from), addDays(start, making.to), !withDays) : null;
    return (
      <div key={key} className={`plan-row${extraClass}`} style={{ height: Math.max(rowMin, count * laneHeight + (compact ? 4 : 8)) }}>
        <div className={`plan-name${sortable && onOrder ? ' plan-sortable' : ''}`} draggable={!!sortable && !!onOrder}
          onDragStart={(e) => { if (sortable) { e.dataTransfer.setData('text/plain', sortable.personId); e.dataTransfer.effectAllowed = 'move'; } }}
          onDragOver={(e) => { if (sortable && onOrder) e.preventDefault(); }}
          onDrop={(e) => {
            const from = people.find((x) => x.personId === e.dataTransfer.getData('text/plain'));
            // Lines change places inside their block: the internal people and the externals stay apart.
            if (!sortable || !onOrder || !from || from.internal !== sortable.internal) return;
            e.preventDefault();
            onOrder(reordered(people.map((x) => x.personId), from.personId, sortable.personId));
          }}>{name}</div>
        <div className={`plan-track${setup ? ' plan-creatable' : ''}`} style={{ width }}
          onPointerDown={(e) => {
            touch.current = e.pointerType === 'touch';
            if (!setup || e.target !== e.currentTarget || e.button !== 0 || touch.current) return;
            e.currentTarget.setPointerCapture(e.pointerId);
            const d = dayAt(e);
            pointerX.current = e.clientX;
            pressedX.current = e.clientX;
            makingTrack.current = e.currentTarget;
            setMaking({ key, from: d, to: d });
          }}
          onPointerMove={(e) => { if (making?.key === key) { pointerX.current = e.clientX; const d = dayAt(e); if (d !== making.to) setMaking({ ...making, to: d }); } }}
          onPointerUp={(e) => { if (setup && making?.key === key) { setMaking(null); request(setup, making.from, making.to, e); } }}
          onPointerCancel={() => setMaking(null)}
          onClick={(e) => { if (setup && touch.current && e.target === e.currentTarget) { const d = dayAt(e); request(setup, d, d, e); } }}>
          {ghost && <div className="plan-bar plan-ghost" style={{ left: (dayNumber(ghost.firstDay) - first) * px, width: (dayNumber(ghost.lastDay) - dayNumber(ghost.firstDay) + 1) * px - 2, top: barTop }} />}
          {bars.map((a) => {
            const at = drag?.id === a.id ? dragged(a, drag.mode, drag.days) : a;
            const left = Math.max(0, dayNumber(at.firstDay) - first);
            const right = Math.min(days, dayNumber(at.lastDay) - first + 1);
            if (right <= left) return null;
            const editable = movable(a);
            const flagged = travelDue(a, todayDay);
            const text = a.kind === 'Work' ? a.label || a.code || p.kinds.Work : p.kinds[a.kind];
            const title = `${text} · ${day(at.firstDay)} – ${day(at.lastDay)}${a.code ? ` · ${a.code}` : ''}`
              + `${a.department ? ` · ${a.department}` : ''}${a.overbooked ? ` · ${p.overbooked}` : ''}${a.changed ? ` · ${p.movedByMember}` : ''}${flagged ? ` · ${p.travelMissing}` : ''}`;
            const names = a.kind === 'Work' && a.projectId ? labelsOf.get(a.projectId) : undefined;
            // What fits the width it has: 12 pixels of padding, and the mark of missing travel data at the end.
            const fitted = (width: number) => `${a.changed ? '● ' : ''}${names ? fitLabel(names, width - 14 - (a.changed ? 12 : 0)) : text}`;
            const hidden = Math.min(Math.max(0, seenFrom - left), Math.max(0, right - left - 1)) * px;
            const label = fitted((right - left) * px - hidden - 2 - (flagged ? 20 : 0));
            // Several stays on site split the bar (Franz, 2026-12-03); the assignment stays one, so
            // the pale bar behind them is still what is moved, stretched and opened. Moved as a whole,
            // the stays move with it.
            const by = drag?.id === a.id && drag.mode === 'move' ? drag.days : 0;
            const parts = (a.stays ?? []).map((s) => ({ from: Math.max(left, dayNumber(s.firstDay) + by - first), to: Math.min(right, dayNumber(s.lastDay) + by - first + 1) })).filter((s) => s.to > s.from);
            return (
              <div key={a.id} role="button" tabIndex={0} title={title}
                className={`plan-bar plan-${a.kind.toLowerCase()}${parts.length > 0 ? ' plan-split' : ''}${a.own ? '' : ' plan-foreign'}${a.personId ? '' : ' plan-open'}${a.overbooked ? ' plan-over' : ''}${editable ? ' plan-editable' : ''}${a.changed ? ' plan-changed' : ''}`}
                style={{ left: left * px, width: (right - left) * px - 2, top: (count === 1 ? barTop : compact ? 2 : 4) + (lane.get(a.id) ?? 0) * laneHeight, ...(parts.length > 0 ? paleColour(a) : barColour(a)) }}
                onPointerDown={(e) => down(e, a, 'move')} onPointerMove={move} onPointerUp={() => up(a)}
                onClick={(e) => { e.stopPropagation(); if (!moved.current) onOpen(a); }}
                onKeyDown={(e) => { if (e.key === 'Enter') onOpen(a); }}>
                {editable && <span className="plan-grip plan-grip-start" onPointerDown={(e) => down(e, a, 'start')} onPointerMove={move} onPointerUp={(e) => { e.stopPropagation(); up(a); }} />}
                {parts.map((s) => {
                  const cut = Math.min(Math.max(0, seenFrom - s.from), Math.max(0, s.to - s.from - 1)) * px;
                  return <span key={s.from} className="plan-stay" style={{ left: (s.from - left) * px, width: (s.to - s.from) * px - 2, ...(cut > 0 ? { paddingLeft: cut + 6 } : {}), ...barColour(a) }}>{fitted((s.to - s.from) * px - cut - 2)}</span>;
                })}
                <span className="plan-bar-text" style={hidden > 0 ? { marginLeft: hidden } : undefined}>{parts.length > 0 ? '' : label}</span>
                {flagged && <span className="plan-flag" title={p.travelMissing} aria-label={p.travelMissing}>!</span>}
                {editable && <span className="plan-grip plan-grip-end" onPointerDown={(e) => down(e, a, 'end')} onPointerMove={move} onPointerUp={(e) => { e.stopPropagation(); up(a); }} />}
              </div>
            );
          })}
        </div>
      </div>
    );
  }

  // No function code under the names (Franz, 2026-12-02); an external shows the company.
  const personName = (x: SchedulePerson, more = '') => {
    const below = [x.internal ? '' : x.company ?? '', more].filter(Boolean).join(' · ');
    return (
      <>
        {onOpenPerson ? <button type="button" className="plan-link" onClick={() => onOpenPerson(x)}><strong>{x.name}</strong></button> : <strong>{x.name}</strong>}
        {below && <span className="muted">{below}</span>}
      </>
    );
  };
  const person = (x: SchedulePerson) => line(x.personId, personName(x), shown.filter((a) => a.personId === x.personId),
    // A team member drags on the own line only: days in the office.
    canEdit || (x.self && ownOffice) ? { personId: x.personId } : null, view === 'team' ? x : undefined);
  const own = people.filter((x) => x.internal);
  const externals = people.filter((x) => !x.internal);
  const openPositions = shown.filter((a) => a.personId === null);
  const group = (key: string, label: ReactNode) => (
    <div key={key} className="plan-row plan-group"><div className="plan-name"><span>{label}</span></div><div className="plan-track" style={{ width }} /></div>
  );
  // What work is booked on: the projects first, then the cost centers.
  const targets = [
    ...schedule.projects.map((x) => ({ key: x.id, label: `${x.shortCode} · ${x.name}`, projectId: x.id as string | undefined, target: { projectId: x.id } as Target, has: (a: PlannedAssignment) => a.projectId === x.id })),
    ...shownProjects.filter((x) => !schedule.projects.some((s) => s.id === x.id))
      .map((x) => ({ key: x.id, label: x.label, projectId: x.id as string | undefined, target: { projectId: x.id } as Target, has: (a: PlannedAssignment) => a.projectId === x.id })),
    ...schedule.costCenters.map((c) => ({ key: c.id, label: `${c.number} · ${c.name}`, projectId: undefined as string | undefined, target: { costCenterId: c.id } as Target, has: (a: PlannedAssignment) => a.costCenterId === c.id })),
  ];
  const sameTarget = (a: Target, b: Target) => (a.projectId ?? '') === (b.projectId ?? '') && (a.costCenterId ?? '') === (b.costCenterId ?? '');
  const codeOf = (a: { function: string; field: string }) => (a.function ? (a.field ? `${a.function}:${a.field}` : a.function) : '');

  /** A project or cost center as a block: one line per person and function there, the lines being added, and "Add line". */
  function block(x: (typeof targets)[number], heading: boolean) {
    const bars = shown.filter((a) => a.kind === 'Work' && x.has(a));
    // One line per person, function and WBS element; the lines stand in blocks by WBS element (Franz, 2026-12-03).
    const lines = new Map<string, { personId: string | null; code: string; wbs: string | null; bars: PlannedAssignment[] }>();
    for (const a of bars) {
      const key = `${a.wbsElementId ?? ''}|${a.personId ?? ''}|${codeOf(a)}`;
      const entry = lines.get(key) ?? { personId: a.personId, code: codeOf(a), wbs: a.wbsElementId, bars: [] };
      entry.bars.push(a);
      lines.set(key, entry);
    }
    const rank = (personId: string | null) => { const i = people.findIndex((who) => who.personId === personId); return i < 0 ? people.length : i; };
    const wbsCode = (id: string | null) => schedule.wbsElements.find((w) => w.id === id)?.code ?? '';
    // The role of a line ends in the name of the trade of its WBS element, COM:ME:Oven (Franz, 2026-12-07).
    const roleOf = (l: { code: string; wbs: string | null }) => {
      const trade = schedule.wbsElements.find((w) => w.id === l.wbs)?.plantName ?? '';
      return l.code && trade ? `${l.code}:${trade}` : l.code;
    };
    // Without a WBS element last.
    const wbsRank = (id: string | null) => (id ? `0${wbsCode(id)}` : '1');
    const sorted = [...lines.entries()].sort(([, a], [, b]) => wbsRank(a.wbs).localeCompare(wbsRank(b.wbs)) || rank(a.personId) - rank(b.personId) || a.code.localeCompare(b.code));
    const withWbs = sorted.some(([, l]) => l.wbs);
    const adding = fresh.filter((f) => sameTarget(f.target, x.target));
    const option = (e: CodeEntry) => <option key={e.code} value={e.code}>{e.code}</option>;
    return (
      <div key={x.key}>
        {heading && group(`g-${x.key}`, x.projectId && onOpenProject
          ? <button type="button" className="plan-link" onClick={() => onOpenProject(x.projectId!)}>{x.label}</button> : x.label)}
        {sorted.map(([key, l], i) => {
          const who = people.find((y) => y.personId === l.personId);
          const [fn = '', field = ''] = l.code.split(':');
          // In a project the line is a function: its code has a column of its own after the name.
          const row = line(`${x.key}/${key}`, (
            <>
              {who ? personName(who) : <span>{p.nobodyYet}</span>}
              <span className="plan-role" title={roleOf(l)}>{roleOf(l)}</span>
            </>
          ), l.bars, canEdit ? { personId: l.personId, target: x.target, function: fn, field, wbsElementId: l.wbs ?? undefined } : null);
          // A narrow line of its own opens the block of each WBS element.
          const opens = withWbs && (i === 0 || sorted[i - 1][1].wbs !== l.wbs);
          return opens ? [<div key={`w-${x.key}/${l.wbs ?? ''}`} className="plan-row plan-group plan-wbs"><div className="plan-name"><span>{l.wbs ? wbsCode(l.wbs) : p.withoutWbs}</span></div><div className="plan-track" style={{ width }} /></div>, row] : row;
        })}
        {canEdit && codes && adding.map((f) => {
          const [fn = '', field = ''] = f.code.split(':');
          return line(`fresh/${f.id}`, (
            <div className="plan-fresh">
              <select value={fn} aria-label={t.fieldPlanner.team.function} onChange={(e) => onFresh({ ...f, code: e.target.value ? (field ? `${e.target.value}:${field}` : e.target.value) : '' })}>
                <option value="">{t.fieldPlanner.team.function}</option>
                {codes.functions.map(option)}
              </select>
              <select value={field} disabled={!fn} aria-label={t.fieldPlanner.team.field} onChange={(e) => onFresh({ ...f, code: e.target.value ? `${fn}:${e.target.value}` : fn })}>
                <option value="">{t.fieldPlanner.team.field}</option>
                {codes.fields.map(option)}
              </select>
              <select className="plan-fresh-person" value={f.personId ?? ''} aria-label={p.person} onChange={(e) => onFresh({ ...f, personId: e.target.value || null })}>
                <option value="">{p.nobodyYet}</option>
                {people.map((who) => <option key={who.personId} value={who.personId}>{who.name}</option>)}
              </select>
              <button type="button" className="chip-x" aria-label={p.removeLine} title={p.removeLine} onClick={() => onFresh(f, true)}>×</button>
            </div>
          ), [], { personId: f.personId, target: x.target, function: fn, field, freshId: f.id }, undefined, ' plan-fresh-row');
        })}
        {canEdit && codes && (
          <div className="plan-row plan-add">
            <div className="plan-name"><button type="button" className="plan-link" onClick={() => onAddLine(x.target)}>{p.addLine}</button></div>
            <div className="plan-track" style={{ width }}>{adding.length > 0 && <span className="plan-add-hint">{p.addLineHint}</span>}</div>
          </div>
        )}
      </div>
    );
  }

  /** One person: everything together, then one line per project or cost center, then the absences. */
  function personLines(who: SchedulePerson, plan: boolean) {
    const mine = shown.filter((a) => a.personId === who.personId);
    const absences = mine.filter((a) => a.kind !== 'Work');
    return (
      <>
        {view === 'person' && line('all', <strong>{p.allTogether}</strong>, mine, plan ? { personId: who.personId } : null)}
        {targets.filter((x) => mine.some((a) => a.kind === 'Work' && x.has(a))).map((x) => {
          const bars = mine.filter((a) => a.kind === 'Work' && x.has(a));
          return line(x.key, (
            <>
              {x.projectId && onOpenProject ? <button type="button" className="plan-link" onClick={() => onOpenProject(x.projectId!)}><strong>{x.label}</strong></button> : <strong>{x.label}</strong>}
              <span className="muted">{[...new Set(bars.map((a) => a.code).filter(Boolean))].join(', ')}</span>
            </>
          ), bars, plan ? { personId: who.personId, target: x.target, function: bars[0]?.function, field: bars[0]?.field } : null);
        })}
        {absences.length > 0 && view !== 'person' && line('absences', <strong>{p.absences}</strong>, absences, null)}
      </>
    );
  }

  const self = schedule.people.find((x) => x.self);
  let body: ReactNode;
  if (view === 'me' && self) {
    body = person(self);
  } else if (view === 'myProjects' && self) {
    body = personLines(self, false);
  } else if (view === 'person') {
    const who = schedule.people.find((x) => x.personId === scopeId);
    body = who ? personLines(who, canEdit) : null;
  } else if (view === 'project') {
    const x = targets.find((y) => y.projectId === scopeId);
    body = x ? block(x, false) : null;
  } else if (view === 'byProject') {
    // Every project a block, also one that was only just added; a cost center only once something is planned on it.
    body = targets.filter((x) => (filter ? x.key === filter : true)
      && (shown.some((a) => a.kind === 'Work' && x.has(a)) || shownProjects.some((s) => s.id === x.key) || fresh.some((f) => sameTarget(f.target, x.target))))
      .map((x) => block(x, true));
  } else {
    body = (
      <>
        {schedule.whole && group('g-own', `${t.fieldPlanner.team.internal} (${own.length})`)}
        {own.map(person)}
        {schedule.whole && group('g-ext', `${t.fieldPlanner.team.external} (${externals.length})`)}
        {externals.map(person)}
        {schedule.whole && (canEdit || openPositions.length > 0) && group('g-open', `${p.openPositions} (${openPositions.length})`)}
        {schedule.whole && (canEdit || openPositions.length > 0) && line('open', <span className="muted">{p.openHint}</span>, openPositions, canEdit ? { personId: null } : null)}
      </>
    );
  }

  return (
    <div className={`plan card${slim ? ' plan-slim' : ''}${compact ? ' plan-compact' : ''}${withDays ? ' plan-days' : ''}${px >= DAY_LINES_FROM ? ' plan-daylines' : ''}`} ref={scroller}
      style={{ ['--plan-week' as string]: `${7 * px}px`, ['--plan-day' as string]: `${px}px`, ['--plan-shift' as string]: `${-sinceMonday * px}px` }}>
      <div className="plan-inner" style={{ width: `calc(${width}px + var(--plan-name))` }}>
        <div className={`plan-row plan-head${milestones.length > 0 ? ' plan-head-marked' : ''}`}>
          <div className="plan-name" />
          <div className="plan-track" style={{ width }}>
            {months.map((m) => <span key={m.left} className="plan-month" style={{ left: m.left, width: m.width }}>{m.width > 60 && <span className="plan-month-label">{m.label}</span>}</span>)}
            {dayCells.map((c, d) => (
              <span key={d} title={c.full} className={`plan-day${c.weekend ? ' plan-day-off' : ''}${d === now ? ' plan-day-now' : ''}`} style={{ left: d * px, width: px }}>
                <span>{c.weekday}</span>
                <strong>{c.number}</strong>
              </span>
            ))}
            {!withDays && Array.from({ length: weeks }, (_, w) => (
              <span key={w} className="plan-week" style={{ left: w * 7 * px, width: 7 * px }}>
                {7 * px >= 38 ? day(addDays(start, w * 7), { day: '2-digit', month: '2-digit' }) : w % weekEvery === 0 ? day(addDays(start, w * 7), { day: 'numeric' }) : ''}
              </span>
            ))}
            {milestones.map((m) => <span key={m.name} className="plan-milestone-label" style={{ left: (dayNumber(m.date!) - first) * px }}>{m.name}</span>)}
          </div>
        </div>
        <div className="plan-body">
          {body}
          <div className="plan-overlay" style={{ left: 'var(--plan-name)', width }}>
            {now >= 0 && now < days && <span className="plan-today" style={{ left: now * px + px / 2 }} title={p.today} />}
            {milestones.map((m) => <span key={m.name} className="plan-milestone" style={{ left: (dayNumber(m.date!) - first) * px + px / 2 }} />)}
          </div>
        </div>
      </div>
    </div>
  );
}
