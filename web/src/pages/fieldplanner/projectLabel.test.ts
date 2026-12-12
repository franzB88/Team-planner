import { describe, expect, it } from 'vitest';
import { fitLabel, projectLabels } from './projectLabel';

const vw = { shortCode: 'VW17', name: 'Paint shop', customer: 'Volkswagen', site: 'Taubaté', code: 'BR01-2966117' };
const chars = (text: string) => text.length * 10;

describe('the name of a project where room is short', () => {
  it('drops the rear parts first and switches to the short code once the site would go', () => {
    const labels = projectLabels(vw);
    expect(labels).toEqual(['Volkswagen · Taubaté · Paint shop · BR01-2966117', 'Volkswagen · Taubaté · Paint shop', 'Volkswagen · Taubaté', 'VW17']);
    expect(fitLabel(labels, 500, chars)).toBe('Volkswagen · Taubaté · Paint shop · BR01-2966117');
    expect(fitLabel(labels, 400, chars)).toBe('Volkswagen · Taubaté · Paint shop');
    expect(fitLabel(labels, 250, chars)).toBe('Volkswagen · Taubaté');
    expect(fitLabel(labels, 150, chars)).toBe('VW17');
    expect(fitLabel(labels, 10, chars)).toBe('VW17');
  });

  it('keeps the name as the last part of a project without a site', () => {
    expect(projectLabels({ ...vw, site: null })).toEqual(['Volkswagen · Paint shop · BR01-2966117', 'Volkswagen · Paint shop', 'VW17']);
    expect(projectLabels({ ...vw, site: '', customer: null })).toEqual(['Paint shop · BR01-2966117', 'Paint shop', 'VW17']);
  });
});
