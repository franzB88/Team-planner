/**
 * Mandatory trainings of Team Planner (docs/field-planner.md, "Mandatory trainings"; Franz,
 * 2026-12-07): the master admin keeps the list (NR-10, NR-35 ...), the leads give trainings to the
 * people of their team, and each person enters until when their certificate is valid.
 */
import { request } from './http';

export type TrainingState = 'Missing' | 'Valid' | 'DueSoon' | 'Expired';

export interface TrainingType {
  id: string;
  name: string;
  description: string;
  /** How many people must hold it. */
  assigned: number;
}

export interface Training {
  id: string;
  trainingTypeId: string;
  name: string;
  description: string;
  validUntil: string | null;
  state: TrainingState;
  /** Days from today to the last valid day; negative once expired, null while missing. */
  days: number | null;
}

export interface TeamTrainingPerson {
  personId: string;
  name: string;
  company: string | null;
  hasAccount: boolean;
  trainings: Training[];
}

export interface TeamTrainings {
  departmentId: string;
  types: TrainingType[];
  people: TeamTrainingPerson[];
  canAssign: boolean;
}

export const FIELD_PLANNER_TRAININGS_PATH = '/fieldplanner/trainings';

/** A training is a task of the person from two months before its expiry, and while nobody entered its validity. */
export const trainingIsTask = (t: Pick<Training, 'state'>) => t.state !== 'Valid';

export const trainings = {
  types: () => request<TrainingType[]>('GET', '/api/fieldplanner/training-types'),
  putType: (id: string | null, input: { name: string; description: string }) =>
    request<TrainingType>(id ? 'PUT' : 'POST', `/api/fieldplanner/training-types${id ? `/${id}` : ''}`, input),
  removeType: (id: string) => request<void>('DELETE', `/api/fieldplanner/training-types/${id}`),
  mine: () => request<{ trainings: Training[] }>('GET', '/api/fieldplanner/trainings/mine').then((r) => r.trainings),
  setValidUntil: (id: string, validUntil: string | null) => request<{ id: string }>('PUT', `/api/fieldplanner/trainings/${id}/valid-until`, { validUntil }),
  team: (departmentId: string) => request<TeamTrainings>('GET', `/api/fieldplanner/departments/${departmentId}/trainings`),
  setForPerson: (departmentId: string, personId: string, trainingTypeIds: string[]) =>
    request<{ id: string }>('PUT', `/api/fieldplanner/departments/${departmentId}/people/${personId}/trainings`, { trainingTypeIds }),
};
