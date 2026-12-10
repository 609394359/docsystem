import { reactive } from 'vue';

const savedToken = localStorage.getItem('doc_token') || '';
let savedUser = null;
try {
  savedUser = JSON.parse(localStorage.getItem('doc_user') || 'null');
} catch {
  savedUser = null;
}

export const auth = reactive({
  token: savedToken,
  user: savedUser,
  get role() {
    return this.user?.role || '';
  },
  set(token, user) {
    this.token = token;
    this.user = user;
    localStorage.setItem('doc_token', token);
    localStorage.setItem('doc_user', JSON.stringify(user));
  },
  clear() {
    this.token = '';
    this.user = null;
    localStorage.removeItem('doc_token');
    localStorage.removeItem('doc_user');
  }
});
