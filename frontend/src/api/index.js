import axios from 'axios';

let statusCache = null;
let statusFetchedAt = 0;

function cookie(name) {
  const found = document.cookie.match(new RegExp(`(?:^|; )${name}=([^;]*)`));
  return found ? decodeURIComponent(found[1]) : '';
}

const http = axios.create({
  baseURL: '/api',
  timeout: 30000,
  withCredentials: true
});

http.interceptors.request.use((config) => {
  const token = localStorage.getItem('doc_token');
  if (token) config.headers.Authorization = `Bearer ${token}`;
  if (!['get', 'head', 'options'].includes((config.method || 'get').toLowerCase())) {
    config.headers['X-CSRF-Token'] = cookie('doc_csrf');
  }
  return config;
});

http.interceptors.response.use(
  (response) => response,
  (error) => {
    const status = error.response?.status;
    const url = error.config?.url || '';
    if (status === 401 && !url.includes('/auth/login')) {
      window.dispatchEvent(new CustomEvent('auth:unauthorized'));
    }
    return Promise.reject(error);
  }
);

export async function getSystemStatus(force = false) {
  const now = Date.now();
  if (!force && statusCache && now - statusFetchedAt < 5000) return statusCache;
  const { data } = await http.get('/system/status');
  statusCache = data;
  statusFetchedAt = now;
  return data;
}

export const api = {
  http,
  getSystemStatus,
  init: (username, password) => http.post('/system/init', { username, password }),
  login: (username, password) => http.post('/auth/login', { username, password }),
  logout: () => http.post('/auth/logout'),
  listUsers: () => http.get('/admin/users'),
  createUser: (payload) => http.post('/admin/users', payload),
  setUserStatus: (id, status) => http.put(`/admin/users/${id}/status`, { status }),
  resetPassword: (id, password) => http.put(`/admin/users/${id}/password`, { password }),
  deleteUser: (id) => http.delete(`/admin/users/${id}`),
  getTree: () => http.get('/tree'),
  createNode: (payload) => http.post('/nodes', payload),
  patchNode: (id, payload) => http.patch(`/nodes/${id}`, payload),
  deleteNode: (id, recursive = false) => http.delete(`/nodes/${id}`, { params: { recursive } }),
  getDoc: (id) => http.get(`/docs/${id}`),
  saveDoc: (id, content, expectedDocVersion) =>
    http.put(`/docs/${id}`, { content, expectedDocVersion }),
  uploadImage: (file) => {
    const form = new FormData();
    form.append('file', file);
    return http.post('/assets/upload', form, { headers: { 'Content-Type': 'multipart/form-data' } });
  }
};

export function messageOf(error, fallback = '操作失败') {
  return error.response?.data?.message || error.message || fallback;
}
