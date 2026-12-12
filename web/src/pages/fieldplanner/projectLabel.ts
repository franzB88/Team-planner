/**
 * How a project is named where room is short, as on a bar of the schedule (Franz, 2026-12-03):
 * with enough room the customer, the site, the name and the number; with less the rear parts go
 * first; once the site would go, the short code stands instead.
 */
export interface NamedProject { shortCode: string; name: string; customer: string | null; site: string | null; code: string }

/** The ways to name the project, the longest first, the short code last. */
export function projectLabels(project: NamedProject): string[] {
  const parts = [project.customer, project.site, project.name, project.code].map((x) => (x ?? '').trim());
  // The site is the last part that may stand; without a site the name is.
  const least = parts[1] ? 2 : 3;
  const list: string[] = [];
  for (let n = parts.length; n >= least; n--) {
    const label = parts.slice(0, n).filter(Boolean).join(' · ');
    if (label && !list.includes(label)) list.push(label);
  }
  return [...list.filter((x) => x !== project.shortCode), project.shortCode];
}

let canvas: CanvasRenderingContext2D | null | undefined;
/** The width of a text on a bar. Where nothing can measure, a careful estimate. */
export function barTextWidth(text: string): number {
  if (canvas === undefined) {
    try { canvas = document.createElement('canvas').getContext('2d'); } catch { canvas = null; }
    if (canvas) canvas.font = '600 11.5px Barlow, "Segoe UI", sans-serif';
  }
  return canvas ? canvas.measureText(text).width : text.length * 6.6;
}

/** The longest label that fits the width; the last one where none does. */
export function fitLabel(labels: string[], width: number, measure: (text: string) => number = barTextWidth): string {
  return labels.find((x) => measure(x) <= width) ?? labels[labels.length - 1] ?? '';
}
