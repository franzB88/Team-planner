import { describe, expect, it } from 'vitest';
import type { PlannedAssignment, Schedule } from '../../lib/api';
import { colleagues, countedDays, myMilestones, myPositions, myYear, nextAssignment, placeOf, trips } from './myDashboard';

const position = (id: string, personId: string | null, firstDay: string, lastDay: string, more: Partial<PlannedAssignment> = {}): PlannedAssignment => ({
  id, personId, kind: 'Work', projectId: 'p1', wbsElementId: null, costCenterId: null, label: 'VW17', function: 'COM', field: '', trades: [], code: 'COM',
  firstDay, lastDay, daysPerWeek: 5, note: '', own: true, department: null, overbooked: false, mine: personId === 'me', changed: false, travelMissing: false, stays: null, ...more,
});
const plan = (assignments: PlannedAssignment[]): Schedule[] => [{
  departmentId: 'd', people: ['me', 'b', 'c'].map((x) => ({ personId: x, memberId: `m-${x}`, name: `Person ${x.toUpperCase()}`, company: null, internal: true, function: '', field: '', trades: [], code: '', roleLabel: '', self: x === 'me' })),
  projects: [
    { id: 'p1', code: '01-1', shortCode: 'VW17', name: 'Paint shop', customer: 'Volkswagen', site: 'Taubaté', milestones: [{ name: 'SOI', date: '2026-12-27' }, { name: 'SOC', date: '2026-11-01' }], colour: 0, inUse: true },
    { id: 'p2', code: '01-2', shortCode: 'DE01', name: 'Demo', customer: null, site: null, milestones: [{ name: 'SOP', date: '2026-12-10' }], colour: 1, inUse: false },
  ],
  assignments,
} as unknown as Schedule];

// 2026-12-03 is a Thursday.
const TODAY = '2026-12-03';

describe('the dashboard of a team member', () => {
  it('takes the own positions once and names the next work', () => {
    const schedules = plan([
      position('2', 'me', '2026-12-08', '2027-01-16'),
      position('1', 'me', '2026-12-04', '2026-12-04', { kind: 'Vacation', projectId: null, label: '' }),
      position('3', 'b', '2026-12-01', '2026-12-20'),
    ]);
    const mine = myPositions([...schedules, ...schedules]);
    expect(mine.map((m) => m.a.id)).toEqual(['1', '2']);
    const next = nextAssignment(mine, TODAY)!;
    expect([next.a.id, next.running, next.days]).toEqual(['2', false, 5]);
    expect(placeOf(next)).toBe('Volkswagen · Taubaté · Paint shop');
    expect(nextAssignment(mine, '2026-12-10')).toMatchObject({ running: true, days: 37 });
    expect(nextAssignment(mine, '2027-02-01')).toBeNull();
  });

  it('lists the own trips from the stays where there are some', () => {
    const mine = myPositions(plan([
      position('1', 'me', '2026-12-08', '2027-01-16', { travelMissing: true, stays: [{ firstDay: '2026-12-08', lastDay: '2026-12-19' }, { firstDay: '2027-01-03', lastDay: '2027-01-16' }] }),
      position('2', 'me', '2026-12-23', '2026-12-30', { projectId: 'p2', label: 'DE01', travelMissing: null }),
      position('3', 'me', '2027-03-01', '2027-03-05'),
    ]));
    expect(trips(mine, TODAY).map((x) => [x.day, x.lastDay, x.place, x.travelMissing])).toEqual([
      ['2026-12-08', '2026-12-19', 'Taubaté', true], ['2026-12-23', '2026-12-30', 'Demo', null], ['2027-01-03', '2027-01-16', 'Taubaté', true],
    ]);
  });

  it('names who is on the same project at the same time', () => {
    const schedules = plan([
      position('1', 'me', '2026-12-08', '2026-12-19'),
      position('2', 'b', '2026-12-15', '2027-01-10'),
      position('3', 'b', '2026-12-01', '2026-12-09'),
      position('4', 'c', '2026-12-20', '2026-12-30'),
      position('5', 'c', '2026-12-08', '2026-12-19', { projectId: 'p2' }),
    ]);
    expect(colleagues(schedules, schedules[0].assignments[0]).map((x) => [x.name, x.firstDay])).toEqual([['Person B', '2026-12-01']]);
  });

  it('shows the milestones ahead of the own projects only', () => {
    const mine = myPositions(plan([position('1', 'me', '2026-12-08', '2026-12-19'), position('2', 'b', '2026-12-08', '2026-12-19', { projectId: 'p2' })]));
    expect(myMilestones(mine, TODAY).map((m) => [m.name, m.days])).toEqual([['SOI', 24]]);
  });

  it('counts the year: days on site, vacation taken and planned, training', () => {
    expect(countedDays('2026-11-30', '2026-12-13', 5, '2026-01-01', '2026-12-31')).toBe(10);
    expect(countedDays('2026-11-30', '2026-12-13', 6, '2026-12-01', '2026-12-31')).toBe(11);
    const mine = myPositions(plan([
      position('1', 'me', '2026-11-02', '2026-11-13'),
      position('2', 'me', '2026-12-28', '2027-01-08'),
      position('3', 'me', '2026-11-30', '2026-12-04', { kind: 'Vacation', projectId: null, label: '' }),
      position('4', 'me', '2026-10-05', '2026-10-06', { kind: 'Training', projectId: null, label: '' }),
      position('5', 'me', '2026-10-09', '2026-10-10', { kind: 'Office', projectId: null, label: '' }),
    ]));
    expect(myYear(mine, 2026, TODAY)).toEqual({ onSite: 14, vacationTaken: 3, vacationPlanned: 2, training: 2, office: 1, projects: ['VW17'] });
  });
});
