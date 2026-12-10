import { createRouter, createWebHistory } from 'vue-router';
import { api } from '../api';
import { auth } from '../store/auth';

const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/init', name: 'init', component: () => import('../views/InitView.vue'), meta: { public: true } },
    { path: '/login', name: 'login', component: () => import('../views/LoginView.vue'), meta: { public: true } },
    { path: '/', name: 'workspace', component: () => import('../views/WorkspaceView.vue') },
    {
      path: '/admin/users',
      name: 'admin-users',
      component: () => import('../views/AdminUsersView.vue'),
      meta: { admin: true }
    },
    { path: '/:pathMatch(.*)*', redirect: '/' }
  ]
});

router.beforeEach(async (to) => {
  let status;
  try {
    status = await api.getSystemStatus();
  } catch {
    if (to.path !== '/init') return '/init';
    return true;
  }

  if (!status.initialized) return to.path === '/init' ? true : '/init';
  if (to.path === '/init') return '/login';
  if (to.meta.public) return true;
  if (!auth.token) return { path: '/login', query: { redirect: to.fullPath } };
  if (to.meta.admin && auth.role !== 'Admin') return '/';
  return true;
});

export default router;
