import { describe, expect, it } from 'vitest';
import { calibrationLeft, instrumentKey, inventories, isLent, type Instrument } from './instruments';

const base: Instrument = {
  id: '1', number: 'CTS - 0001', name: 'Testo 400', area: 'CTS', model: '', manufacturer: '', purpose: '', accuracy: '', range: '', responsible: '',
  calibrationKind: 'Traceable', calibrationLab: '', certificateNumber: '', intervalMonths: 12, lastCalibrated: null, validUntil: null, calibration: 'Valid', days: 182,
  status: 'Ok', holderPersonId: null, holder: '', takenOn: null, storage: 'CTSE 2', location: 'CTSE 2', sentOn: null, expectedBack: null, order: '', invoice: '', note: '', sourceId: 10,
};

describe('instruments', () => {
  it('compares numbers like the server: letters and digits, upper case', () => {
    expect(instrumentKey(' cts - 0004 ')).toBe('CTS0004');
    expect(instrumentKey('cts 0004')).toBe(instrumentKey('CTS - 0004'));
    expect(instrumentKey('SGI 001')).toBe(instrumentKey('sgi001'));
  });

  it('shows the calibration left as a share of the interval', () => {
    expect(calibrationLeft(base)).toBeCloseTo(0.5, 1);
    expect(calibrationLeft({ ...base, days: -3, calibration: 'Expired' })).toBe(0);
    expect(calibrationLeft({ ...base, calibration: 'NotRequired' })).toBeNull();
  });

  it('puts the own inventory first, also when empty, then everybody who has instruments', () => {
    const list = [
      { ...base, id: 'a', holderPersonId: 'p2', holder: 'Bruno' },
      { ...base, id: 'b', holderPersonId: null, holder: 'Ana (not planned)' },
      { ...base, id: 'c', holderPersonId: 'p2', holder: 'Bruno' },
      { ...base, id: 'd' },
      { ...base, id: 'e', status: 'AtCalibration' as const, holder: '' },
    ];
    const result = inventories(list, 'me', 'My inventory');
    expect(result.map((i) => [i.name, i.instruments.length])).toEqual([['My inventory', 0], ['Ana (not planned)', 1], ['Bruno', 2]]);
    expect(isLent(list[3]!)).toBe(false);
  });
});
