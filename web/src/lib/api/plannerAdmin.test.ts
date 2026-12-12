import { describe, expect, it } from 'vitest';
import { completeAccess, plannerAdminAreas, plannerAdminPartPath, plannerAdminPlace } from './fieldplanner';

describe('the addresses of "Admin" in Team Planner', () => {
  it('reads area and list from an address', () => {
    expect(plannerAdminPlace('/fieldplanner/setup/department/cost-centers')).toEqual({ area: 'department', part: 'costCenters' });
    expect(plannerAdminPlace(plannerAdminPartPath('master', 'wbs'))).toEqual({ area: 'master', part: 'wbs' });
    expect(plannerAdminPlace('/fieldplanner/setup/master')).toEqual({ area: 'master' });
  });

  it('knows no list of the other area and no other address', () => {
    expect(plannerAdminPlace('/fieldplanner/setup/department/wbs')).toBeNull();
    expect(plannerAdminPlace('/fieldplanner/setup')).toBeNull();
    expect(plannerAdminPlace('/fieldplanner/setup/else/tasks')).toBeNull();
    expect(plannerAdminPlace('/fieldplanner/setup/master/wbs/more')).toBeNull();
  });

  it('gives the master area to master admins only', () => {
    const department = { id: 'd', name: 'D' };
    expect(plannerAdminAreas({ leadOf: [department], adminOf: [], activate: false })).toEqual(['department']);
    expect(plannerAdminAreas({ leadOf: [], adminOf: [department], activate: false })).toEqual(['department']);
    expect(plannerAdminAreas({ leadOf: [], adminOf: [], activate: true })).toEqual(['department', 'master']);
    expect(plannerAdminAreas({ leadOf: [], adminOf: [], activate: false })).toEqual([]);
  });

  it('reads an answer without lists as empty lists (the white page of 2026-12-04)', () => {
    const access = completeAccess({ enabled: true, open: false, activate: false, leadOf: [], memberOf: [], utilisation: false, adminOf: null as never });
    expect(access.adminOf).toEqual([]);
    expect(plannerAdminAreas(access)).toEqual([]);
    expect(completeAccess(null).leadOf).toEqual([]);
  });
});
