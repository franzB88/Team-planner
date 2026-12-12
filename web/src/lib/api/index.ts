/**
 * Client of the Team Planner API. The person comes from the sign-in with Microsoft Entra ID and
 * is the OpTasks account with the same email (docs/decisions/0001-separate-app.md).
 */
import { request } from './http';

export * from './projects';
export * from './fieldplanner';
export * from './trainings';
export * from './instruments';
export { ApiError, CLIENT_VERSION, codeForStatus, whenSignedOut } from './http';

/** The signed-in person: their OpTasks account. */
export interface Me {
  id: string;
  displayName: string;
  email: string;
  isMasterAdmin: boolean;
  isInternal: boolean;
}

/** Which ways of signing in the installation offers. */
export interface SignInOptions {
  entra: boolean;
  devSignIn: boolean;
}

export const api = {
  me: () => request<Me>('GET', '/api/me'),
  signInOptions: () => request<SignInOptions>('GET', '/api/auth/options'),
  devSignIn: (email: string) => request<void>('POST', '/api/auth/dev-signin', { email }),
  signOut: () => request<void>('POST', '/api/auth/signout'),
};

/** The address that starts the sign-in with Microsoft and comes back to `returnUrl`. */
export const signInUrl = (returnUrl: string) => `/auth/signin?returnUrl=${encodeURIComponent(returnUrl)}`;
