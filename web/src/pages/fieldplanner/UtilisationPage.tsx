/**
 * Field Planner, "Utilisation" (docs/field-planner.md): for the leads and master admins, per
 * department the chart over the coming year. Areas: the internal heads and on top the externals,
 * always the full head count. Lines: demand, planned, open. Below it the percent of each week as
 * a strip of its own (100 % = the internal heads), never a second scale in the chart of the people.
 */
import { useEffect, useMemo, useState } from 'react';
import { ApiError, fieldPlanner, type DepartmentUtilisation, type Utilisation } from '../../lib/api';
import { errorText, useLanguage, useT } from '../../i18n';
import { mondayOf, ticks, today } from './schedule';

const W = 1000;
const LEFT = 44;
const RIGHT = 12;
const TOP = 12;
const H = 250;
const STRIP = 90;
const GAP = 46;

const round1 = (v: number) => Math.round(v * 10) / 10;

function Chart({ plan }: { plan: DepartmentUtilisation }) {
  const t = useT();
  const u = t.fieldPlanner.utilisation;
  const language = useLanguage();
  const [hover, setHover] = useState<number | null>(null);
  const weeks = plan.weeks;
  const n = weeks.length;
  // Everything in heads: five planned days are one person for the week.
  const rows = useMemo(() => weeks.map((w) => ({
    week: w.week, planned: (w.internal + w.external) / 5, open: w.open / 5, demand: (w.internal + w.external + w.open) / 5,
    internal: w.internal / 5, external: w.external / 5, percent: w.percent,
  })), [weeks]);
  const heads = plan.internalHeads + plan.externalHeads;
  const yTicks = ticks(Math.max(heads, ...rows.map((r) => r.demand), 1));
  const yMax = yTicks[yTicks.length - 1];
  const pTicks = ticks(Math.max(100, ...rows.map((r) => r.percent ?? 0))).filter((_, i, list) => list.length <= 4 || i % 2 === 0);
  const pMax = Math.max(pTicks[pTicks.length - 1], ...rows.map((r) => r.percent ?? 0));
  const step = (W - LEFT - RIGHT) / n;
  const x = (i: number) => LEFT + step * (i + 0.5);
  const y = (v: number) => TOP + H - (v / yMax) * H;
  const stripTop = TOP + H + GAP;
  const py = (v: number) => stripTop + STRIP - (v / pMax) * STRIP;
  const path = (key: 'demand' | 'planned' | 'open') => rows.map((r, i) => `${i === 0 ? 'M' : 'L'}${x(i).toFixed(1)},${y(r[key]).toFixed(1)}`).join(' ');
  const date = (iso: string, options: Intl.DateTimeFormatOptions) => new Date(`${iso}T00:00:00Z`).toLocaleDateString(language, { timeZone: 'UTC', ...options });
  // A label where a month begins.
  const starts = rows.map((r, i) => ({ i, iso: r.week })).filter(({ i, iso }) => i === 0 || iso.slice(5, 7) !== rows[i - 1].week.slice(5, 7));
  // The first label gives way when the next month begins right after it.
  const months = starts.length > 1 && starts[1].i < 3 ? starts.slice(1) : starts;
  const shown = hover === null ? null : rows[hover];

  return (
    <div className="util-chart" onMouseLeave={() => setHover(null)}>
      <svg viewBox={`0 0 ${W} ${stripTop + STRIP + 26}`} role="img" aria-label={u.chartLabel(plan.name)}
        onMouseMove={(e) => {
          const box = e.currentTarget.getBoundingClientRect();
          const i = Math.floor(((e.clientX - box.left) / box.width * W - LEFT) / step);
          setHover(i >= 0 && i < n ? i : null);
        }}>
        {yTicks.map((v) => (
          <g key={v}>
            <line x1={LEFT} x2={W - RIGHT} y1={y(v)} y2={y(v)} className="util-grid" />
            <text x={LEFT - 8} y={y(v) + 4} textAnchor="end" className="util-axis">{v}</text>
          </g>
        ))}
        <rect x={LEFT} y={y(plan.internalHeads)} width={W - LEFT - RIGHT} height={y(0) - y(plan.internalHeads)} className="util-area-internal" />
        <rect x={LEFT} y={y(heads)} width={W - LEFT - RIGHT} height={Math.max(0, y(plan.internalHeads) - y(heads) - 2)} className="util-area-external" />
        <path d={path('open')} className="util-line util-open" />
        <path d={path('planned')} className="util-line util-planned" />
        <path d={path('demand')} className="util-line util-demand" />
        {months.map(({ i, iso }) => <text key={iso} x={x(i) - step / 2 + 2} y={TOP + H + 18} className="util-axis">{date(iso, { month: 'short' })}</text>)}

        {pTicks.map((v) => (
          <g key={v}>
            <line x1={LEFT} x2={W - RIGHT} y1={py(v)} y2={py(v)} className="util-grid" />
            <text x={LEFT - 8} y={py(v) + 4} textAnchor="end" className="util-axis">{v} %</text>
          </g>
        ))}
        {rows.map((r, i) => r.percent !== null && r.percent > 0 && (
          <rect key={r.week} x={x(i) - step / 2 + 1} width={Math.max(1, step - 2)} y={py(r.percent)} height={stripTop + STRIP - py(r.percent)} rx={Math.min(3, step / 4)}
            className={r.percent > 100 ? 'util-bar util-bar-over' : 'util-bar'} />
        ))}
        <line x1={LEFT} x2={W - RIGHT} y1={py(100)} y2={py(100)} className="util-hundred" />
        {hover !== null && <line x1={x(hover)} x2={x(hover)} y1={TOP} y2={stripTop + STRIP} className="util-cross" />}
        {hover !== null && shown && (['demand', 'planned', 'open'] as const).map((k) => <circle key={k} cx={x(hover)} cy={y(shown[k])} r={4} className={`util-dot util-${k}`} />)}
      </svg>
      {shown && hover !== null && (
        <div className="util-tip" style={{ left: `${(x(hover) / W) * 100}%` }} data-side={hover > n / 2 ? 'left' : 'right'}>
          <strong>{u.weekOf(date(shown.week, { day: '2-digit', month: '2-digit', year: 'numeric' }))}</strong>
          <span>{u.heads}: {plan.internalHeads} + {plan.externalHeads}</span>
          <span>{u.demand}: {round1(shown.demand)}</span>
          <span>{u.planned}: {round1(shown.planned)} ({u.internalShort} {round1(shown.internal)}, {u.externalShort} {round1(shown.external)})</span>
          <span>{u.open}: {round1(shown.open)}</span>
          <span>{u.percent}: {shown.percent === null ? '–' : `${Math.round(shown.percent)} %`}</span>
        </div>
      )}
      <p className="util-legend hint">
        <span className="util-key util-area-internal" /> {u.internal} ({plan.internalHeads})
        <span className="util-key util-area-external" /> {u.external} ({plan.externalHeads})
        <svg className="util-key-line" viewBox="0 0 24 8"><path d="M0,4 L24,4" className="util-line util-demand" /></svg> {u.demand}
        <svg className="util-key-line" viewBox="0 0 24 8"><path d="M0,4 L24,4" className="util-line util-planned" /></svg> {u.planned}
        <svg className="util-key-line" viewBox="0 0 24 8"><path d="M0,4 L24,4" className="util-line util-open" /></svg> {u.open}
        <span className="util-key util-bar" /> {u.upTo100}
        <span className="util-key util-bar-over" /> {u.over100}
      </p>
      <details>
        <summary>{u.table}</summary>
        <div className="table-wrap">
          <table className="table">
            <thead><tr><th>{u.week}</th><th>{u.demand}</th><th>{u.planned}</th><th>{u.internal}</th><th>{u.external}</th><th>{u.open}</th><th>{u.percent}</th></tr></thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.week}>
                  <td>{date(r.week, { day: '2-digit', month: '2-digit', year: 'numeric' })}</td>
                  <td>{round1(r.demand)}</td><td>{round1(r.planned)}</td><td>{round1(r.internal)}</td><td>{round1(r.external)}</td><td>{round1(r.open)}</td>
                  <td>{r.percent === null ? '–' : `${Math.round(r.percent)} %`}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </details>
    </div>
  );
}

export function FieldPlannerUtilisation() {
  const t = useT();
  const u = t.fieldPlanner.utilisation;
  const [data, setData] = useState<Utilisation | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    fieldPlanner.utilisation(mondayOf(today()), 53).then(setData, (e) => setError(e instanceof ApiError ? e.code : 'unknown'));
  }, []);
  return (
    <div className="page page-wide stack">
      <h1>{u.title}</h1>
      <p className="hint">{u.intro}</p>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {!data ? !error && <p className="muted">{t.common.loading}</p>
        : data.departments.length === 0 ? <p className="card muted">{u.none}</p>
          : data.departments.map((d) => (
            <section key={d.departmentId} className="card stack">
              <div className="row">
                <h2 className="grow">{d.name}</h2>
                <a className="btn btn-ghost" href={fieldPlanner.utilisationWorkbook(d.departmentId)} download>{u.excel}</a>
              </div>
              {d.internalHeads + d.externalHeads === 0 && d.weeks.every((w) => w.internal + w.external + w.open === 0)
                ? <p className="muted">{u.empty}</p>
                : <Chart plan={d} />}
            </section>
          ))}
    </div>
  );
}
