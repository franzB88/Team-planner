/**
 * Minimal path router (history API). Enough for projects and org charts; a full router can replace
 * it when drawing routes arrive.
 */
import { useEffect, useRef, useState } from 'react';

const listeners = new Set<() => void>();

/**
 * Every address the app opens itself carries how many of its own pages lie behind it (`depth`).
 * A page opened from outside (a link in an email, a bookmark, the start of the app) has depth 0:
 * its back arrow then goes to the page above it instead of leaving the app.
 */
const DEPTH = 'ppmDepth';
/** Marks the extra entry of an opened full-screen panel, see `useBackCloses`. */
const PANEL = 'ppmPanel';

type Entry = { [DEPTH]?: number; [PANEL]?: boolean } | null;
const entry = (): Entry => (typeof history !== 'undefined' && history.state && typeof history.state === 'object' ? history.state as Entry : null);
const depth = (): number => entry()?.[DEPTH] ?? 0;
const notify = () => listeners.forEach((l) => l());

/**
 * Navigates without reloading the page. `replace` changes the address in place, so "back" skips
 * it: for forwarding addresses and for switching the view within the same screen.
 */
export function navigate(path: string, replace = false) {
  if (replace) history.replaceState({ [DEPTH]: depth() }, '', path);
  else history.pushState({ [DEPTH]: depth() + 1 }, '', path);
  notify();
}

/** Changes the address of the open screen (e.g. a filter or the selected item) without a step back and without re-rendering. */
export function replaceAddress(path: string) {
  history.replaceState({ ...entry(), [DEPTH]: depth() }, '', path);
}

/** Whether "back" stays in the app: the page before this one was opened by the app itself. */
export function canGoBack(): boolean {
  return depth() > 0;
}

/**
 * The back arrows of the screens: back to where the person came from (Franz, 2026-11-18), or to
 * `fallback` when the page was opened from outside the app.
 */
export function goBack(fallback: string) {
  if (canGoBack()) history.back();
  else navigate(fallback, true);
}

/** Whether the current history entry is the extra entry of an opened panel. */
export function panelEntry(): boolean {
  return !!entry()?.[PANEL];
}

/**
 * A full-screen panel on a phone (a task opened on a drawing, the new-task form) is one step
 * "back" for the person: Android's back button and the browser's back close it instead of
 * leaving the screen (Franz, 2026-11-18). While `open`, an extra history entry with the same
 * address is kept; "back" removes it and calls `close`, closing the panel in the app removes it too.
 * `close` must be safe to call when the panel is already closed. A page that is left while its panel is open keeps the entry, and opens the panel again when the
 * person comes back to it (`panelEntry`).
 */
export function useBackCloses(open: boolean, close: () => void, enabled = true) {
  const pushed = useRef(false);
  // "back" asked for by the hook itself, after the panel was closed in the app.
  const leaving = useRef(false);
  const closeRef = useRef(close);
  closeRef.current = close;
  useEffect(() => {
    if (!enabled) return;
    if (open && !pushed.current) {
      if (!panelEntry()) history.pushState({ [DEPTH]: depth() + 1, [PANEL]: true }, '', location.pathname + location.search);
      pushed.current = true;
    } else if (!open && pushed.current) {
      pushed.current = false;
      if (panelEntry()) { leaving.current = true; history.back(); }
    }
  }, [open, enabled]);
  useEffect(() => {
    if (!enabled) return;
    // `close` also runs after the hook's own step back, so the screen can set its address again on the entry below.
    const popped = () => {
      if ((pushed.current || leaving.current) && !panelEntry()) {
        pushed.current = false;
        leaving.current = false;
        closeRef.current();
      }
    };
    window.addEventListener('popstate', popped);
    return () => window.removeEventListener('popstate', popped);
  }, [enabled]);
}

/** Current path; re-renders on navigation and browser back/forward. */
export function usePath(): string {
  const [path, setPath] = useState(location.pathname);
  useEffect(() => {
    const update = () => setPath(location.pathname);
    listeners.add(update);
    window.addEventListener('popstate', update);
    return () => {
      listeners.delete(update);
      window.removeEventListener('popstate', update);
    };
  }, []);
  return path;
}

/**
 * Where a colleague confirms the sign-in at a connected Dürr company with the account here
 * (docs/decisions/0009-connected-installations.md). Whoever arrives signed out signs in first and stays on it.
 */
export const PARTNER_SIGN_IN_PATH = '/partner-sign-in';

/**
 * The page a signed-out visitor asked for, e.g. the link of a task in an email or in the dashboard
 * of their own Dürr company. They land there after signing in.
 */
let wanted: string | null = null;
export function rememberWantedPage(page: string): void { wanted = page; }
/** The remembered page; `take` forgets it. */
export function wantedPage(take = false): string | null {
  const page = wanted;
  if (take) wanted = null;
  return page;
}

/** Paths that work without a session. */
export const PUBLIC_PATHS = ['/sign-in', '/accept-invitation', '/forgot-password', '/reset-password', PARTNER_SIGN_IN_PATH];

/**
 * Matches a path against a pattern with `:name` parameters, e.g. `/projects/:id/:tab`.
 * Returns the parameters, or null if the path does not match.
 */
export function matchPath(pattern: string, path: string): Record<string, string> | null {
  const want = pattern.split('/').filter(Boolean);
  const have = path.split('/').filter(Boolean);
  if (want.length !== have.length) return null;
  const params: Record<string, string> = {};
  for (let i = 0; i < want.length; i++) {
    if (want[i]!.startsWith(':')) params[want[i]!.slice(1)] = decodeURIComponent(have[i]!);
    else if (want[i] !== have[i]) return null;
  }
  return params;
}
