import { describe, expect, it } from 'vitest';
import { moved, orderedTiles, type Tile } from './personalView';

describe('personal view', () => {
  it('moves an entry to the place of another, forwards and backwards', () => {
    expect(moved(['a', 'b', 'c', 'd'], 'a', 'c')).toEqual(['b', 'c', 'a', 'd']);
    expect(moved(['a', 'b', 'c', 'd'], 'd', 'b')).toEqual(['a', 'd', 'b', 'c']);
    expect(moved(['a', 'b'], 'a', 'a')).toEqual(['a', 'b']);
    expect(moved(['a', 'b'], 'x', 'a')).toEqual(['a', 'b']);
  });

  it('puts the tiles in the order of the person and the rest in the standard order', () => {
    const available: Tile[] = ['updates', 'schedule', 'tasks', 'calendar'];
    expect(orderedTiles(available, {})).toEqual(available);
    expect(orderedTiles(available, { tiles: ['tasks', 'updates'] })).toEqual(['tasks', 'updates', 'schedule', 'calendar']);
  });

  it('ignores tiles the person does not have', () => {
    // A former lead keeps "utilisation" in the stored order; it is simply not shown.
    expect(orderedTiles(['updates', 'schedule'], { tiles: ['utilisation', 'schedule', 'nonsense'] })).toEqual(['schedule', 'updates']);
  });
});
