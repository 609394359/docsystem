import axios from 'axios';
import { currentSession, decryptText, encryptText, ensureSession, resetSession } from './crypto';

let statusCache = null;
let statusFetchedAt = 0;

function cookie(name) {
  const found = document.cookie.match(new RegExp(`(?:^|; )${name}=([^;]*)`));
  return found ? decodeURIComponent(found[1]) : '';
}

function decryptResponse(response) {
  if (response.headers?.['x-enc'] !== '1') return;
  const payload = response.data?.payload;
  const key = currentSession()?.key;
  if (!payload || !key) return;
  const plaintext = decryptText(payload, key);
  try {
    response.data = JSON.parse(plaintext);
  } catch {
    response.data = plaintext;
  }
}

const http = axios.create({
  baseURL: '/api',
  timeout: 30000,
  withCredentials: true
});

http.interceptors.request.use(async (config) => {
  const token = localStorage.getItem('doc_token');
  if (token) config.headers.Authorization = `Bearer ${token}`;
  if (!['get', 'head', 'options'].includes((config.method || 'get').toLowerCase())) {
    config.headers['X-CSRF-Token'] = cookie('doc_csrf');
  }
  if (config.skipCrypto) return config;

  const session = await ensureSession();
  config.headers['X-Enc-Session'] = session.id;
  if (config.data !== undefined && config.data !== null) {
    config.__rawData = config.data;
    const plaintext = typeof config.data === 'string' ? config.data : JSON.stringify(config.data);
    config.data = { payload: encryptText(plaintext, session.key) };
    config.headers['Content-Type'] = 'application/json';
  }
  return config;
});

http.interceptors.response.use(
  (response) => {
    if (!response.config.skipCrypto) decryptResponse(response);
    return response;
  },
  async (error) => {
    const response = error.response;
    const config = error.config || {};
    if (response && !config.skipCrypto) decryptResponse(response);

    if (response?.headers?.['x-enc-session-invalid'] === '1' && !config.__encRetried) {
      config.__encRetried = true;
      config.data = config.__rawData;
      delete config.headers['X-Enc-Session'];
      resetSession();
      await ensureSession(true);
      return http(config);
    }

    const status = response?.status;
    const url = config.url || '';
    if (status === 401 && !url.includes('/auth/login')) {
      window.dispatchEvent(new CustomEvent('auth:unauthorized'));
    }
    return Promise.reject(error);
  }
);

function fileToBase64(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1] || '');
    reader.onerror = reject;
    reader.readAsDataURL(file);
  });
}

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
  logout: async () => {
    const result = await http.post('/auth/logout');
    resetSession();
    return result;
  },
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
  uploadImage: async (file) => {
    const data = await fileToBase64(file);
    return http.post('/assets/upload', {
      fileName: file.name,
      contentType: file.type,
      data
    });
  },
  getAssetBlobUrl: async (url) => {
    const path = url.startsWith('/api/') ? url.slice(4) : url;
    const { data } = await http.get(path);
    const binary = atob(data.data);
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i += 1) bytes[i] = binary.charCodeAt(i);
    const blob = new Blob([bytes], { type: data.contentType || 'application/octet-stream' });
    return URL.createObjectURL(blob);
  }
};

export function messageOf(error, fallback = '操作失败') {
  return error.response?.data?.message || error.message || fallback;
}
