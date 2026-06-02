// Typed API client — wraps fetch with auth headers and base path.
// All functions throw on non-2xx so callers can catch in one place.

// In production with a separate API server, set VITE_API_BASE_URL=https://api.example.com
// When the .NET app serves the React build as static files, leave it empty (same-origin).
const BASE = (import.meta.env.VITE_API_BASE_URL ?? '') + '/api'

function getToken(): string | null {
  return localStorage.getItem('accessToken')
}

async function request<T>(
  method: string,
  path: string,
  body?: unknown,
): Promise<T> {
  const token = getToken()
  const res = await fetch(`${BASE}${path}`, {
    method,
    headers: {
      'Content-Type': 'application/json',
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  })

  if (res.status === 204) return undefined as T

  const data = await res.json().catch(() => ({}))
  if (!res.ok) {
    // Handle both our { error } format and ASP.NET Core ProblemDetails { title, detail }
    const message = data?.error ?? data?.title ?? data?.detail ?? `HTTP ${res.status}`
    throw new ApiError(res.status, message, data)
  }
  return data as T
}

export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
    public data?: unknown,
  ) {
    super(message)
  }
}

export const get = <T>(path: string) => request<T>('GET', path)
export const post = <T>(path: string, body?: unknown) => request<T>('POST', path, body)
export const put = <T>(path: string, body: unknown) => request<T>('PUT', path, body)
export const del = (path: string) => request<void>('DELETE', path)
