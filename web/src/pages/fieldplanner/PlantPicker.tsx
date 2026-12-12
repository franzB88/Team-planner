/**
 * The plants of a function code as a pick list (Franz, 2026-12-02): nothing is chosen at first,
 * a plant is picked from the standard trades or typed in, and every chosen one is a chip that
 * can be taken off again.
 */
import { useState } from 'react';
import { useT } from '../../i18n';

/** As many plants as the server takes for one function code (`FunctionCodes.MaxTrades`). */
const MAX_PLANTS = 20;

export function PlantPicker({ offered, value, onChange, disabled }: {
  /** The standard trades, in their order. */
  offered: { name: string; category: string }[];
  value: string[];
  onChange: (plants: string[]) => void;
  disabled?: boolean;
}) {
  const t = useT().fieldPlanner.team;
  const [own, setOwn] = useState('');
  const full = value.length >= MAX_PLANTS;
  const add = (name: string) => {
    const plant = name.trim();
    if (plant && !full && !value.some((v) => v.toLowerCase() === plant.toLowerCase())) onChange([...value, plant]);
  };
  const addOwn = () => { add(own); setOwn(''); };
  const categories = [...new Set(offered.map((o) => o.category))];
  const open = offered.filter((o) => !value.includes(o.name));
  return (
    <div className="stack plant-picker">
      {value.length > 0 && (
        <div className="plant-chips">
          {value.map((name) => (
            <span key={name} className="chip plant-chip">
              {name}
              {!disabled && <button type="button" className="chip-x" aria-label={t.removePlant(name)} title={t.removePlant(name)} onClick={() => onChange(value.filter((v) => v !== name))}>×</button>}
            </span>
          ))}
        </div>
      )}
      {!disabled && (
        <div className="row plant-add">
          <select value="" disabled={full} aria-label={t.addPlant} onChange={(e) => add(e.target.value)}>
            <option value="">{t.addPlant}</option>
            {categories.map((category) => (
              <optgroup key={category} label={category}>
                {open.filter((o) => o.category === category).map((o) => <option key={o.name} value={o.name}>{o.name}</option>)}
              </optgroup>
            ))}
          </select>
          <input value={own} maxLength={100} disabled={full} placeholder={t.ownPlant} aria-label={t.ownPlant}
            onChange={(e) => setOwn(e.target.value)}
            onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); addOwn(); } }} />
          <button type="button" className="btn" disabled={full || !own.trim()} onClick={addOwn}>{t.addOwnPlant}</button>
        </div>
      )}
    </div>
  );
}
