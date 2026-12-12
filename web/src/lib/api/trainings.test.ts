import { describe, expect, it } from 'vitest';
import { plannerAdminPartPath, plannerAdminPlace } from './fieldplanner';
import { trainingIsTask } from './trainings';

describe('mandatory trainings', () => {
  it('are a task while the validity is missing, from two months before the expiry and after it', () => {
    expect(trainingIsTask({ state: 'Missing' })).toBe(true);
    expect(trainingIsTask({ state: 'DueSoon' })).toBe(true);
    expect(trainingIsTask({ state: 'Expired' })).toBe(true);
    expect(trainingIsTask({ state: 'Valid' })).toBe(false);
  });

  it('are listed under Admin > Master admin > Trainings', () => {
    expect(plannerAdminPartPath('master', 'trainings')).toBe('/fieldplanner/setup/master/trainings');
    expect(plannerAdminPlace('/fieldplanner/setup/master/trainings')).toEqual({ area: 'master', part: 'trainings' });
    expect(plannerAdminPlace('/fieldplanner/setup/department/trainings')).toBeNull();
  });
});
