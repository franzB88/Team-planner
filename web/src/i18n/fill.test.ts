import { describe, expect, it } from 'vitest';
import { en } from './en';
import { es } from './es';
import { ptBR } from './pt-BR';
import { fillTexts } from './fill';
import { textsFor } from './index';

describe('fillTexts', () => {
  it('fills the placeholders in texts, lists and what text functions return', () => {
    const texts = {
      title: '{app}',
      side: { own: 'Dürr {code}', hint: 'A {code} department of {app}.' },
      list: ['{app}', 'plain'],
      printed: (when: string) => `{app} · printed on ${when}`,
      count: 3,
    };
    const filled = fillTexts(texts, { app: 'OpTasks Deutschland', code: 'DSDE' });
    expect(filled.title).toBe('OpTasks Deutschland');
    expect(filled.side).toEqual({ own: 'Dürr DSDE', hint: 'A DSDE department of OpTasks Deutschland.' });
    expect(filled.list).toEqual(['OpTasks Deutschland', 'plain']);
    expect(filled.printed('2026-11-17')).toBe('OpTasks Deutschland · printed on 2026-11-17');
    expect(filled.count).toBe(3);
    // Other placeholders, filled in elsewhere, stay.
    expect(fillTexts({ a: 'Hello {name}' }, { app: 'X', code: 'Y' }).a).toBe('Hello {name}');
  });
});

describe('the texts of the app', () => {
  it('name OpTasks where they speak of it, and Team Planner as the app', () => {
    for (const language of ['en', 'pt-BR', 'es'] as const) {
      const t = textsFor(language);
      expect(t.appName).toBe('Team Planner');
      expect(t.fieldPlanner.backToApp).toBe('OpTasks');
    }
  });

  it('have the same keys in every language', () => {
    const keys = (value: unknown, at = ''): string[] => value && typeof value === 'object'
      ? Object.entries(value).flatMap(([k, v]) => keys(v, `${at}.${k}`)) : [at];
    expect(keys(ptBR).sort()).toEqual(keys(en).sort());
    expect(keys(es).sort()).toEqual(keys(en).sort());
  });

  it('never carry the name or the short code of one company in their source', () => {
    // A text that names "OpTasks Brasil" or "DSBR" itself would show them in every other installation.
    const source = (value: unknown): string => typeof value === 'function' ? value.toString()
      : value && typeof value === 'object' ? Object.values(value).map(source).join('\n') : String(value);
    for (const texts of [en, ptBR, es]) {
      const all = source(texts);
      expect(all).not.toMatch(/OpTasks Brasil|DSBR/);
    }
  });
});
