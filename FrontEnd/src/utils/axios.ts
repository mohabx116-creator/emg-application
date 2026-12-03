import { mutate } from 'swr';
/**
 * axios setup to use mock service
 */

import axios, { AxiosRequestConfig } from 'axios';
import { installAuthInterceptors } from 'auth/axiosAuthInterceptors';

// EMG is same-origin in production. In development Vite proxies /api, so the
// same relative base works in both environments and preserves auth cookies.
const axiosServices = axios.create({ baseURL: '/', withCredentials: true, timeout: 10000 });

// ==============================|| AXIOS - FOR MOCK SERVICES ||============================== //

installAuthInterceptors(axiosServices);

// Refresh cached projections only after a successful business write.
axiosServices.interceptors.response.use(response => {
  const { method, url = '' } = response.config;
  if (['post', 'put', 'patch', 'delete'].includes(method ?? '') &&
      /^\/api\/(projects|site-movements|operations|excavation|concrete|steel|finishing|advances|suppliers|contractors|attendance|transactions|workflow|imports|attachments)(\/|$)/.test(url)) {
    void mutate(key => Array.isArray(key) && String(key[0]).startsWith('emg/'), undefined, { revalidate: true }).catch(() => undefined);
  }
  return response;
});

export default axiosServices;

export async function fetcher(args: string | [string, AxiosRequestConfig]) {
  const [url, config] = Array.isArray(args) ? args : [args];

  const res = await axiosServices.get(url, { ...config });

  return res.data;
}
