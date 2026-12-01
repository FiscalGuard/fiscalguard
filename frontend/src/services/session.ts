import type { AuthResponse } from '../types/api';

const key = 'fiscalguard.session';

export function getSession(): AuthResponse | null {
  let raw = sessionStorage.getItem(key);
  if (!raw) {
    raw = localStorage.getItem(key);
    if (raw) {
      sessionStorage.setItem(key, raw);
      localStorage.removeItem(key);
    }
  }
  return raw ? JSON.parse(raw) as AuthResponse : null;
}

export function setSession(session: AuthResponse) {
  sessionStorage.setItem(key, JSON.stringify(session));
}

export function clearSession() {
  sessionStorage.removeItem(key);
  localStorage.removeItem(key);
}
