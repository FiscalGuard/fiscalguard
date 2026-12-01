import { clearSession, getSession, setSession } from './session';
import type { AuthResponse } from '../types/api';

const baseUrl = import.meta.env.VITE_API_URL ?? (import.meta.env.PROD ? '' : 'https://localhost:7296');
let refreshPromise: Promise<string | null> | null = null;

async function refreshAccessToken(): Promise<string | null> {
  const current = getSession();
  if (!current?.refreshToken) return null;
  if (!refreshPromise) {
    refreshPromise = fetch(`${baseUrl}/api/auth/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken: current.refreshToken })
    }).then(async (response) => {
      if (!response.ok) {
        clearSession();
        return null;
      }
      const updated = await response.json() as AuthResponse;
      setSession(updated);
      return updated.accessToken;
    }).catch(() => {
      clearSession();
      return null;
    }).finally(() => {
      refreshPromise = null;
    });
  }
  return refreshPromise;
}

function isAuthEndpoint(path: string) {
  return path.startsWith('/api/auth/');
}

export async function api<T>(path: string, options: RequestInit = {}): Promise<T> {
  const isFormData = options.body instanceof FormData;
  const execute = (token?: string) => fetch(`${baseUrl}${path}`, {
    ...options,
    headers: {
      ...(isFormData ? {} : { 'Content-Type': 'application/json' }),
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...options.headers
    }
  });
  let response = await execute(getSession()?.accessToken);
  if (response.status === 401 && !isAuthEndpoint(path)) {
    const refreshedToken = await refreshAccessToken();
    if (refreshedToken) response = await execute(refreshedToken);
  }

  if (!response.ok) {
    const problem = await response.json().catch(() => ({ title: 'Erro na requisicao' }));
    throw new Error(problem.title ?? 'Erro na requisicao');
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return response.json() as Promise<T>;
}

export async function downloadApiFile(path: string, fileName: string): Promise<void> {
  const execute = (token?: string) => fetch(`${baseUrl}${path}`, {
    headers: token ? { Authorization: `Bearer ${token}` } : {}
  });
  let response = await execute(getSession()?.accessToken);
  if (response.status === 401) {
    const refreshedToken = await refreshAccessToken();
    if (refreshedToken) response = await execute(refreshedToken);
  }

  if (!response.ok) {
    const problem = await response.json().catch(() => ({ title: 'Não foi possível gerar o arquivo.' }));
    throw new Error(problem.title ?? 'Não foi possível gerar o arquivo.');
  }

  const blob = await response.blob();
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = fileName;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  URL.revokeObjectURL(url);
}
