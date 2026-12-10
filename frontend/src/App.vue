<script setup>
import { computed } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { ElMessageBox, ElMessage } from 'element-plus';
import { auth } from './store/auth';
import { api } from './api';

const route = useRoute();
const router = useRouter();
const showHeader = computed(() => !route.meta.public);

async function logout() {
  try {
    await api.logout();
  } catch { /* 本地清理仍然执行 */ }
  auth.clear();
  router.push('/login');
}

async function openAdmin() {
  if (auth.role !== 'Admin') return;
  router.push('/admin/users');
}
</script>

<template>
  <div class="app-shell">
    <header v-if="showHeader" class="topbar">
      <div class="brand" @click="router.push('/')">
        <span class="brand-mark">云</span>
        <span class="brand-name">云笺文档</span>
      </div>
      <nav class="topnav">
        <el-button text :class="{ active: route.path === '/' }" @click="router.push('/')">工作台</el-button>
        <el-button v-if="auth.role === 'Admin'" text :class="{ active: route.path === '/admin/users' }" @click="openAdmin">
          用户管理
        </el-button>
      </nav>
      <div class="topbar-right">
        <span class="user-chip">{{ auth.user?.username }}</span>
        <el-tag v-if="auth.role === 'Admin'" type="warning" size="small" effect="dark">管理员</el-tag>
        <el-button text @click="logout">退出</el-button>
      </div>
    </header>
    <main class="app-main"><router-view /></main>
  </div>
</template>
