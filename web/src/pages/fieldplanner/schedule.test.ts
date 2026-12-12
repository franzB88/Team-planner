import { describe, expect, it } from 'vitest';
import { addDays, dayNumber, dragged, isoDay, lanes, madeRange, mondayOf, ticks, travelDue } from './schedule';

describe('schedule days', () => {
  it('counts days without a time zone', () => {
    expect(isoDay(dayNumber('2027-03-28'))).toBe('2027-03-28');
    expect(addDays('2027-02-27', 2)).toBe('2027-03-01');
    expect(dayNumber('2027-03-29') - dayNumber('2027-03-27')).toBe(2); // across the change to summer time
  });

  it('finds the Monday of a week', () => {
    expect(mondayOf('2027-03-01')).toBe('2027-03-01');
    expect(mondayOf('2027-03-04')).toBe('2027-03-01');
    expect(mondayOf('2027-03-07')).toBe('2027-03-01');
    expect(mondayOf('2027-03-08')).toBe('2027-03-08');
  });
});

describe('planning by dragging', () => {
  it('takes the days in either direction', () => {
    expect(madeRange('2027-03-04', '2027-03-02', false)).toEqual({ firstDay: '2027-03-02', lastDay: '2027-03-04' });
    expect(madeRange('2027-03-02', '2027-03-02', false)).toEqual({ firstDay: '2027-03-02', lastDay: '2027-03-02' });
  });

  it('snaps to whole weeks where a day is too narrow to hit', () => {
    expect(madeRange('2027-03-04', '2027-03-04', true)).toEqual({ firstDay: '2027-03-01', lastDay: '2027-03-07' });
    expect(madeRange('2027-03-10', '2027-03-04', true)).toEqual({ firstDay: '2027-03-01', lastDay: '2027-03-14' });
  });
});

describe('lanes', () => {
  it('puts overlapping bars below each other and reuses a lane that is free again', () => {
    const { lane, count } = lanes([
      { id: 'a', firstDay: '2027-03-01', lastDay: '2027-03-12' },
      { id: 'b', firstDay: '2027-03-12', lastDay: '2027-03-19' },
      { id: 'c', firstDay: '2027-03-15', lastDay: '2027-03-16' },
    ]);
    expect([lane.get('a'), lane.get('b'), lane.get('c')]).toEqual([0, 1, 0]);
    expect(count).toBe(2);
  });

  it('needs one lane for an empty line', () => {
    expect(lanes([]).count).toBe(1);
  });
});

describe('dragged', () => {
  const bar = { id: 'a', firstDay: '2027-03-01', lastDay: '2027-03-05' };
  it('moves both days', () => expect(dragged(bar, 'move', 7)).toEqual({ firstDay: '2027-03-08', lastDay: '2027-03-12' }));
  it('stretches the end', () => expect(dragged(bar, 'end', 3)).toEqual({ firstDay: '2027-03-01', lastDay: '2027-03-08' }));
  it('never turns a bar inside out', () => {
    expect(dragged(bar, 'start', 10)).toEqual({ firstDay: '2027-03-05', lastDay: '2027-03-05' });
    expect(dragged(bar, 'end', -10)).toEqual({ firstDay: '2027-03-01', lastDay: '2027-03-01' });
  });
});

describe('ticks', () => {
  it('gives round steps that reach the maximum', () => {
    expect(ticks(21)).toEqual([0, 5, 10, 15, 20, 25]);
    expect(ticks(175)).toEqual([0, 50, 100, 150, 200]);
    expect(ticks(3)).toEqual([0, 1, 2, 3]);
  });
});

describe('the plan running along at its edge', () => {
  it('stands still in the middle and runs faster the nearer the edge', async () => {
    const { edgeSpeed, EDGE_ZONE } = await import('./schedule');
    expect(edgeSpeed(500, 200, 1000)).toBe(0);
    expect(edgeSpeed(1000 - EDGE_ZONE, 200, 1000)).toBe(0);
    expect(edgeSpeed(990, 200, 1000)).toBeGreaterThan(edgeSpeed(960, 200, 1000));
    expect(edgeSpeed(960, 200, 1000)).toBeGreaterThan(0);
    expect(edgeSpeed(1400, 200, 1000)).toBe(24);
    expect(edgeSpeed(210, 200, 1000)).toBeLessThan(0);
    expect(edgeSpeed(0, 200, 1000)).toBe(-24);
  });

  it('runs along only once the pointer is pulled towards the edge it was pressed near', async () => {
    const { edgeRun, edgeSpeed } = await import('./schedule');
    // Pressed next to the names (today, when the plan opens) and pulled to the right: the plan stays.
    expect(edgeRun(223, 200, 1000, 210)).toBe(0);
    expect(edgeRun(210, 200, 1000, 210)).toBe(0);
    // Pulled further to the left from there: it runs.
    expect(edgeRun(201, 200, 1000, 210)).toBe(edgeSpeed(201, 200, 1000));
    // Pressed in the middle and pulled to an edge: as before.
    expect(edgeRun(990, 200, 1000, 500)).toBe(edgeSpeed(990, 200, 1000));
    expect(edgeRun(210, 200, 1000, 500)).toBe(edgeSpeed(210, 200, 1000));
    // Pressed near the right edge and pulled back to the left: the plan stays.
    expect(edgeRun(970, 200, 1000, 990)).toBe(0);
  });
});

describe('travelDue', () => {
  const a = (firstDay: string, lastDay: string, travelMissing: boolean | null = true) => ({ firstDay, lastDay, travelMissing });
  it('marks missing travel data only for running assignments and those starting within four weeks', () => {
    expect(travelDue(a('2026-12-01', '2026-12-20'), '2026-12-07')).toBe(true);
    expect(travelDue(a('2027-01-04', '2027-01-20'), '2026-12-07')).toBe(true);
    expect(travelDue(a('2027-01-05', '2027-01-20'), '2026-12-07')).toBe(false);
    expect(travelDue(a('2026-11-01', '2026-12-06'), '2026-12-07')).toBe(false);
    expect(travelDue(a('2026-12-01', '2026-12-20', false), '2026-12-07')).toBe(false);
    expect(travelDue(a('2026-12-01', '2026-12-20', null), '2026-12-07')).toBe(false);
  });
});
