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

function contextHeaders(): Headers {
  const headers = new Headers();
  if (activeContextHeaders.organizationId) {
    headers.set('X-Organization-Id', String(activeContextHeaders.organizationId));
  }
  if (activeContextHeaders.unitId) {
    headers.set('X-Unit-Id', String(activeContextHeaders.unitId));
  }
  return headers;
}

async function toApiError(response: Response): Promise<ApiError> {
  let message = `Request failed (${response.status})`;
  try {
    const problem = (await response.json()) as ProblemDetails;
    message = problem.detail || problem.title || message;
  } catch {
    // ignore non-json body
  }
  return new ApiError(message, response.status);
}

// Downloads a protected file (Excel/PDF/SVG) with the session cookie and saves it.
export async function apiDownload(path: string, fallbackFilename: string): Promise<void> {
  const response = await fetch(path, { credentials: 'include', headers: contextHeaders() });
  if (!response.ok) {
    throw await toApiError(response);
  }

  const disposition = response.headers.get('Content-Disposition') ?? '';
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition);
  const filename = match?.[1] ?? fallbackFilename;

  const blob = await response.blob();
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}

// Uploads an Excel file for import endpoints.
export async function apiUpload<T>(path: string, file: File): Promise<T> {
  const form = new FormData();
  form.append('file', file);

  const response = await fetch(path, {
    method: 'POST',
    credentials: 'include',
    headers: contextHeaders(),
    body: form,
  });

  if (!response.ok) {
    throw await toApiError(response);
  }

  return (await response.json()) as T;
}
