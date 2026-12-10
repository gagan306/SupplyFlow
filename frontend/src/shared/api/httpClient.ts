export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
}

export class ApiError extends Error {
  status: number;
  constructor(message: string, status: number) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
  }
}

let activeContextHeaders: { organizationId?: number | null; unitId?: number | null } = {};

export function setActiveContextHeaders(orgId?: number | null, unitId?: number | null) {
  activeContextHeaders = { organizationId: orgId, unitId };
}

export async function apiRequest<T>(path: string, init?: RequestInit): Promise<T> {
  const headers = new Headers(init?.headers);
  if (!headers.has('Content-Type') && init?.body) {
    headers.set('Content-Type', 'application/json');
  }
  if (activeContextHeaders.organizationId) {
    headers.set('X-Organization-Id', String(activeContextHeaders.organizationId));
  }
  if (activeContextHeaders.unitId) {
    headers.set('X-Unit-Id', String(activeContextHeaders.unitId));
  }

  const response = await fetch(path, {
    ...init,
    credentials: 'include',
    headers,
  });

  if (!response.ok) {
    let message = `Request failed (${response.status})`;
    try {
      const problem = (await response.json()) as ProblemDetails;
      message = problem.detail || problem.title || message;
    } catch {
      // ignore non-json body
    }
    throw new ApiError(message, response.status);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}
