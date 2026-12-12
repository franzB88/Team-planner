import { describe, expect, it } from 'vitest';
import { projectCodeParts, splitProjectCode } from './fieldplanner';

describe('projectCodeParts', () => {
  it('opens a new number with the default company letters', () => {
    expect(projectCodeParts('')).toEqual({ company: 'BR', number: '' });
  });
  it('gives a number without letters the default ones', () => {
    expect(projectCodeParts('02-2966479')).toEqual({ company: 'BR', number: '02-2966479' });
  });
  it('keeps the letters a number has', () => {
    expect(projectCodeParts('DE01-2966117')).toEqual({ company: 'DE', number: '01-2966117' });
    expect(splitProjectCode('02-2966479').company).toBe('');
  });
});
