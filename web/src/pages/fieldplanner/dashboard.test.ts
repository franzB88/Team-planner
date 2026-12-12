import { describe, expect, it } from 'vitest';
import type { PlannedAssignment, Schedule } from '../../lib/api';
import { dayNumbers, dayPeople, endingSoon, movements, nextMilestones, toClear } from './dashboard';

const position = (id: string, personId: string | null, firstDay: string, lastDay: string, more: Partial<PlannedAssignment> = {}): PlannedAssignment => ({
  id, personId, kind: 'Work', projectId: 'p1', wbsElementId: null, costCenterId: null, label: 'VW17', function: 'COM', field: '', trades: [], code: 'COM',
  firstDay, lastDay, daysPerWeek: 5, note: '', own: true, department: null, overbooked: false, mine: false, changed: false, travelMissing: false, stays: null, ...more,
});
const plan = (assignments: PlannedAssignment[]): Schedule[] => [{
  departmentId: 'd', people: ['a', 'b', 'c'].map((x) => ({ personId: x, memberId: `m-${x}`, name: `Person ${x.toUpperCase()}`, company: null, internal: true, function: '', field: '', trades: [], code: '', roleLabel: '', self: false })),
  projects: [{ id: 'p1', code: '01-1', shortCode: 'VW17', name: 'Paint shop', customer: 'VW', milestones: [{ name: 'SOP', date: '2027-04-02' }, { name: 'SOI', date: '2026-12-27' }, { name: 'SOC', date: '2026-11-01' }, { name: 'FAC', date: null }], colour: 0, inUse: true }],
  assignments,
} as unknown as Schedule];

// 2026-12-03 is a Thursday.
const TODAY = '2026-12-03';

describe('the dashboard of a lead', () => {
  it('counts who is on site, who is absent and the open positions', () => {
    const n = dayNumbers(plan([
      position('1', 'a', '2026-12-01', '2026-12-20'),
      position('2', 'b', '2026-12-01', '2026-12-20', { stays: [{ firstDay: '2026-12-07', lastDay: '2026-12-11' }] }),
      position('3', 'c', '2026-12-03', '2026-12-04', { kind: 'Vacation', projectId: null }),
      position('4', null, '2026-12-10', '2026-12-20'),
      position('5', 'a', '2026-12-01', '2026-12-20', { own: false }),
    ]), TODAY);
    expect(n).toEqual({ onSite: 1, projects: 1, vacation: 1, training: 0, openPositions: 1 });
  });

  it('names who is on site and who is absent, and finds the first open position', () => {
    const who = dayPeople(plan([
      position('1', 'b', '2026-12-01', '2026-12-20'),
      position('2', 'a', '2026-12-01', '2026-12-20'),
      position('3', 'c', '2026-12-03', '2026-12-04', { kind: 'Vacation', projectId: null }),
      position('4', null, '2026-12-15', '2026-12-20'),
      position('5', null, '2026-12-10', '2026-12-20'),
      position('6', null, '2026-11-01', '2026-11-20'),
    ]), TODAY);
    expect(who.onSite).toEqual([{ name: 'Person A', where: 'Paint shop' }, { name: 'Person B', where: 'Paint shop' }]);
    expect(who.absent).toEqual([{ name: 'Person C', kind: 'Vacation' }]);
    expect(who.firstOpen).toBe('5');
  });

  it('lists arrivals and returns by day and project, from the stays where there are some', () => {
    const list = movements(plan([
      position('1', 'a', '2026-12-07', '2027-01-31', { travelMissing: true }),
      position('2', 'b', '2026-12-01', '2027-01-31', { stays: [{ firstDay: '2026-12-07', lastDay: '2026-12-11' }] }),
      position('3', 'c', '2026-11-01', '2026-12-20'),
    ]), TODAY);
    expect(list.map((m) => [m.day, m.arrives, m.names, m.travelMissing])).toEqual([
      ['2026-12-07', true, ['Person A', 'Person B'], true],
      ['2026-12-11', false, ['Person B'], false],
    ]);
  });

  it('names the milestones ahead, the nearest first', () => {
    expect(nextMilestones(plan([]), TODAY).map((m) => [m.name, m.days])).toEqual([['SOI', 24], ['SOP', 120]]);
  });

  it('shows work that ends soon unless the person carries on in the project', () => {
    const list = endingSoon(plan([
      position('1', 'a', '2026-11-01', '2026-12-11'),
      position('2', 'a', '2026-12-14', '2027-01-31'),
      position('3', 'b', '2026-11-01', '2026-12-13'),
    ]), TODAY);
    expect(list.map((x) => x.name)).toEqual(['Person B']);
  });

  it('counts what is to clear up', () => {
    expect(toClear(plan([
      position('1', 'a', '2026-12-01', '2026-12-20', { overbooked: true }),
      position('2', 'a', '2026-12-10', '2026-12-20', { overbooked: true, travelMissing: true }),
      position('3', 'b', '2026-12-10', '2026-12-20', { changed: true }),
      position('4', 'c', '2026-11-01', '2026-11-20', { travelMissing: true }),
    ]), TODAY)).toEqual({ twice: 1, travelMissing: 1, moved: 1 });
  });
});
