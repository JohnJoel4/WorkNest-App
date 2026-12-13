/** Thin fetch wrapper: JSON in/out, cookie session, CSRF header, RFC 9457 problem details as ApiError. */

export class ApiError extends Error {
  status: number
  code: string
  fieldErrors: Record<string, string[]>

  constructor(status: number, code: string, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message)
    this.status = status
    this.code = code
    this.fieldErrors = fieldErrors
  }
}

const BASE = import.meta.env.VITE_API_BASE_URL ?? ''
let csrfToken: string | null = null

async function loadCsrf(): Promise<string> {
  const res = await fetch(`${BASE}/api/v1/auth/csrf`, { credentials: 'include' })
  csrfToken = ((await res.json()) as { token: string }).token
  return csrfToken
}

/** CSRF tokens are bound to the signed-in identity, so drop the cached one when the session changes. */
export function resetCsrf() {
  csrfToken = null
}

export async function api<T = void>(method: string, path: string, body?: unknown): Promise<T> {
  const unsafe = method !== 'GET'
  const headers: Record<string, string> = {}
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  if (unsafe) headers['X-XSRF-TOKEN'] = csrfToken ?? (await loadCsrf())

  const res = await fetch(`${BASE}/api/v1${path}`, {
    method,
    headers,
    credentials: 'include',
    body: body === undefined ? undefined : JSON.stringify(body),
  })

  if (res.ok) {
    if (path === '/auth/login' || path === '/auth/logout' || path === '/auth/sign-out-everywhere') resetCsrf()
    return (res.status === 204 || res.status === 202 ? undefined : await res.json()) as T
  }

  let problem: { title?: string; code?: string; errors?: Record<string, string[]> } = {}
  try {
    problem = await res.json()
  } catch {
    /* non-JSON error body */
  }
  if (res.status === 400 && problem.code === 'invalid_csrf_token') resetCsrf()
  throw new ApiError(res.status, problem.code ?? 'error', problem.title ?? `Request failed (${res.status})`, problem.errors)
}

export const get = <T,>(path: string) => api<T>('GET', path)
export const post = <T = void,>(path: string, body?: unknown) => api<T>('POST', path, body)
export const patch = <T = void,>(path: string, body: unknown) => api<T>('PATCH', path, body)
export const put = <T = void,>(path: string, body?: unknown) => api<T>('PUT', path, body)
export const del = <T = void,>(path: string) => api<T>('DELETE', path)
