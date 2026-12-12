import { describe, expect, it } from 'vitest';
import { withMilestone } from '../../lib/api';
import { inLineOrder, milestoneDate, milestoneLines } from './MilestoneFields';

describe('milestone lines', () => {
  const offered = ['SOC', 'SOI', 'SOPP', 'SOP', 'FAC'];

  it('lists the standard milestones first, then the project\'s own ones, each once', () => {
    expect(milestoneLines(offered, [{ name: 'Paint ready', date: null }, { name: 'sop', date: '2027-01-01' }]))
      .toEqual(['SOC', 'SOI', 'SOPP', 'SOP', 'FAC', 'Paint ready']);
  });

  it('keeps the chosen milestones in the order of the lines, whatever order they were ticked in', () => {
    const chosen = [{ name: 'FAC', date: null }, { name: 'Own', date: null }, { name: 'SOC', date: '2027-02-01' }];
    expect(inLineOrder(milestoneLines(offered, chosen), chosen).map((m) => m.name)).toEqual(['SOC', 'FAC', 'Own']);
  });

  it('does not add a milestone twice or an empty one', () => {
    const list = [{ name: 'SOP', date: null }];
    expect(withMilestone(list, ' sop ')).toBe(list);
    expect(withMilestone(list, '  ')).toBe(list);
    expect(withMilestone(list, ' Cold test ')).toEqual([...list, { name: 'Cold test', date: null }]);
  });

  it('shows a date as the calendar day it is, in the reader\'s language', () => {
    expect(milestoneDate('2027-03-01', 'pt-BR')).toBe('01/03/2027');
    expect(milestoneDate('2027-03-01', 'en-US')).toBe('03/01/2027');
  });
});
