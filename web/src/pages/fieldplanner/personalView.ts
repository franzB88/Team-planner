/**
 * How the signed-in person arranged Field Planner (docs/field-planner.md, "Everybody arranges the
 * own start page"): loaded once, changed at once on the screen and kept on the server. It only
 * orders and hides; what somebody may see is never decided here.
 */
import { useCallback, useEffect, useRef, useState } from 'react';
import { fieldPlanner, type PersonalView } from '../../lib/api';

/** The tiles of the start page in their standard order. */
export const TILES = ['numbers', 'plan', 'myNumbers', 'next', 'weeks', 'updates', 'schedule', 'urgent', 'moves', 'milestones', 'ending', 'clear', 'tasks', 'trips', 'together', 'travel', 'changed', 'calendar', 'myMilestones', 'year', 'trainings'] as const;
export type Tile = typeof TILES[number];

/** Which position the schedule opens when the person comes from the dashboard; read once by the schedule. */
export const OPEN_POSITION_KEY = 'ppm.fieldplanner.openPosition';
/** Coming from an opened job on the dashboard: the schedule opens cut to this project, once. */
export const OPEN_PROJECT_KEY = 'ppm.fieldplanner.openProject';

/** The tiles a person has, in their order: the ones they put first, then the rest in the standard order. */
export function orderedTiles(available: readonly Tile[], view: PersonalView): Tile[] {
  const own = (view.tiles ?? []).filter((k): k is Tile => available.includes(k as Tile));
  return [...own, ...available.filter((k) => !own.includes(k))];
}

/** A list with one entry moved to the place of another. */
export function moved<T>(list: readonly T[], from: T, to: T): T[] {
  if (from === to || !list.includes(from) || !list.includes(to)) return [...list];
  const rest = list.filter((x) => x !== from);
  const at = rest.indexOf(to) + (list.indexOf(from) < list.indexOf(to) ? 1 : 0);
  return [...rest.slice(0, at), from, ...rest.slice(at)];
}

export function usePersonalView() {
  const [view, setView] = useState<PersonalView | null>(null);
  const current = useRef<PersonalView>({});
  useEffect(() => {
    let live = true;
    fieldPlanner.view().then((v) => { if (live) { current.current = v; setView(v); } }, () => { if (live) setView({}); });
    return () => { live = false; };
  }, []);
  const patch = useCallback((change: Partial<PersonalView>) => {
    current.current = { ...current.current, ...change };
    setView(current.current);
    // A setting that could not be kept is no reason to interrupt the person; it is simply the standard next time.
    fieldPlanner.setView(current.current).catch(() => undefined);
  }, []);
  const reset = useCallback(() => {
    current.current = {};
    setView({});
    fieldPlanner.resetView().catch(() => undefined);
  }, []);
  return { view, patch, reset };
}
