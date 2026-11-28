import { mutate } from 'swr';
import { createContext, ReactElement, useCallback, useEffect, useMemo, useReducer } from 'react';
import { LOGIN, LOGOUT } from 'store/actions';
import accountReducer from 'store/accountReducer';
import Loader from 'ui-component/Loader';
import axios from 'utils/axios';
import { InitialLoginContextProps, JWTContextType } from 'types/auth';
import { clearPasswordRotationRequired, synchronizePasswordRotationState } from 'auth/passwordRotation';
import {
  CSRF_URL,
  LOGIN_URL,
  SESSION_PROFILE_URL,
  UnexpectedAuthResponseError,
  readAccountUser,
  readSessionProfile
} from 'auth/loginResponse';

const initialState: InitialLoginContextProps = { isLoggedIn: false, isInitialized: false, user: null };
const JWTContext = createContext<JWTContextType | null>(null);

async function ensureCsrf(): Promise<void> {
  const { data } = await axios.get<{ csrf?: boolean }>(CSRF_URL);
  if (data?.csrf !== true) throw new UnexpectedAuthResponseError();
}

async function loadSessionProfile() {
  const { data } = await axios.get<unknown>(SESSION_PROFILE_URL);
  return readSessionProfile(data);
}

export function JWTProvider({ children }: { children: ReactElement }) {
  const [state, dispatch] = useReducer(accountReducer, initialState);

  useEffect(() => {
    const init = async () => {
      try {
        await ensureCsrf();
        const user = await loadSessionProfile();
        synchronizePasswordRotationState(user.mustChangePassword === true, false);
        dispatch({ type: LOGIN, payload: { isLoggedIn: true, user } });
      } catch {
        clearPasswordRotationRequired();
        dispatch({ type: LOGOUT });
      }
    };
    void init();
  }, []);

  const login = useCallback(async (email: string, password: string, remember = true) => {
    const { data } = await axios.post<unknown>(LOGIN_URL, { email, password, rememberMe: remember });
    readAccountUser(data);
    const user = await loadSessionProfile();
    await ensureCsrf();
    synchronizePasswordRotationState(user.mustChangePassword === true, false);
    dispatch({ type: LOGIN, payload: { isLoggedIn: true, user } });
  }, []);

  const logout = useCallback(async () => {
    try {
      await ensureCsrf();
      await axios.post('/api/account/logout');
    } catch {
      /* session may already be revoked after password change */
    }
    clearPasswordRotationRequired();
    dispatch({ type: LOGOUT });
    await mutate(key => Array.isArray(key) && String(key[0]).startsWith('emg/'), undefined, { revalidate: false });
  }, []);

  const register = useCallback(async (email: string, password: string, firstName: string, lastName: string) => {
    void email;
    void password;
    void firstName;
    void lastName;
    throw new Error('Public registration is disabled.');
  }, []);

  const refreshUser = useCallback(async () => {
    const user = await loadSessionProfile();
    synchronizePasswordRotationState(user.mustChangePassword === true, false);
    dispatch({ type: LOGIN, payload: { isLoggedIn: true, user } });
  }, []);

  const resetPassword = useCallback(async (email: string) => {
    await axios.post('/api/account/password-reset/request', { email: email.trim() });
  }, []);

  const updateProfile = useCallback(() => undefined, []);

  const value = useMemo<JWTContextType>(
    () => ({
      ...state,
      login,
      logout,
      register,
      resetPassword,
      refreshUser,
      updateProfile
    }),
    [state, login, logout, register, resetPassword, refreshUser, updateProfile]
  );

  if (!state.isInitialized) return <Loader />;
  return <JWTContext value={value}>{children}</JWTContext>;
}

export default JWTContext;
