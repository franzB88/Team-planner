/** Transport of the Team Planner API client (see index.ts): requests, error codes and uploads. */

export const CLIENT_VERSION = 'web-0.1.0';

/** Headers every call carries; the client header protects the session cookie against cross-site requests. */
function baseHeaders(): Record<string, string> {
  return { Accept: 'application/json', 'X-TP-Client': CLIENT_VERSION };
}

/** Error with the API's error code (see i18n `errors`). */
export class ApiError extends Error {
  constructor(public readonly code: string, public readonly status: number) {
    super(code);
  }
}

/** Maps an HTTP status without a body code to an error code. */
export function codeForStatus(status: number): string {
  if (status === 401) return 'signed_out';
  if (status === 403) return 'forbidden';
  if (status === 413) return 'file_too_large';
  if (status === 429) return 'rate_limited';
  if (status === 503) return 'maintenance';
  return 'unknown';
}

/** A reading request without an answer after this long counts as no connection. */
export const READ_TIMEOUT_MS = 90_000;

/** Called when the session ended (401) on a call other than "who am I": the app goes to the sign-in. */
let onSignedOut: (() => void) | null = null;
export function whenSignedOut(handler: (() => void) | null) {
  onSignedOut = handler;
}

export async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const controller = method === 'GET' ? new AbortController() : null;
  const timer = controller ? setTimeout(() => controller.abort(), READ_TIMEOUT_MS) : undefined;
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      credentials: 'same-origin',
      headers: { ...baseHeaders(), ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : JSON.stringify(body),
      ...(controller ? { signal: controller.signal } : {}),
    });
  } catch {
    clearTimeout(timer);
    throw new ApiError('network', 0);
  }
  try {
    if (!response.ok) {
      if (response.status === 401 && path !== '/api/me') onSignedOut?.();
      let code = codeForStatus(response.status);
      try {
        const data = (await response.json()) as { code?: string };
        if (data.code) code = data.code;
      } catch {
        // no JSON body
      }
      throw new ApiError(code, response.status);
    }
    if (response.status === 204 || response.status === 202) return undefined as T;
    try {
      return (await response.json()) as T;
    } catch (error) {
      if (controller?.signal.aborted) throw new ApiError('network', 0);
      throw error;
    }
  } finally {
    clearTimeout(timer);
  }
}

/** Sends a file as the raw request body, with upload progress (XMLHttpRequest). */
export function upload<T>(path: string, file: Blob, onProgress?: (fraction: number) => void, contentType = 'application/pdf', method = 'POST'): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open(method, path);
    xhr.withCredentials = true;
    for (const [name, value] of Object.entries(baseHeaders())) xhr.setRequestHeader(name, value);
    xhr.setRequestHeader('Content-Type', contentType);
    xhr.upload.onprogress = (e) => { if (e.lengthComputable) onProgress?.(e.loaded / e.total); };
    xhr.onerror = () => reject(new ApiError('network', 0));
    xhr.onload = () => {
      let body: unknown = null;
      try { body = JSON.parse(xhr.responseText); } catch { /* no JSON body */ }
      if (xhr.status >= 200 && xhr.status < 300) resolve(body as T);
      else reject(new ApiError((body as { code?: string } | null)?.code ?? codeForStatus(xhr.status), xhr.status));
    };
    xhr.send(file);
  });
}
