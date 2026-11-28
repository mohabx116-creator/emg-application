import { AxiosError, AxiosHeaders } from 'axios';
import type { AxiosInstance, InternalAxiosRequestConfig } from 'axios';
import { CSRF_URL, LOGIN_URL, SESSION_PROFILE_URL } from './loginResponse.ts';

import {
  isAnonymousAuthRequest,
  isPasswordRotationError,
  markPasswordRotationRequired,
  PASSWORD_ROTATION_PATH
} from './passwordRotation.ts';
function readCookie(name: string): string | null {
  const match = document.cookie.split('; ').find((item) => item.startsWith(`${name}=`));
  return match ? decodeURIComponent(match.slice(name.length + 1)) : null;
}

export function removeAuthorizationHeader(config: InternalAxiosRequestConfig): void {
  const headers = config.headers;
  if (!headers) return;

  if (headers instanceof AxiosHeaders) {
    headers.delete('Authorization');
    headers.delete('authorization');
    return;
  }

  const plainHeaders = headers as Record<string, unknown>;
  delete plainHeaders.Authorization;
  delete plainHeaders.authorization;
}

export function buildPasswordRotationUrl(baseName = ''): string {
  const normalizedBaseName = baseName && baseName !== '/' ? `/${baseName.replace(/^\/+|\/+$/g, '')}` : '';
  return `${normalizedBaseName}${PASSWORD_ROTATION_PATH}`;
}

export function installAuthInterceptors(axiosServices: AxiosInstance): void {
  axiosServices.interceptors.request.use(
    async (config) => {
      // Auth V2 uses the HttpOnly session cookie. Remove inherited bearer
      // defaults for every request, especially anonymous endpoints.
      removeAuthorizationHeader(config);
      if (isAnonymousAuthRequest(config.url)) return config;

      const method = (config.method || 'get').toLowerCase();
      if (method !== 'get' && method !== 'head' && method !== 'options') {
        const csrf = readCookie('emg_csrf');
        if (csrf) config.headers['X-CSRF-TOKEN'] = csrf;
      }
      return config;
    },
    (error) => Promise.reject(error)
  );

  axiosServices.interceptors.response.use(
    (response) => response,
    (error: AxiosError) => {
      if (isPasswordRotationError(error)) {
        markPasswordRotationRequired();
        if (!window.location.pathname.includes(PASSWORD_ROTATION_PATH)) {
          window.location.replace(buildPasswordRotationUrl(import.meta.env?.VITE_APP_BASE_NAME));
        }
      }
      const currentPath = window.location.pathname;
      const guestPaths = ['/', '/pages/landing', '/login', '/forgot-password', '/reset-password', '/check-mail', '/code-verification'];
      if (error.response?.status === 401 && !guestPaths.includes(currentPath.replace(/\/$/, '') || '/') && !isAnonymousAuthRequest(error.config?.url)) {
        window.location.pathname = '/login';
      }
      const path = error.config?.url?.split('?')[0];
      if (path === LOGIN_URL || path === SESSION_PROFILE_URL || path === CSRF_URL) {
        return Promise.reject(error);
      }
      const body = error.response?.data as { message?: unknown; title?: unknown; errors?: Record<string, unknown>; checks?: unknown[] } | undefined;
      if (body && typeof body === 'object') {
        const details = Object.values(body.errors ?? {}).flat().concat(body.checks ?? []);
        const messages = [body.message ?? body.title, ...details].filter((item): item is string => typeof item === 'string' && !!item);
        if (messages.length) error.message = messages.join(' · ');
      }
      return Promise.reject(error);
    }
  );
}
