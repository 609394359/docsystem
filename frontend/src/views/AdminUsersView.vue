<script setup>
import { onMounted, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import { api, messageOf } from '../api';
import { auth } from '../store/auth';

const users = ref([]);
const loading = ref(false);
const createVisible = ref(false);
const createForm = ref({ username: '', password: '' });
const passwordVisible = ref(false);
const passwordTarget = ref(null);
const newPassword = ref('');

async function load() {
  loading.value = true;
  try {
    const { data } = await api.listUsers();
    users.value = data;
  } catch (error) {
    ElMessage.error(messageOf(error, '加载用户列表失败'));
  } finally {
    loading.value = false;
  }
}

async function createUser() {
  try {
    await api.createUser(createForm.value);
    createVisible.value = false;
    createForm.value = { username: '', password: '' };
    ElMessage.success('用户创建成功');
    await load();
  } catch (error) {
    ElMessage.error(messageOf(error, '创建用户失败'));
  }
}

async function toggleStatus(row, value) {
  try {
    await api.setUserStatus(row.userId, value ? 'Active' : 'Disabled');
    row.status = value ? 'Active' : 'Disabled';
    if (!value) row.tokenVersion += 1;
    ElMessage.success(value ? '账号已启用' : '账号已禁用，所有会话已失效');
  } catch (error) {
    ElMessage.error(messageOf(error, '修改状态失败'));
  }
}

function openPassword(row) {
  passwordTarget.value = row;
  newPassword.value = '';
  passwordVisible.value = true;
}

async function submitPassword() {
  if (newPassword.value.length < 8) {
    ElMessage.warning('密码至少 8 位');
    return;
  }
  try {
    await api.resetPassword(passwordTarget.value.userId, newPassword.value);
    passwordVisible.value = false;
    passwordTarget.value.tokenVersion += 1;
    ElMessage.success('密码已重置，旧会话已失效');
  } catch (error) {
    ElMessage.error(messageOf(error, '重置密码失败'));
  }
}

async function removeUser(row) {
  try {
    await ElMessageBox.confirm(`确认删除用户「${row.username}」及其全部文档？此操作不可恢复。`, '删除账号', {
      type: 'warning', confirmButtonText: '删除', cancelButtonText: '取消'
    });
    await api.deleteUser(row.userId);
    ElMessage.success('账号已删除');
    await load();
  } catch (error) {
    if (error !== 'cancel' && error?.message !== 'cancel') ElMessage.error(messageOf(error, '删除失败'));
  }
}

function formatTime(value) {
  return value ? new Date(value).toLocaleString('zh-CN') : '—';
}

onMounted(load);
</script>

<template>
  <div class="admin-page">
    <div class="page-head">
      <div>
        <h2>用户管理</h2>
        <p>创建普通用户、启停账号、重置密码。禁用或重置会使该用户所有终端立即下线。</p>
      </div>
      <el-button type="primary" @click="createVisible = true">新建用户</el-button>
    </div>

    <div class="table-scroll">
    <el-table :data="users" v-loading="loading" stripe style="width:100%" row-key="userId">
      <el-table-column prop="username" label="用户名" min-width="140" />
      <el-table-column label="角色" width="100">
        <template #default="{ row }">
          <el-tag :type="row.role === 'Admin' ? 'warning' : 'info'" size="small">{{ row.role }}</el-tag>
        </template>
      </el-table-column>
      <el-table-column label="状态" width="110">
        <template #default="{ row }">
          <el-switch
            :model-value="row.status === 'Active'"
            :disabled="row.userId === auth.user?.userId"
            @change="(value) => toggleStatus(row, value)"
          />
        </template>
      </el-table-column>
      <el-table-column prop="tokenVersion" label="会话版本" width="100" />
      <el-table-column label="创建时间" min-width="180">
        <template #default="{ row }">{{ formatTime(row.createdAt) }}</template>
      </el-table-column>
      <el-table-column label="最后登录" min-width="180">
        <template #default="{ row }">{{ formatTime(row.lastLoginAt) }}</template>
      </el-table-column>
      <el-table-column label="操作" width="220" fixed="right">
        <template #default="{ row }">
          <el-button link type="primary" @click="openPassword(row)">重置密码</el-button>
          <el-button link type="danger" :disabled="row.role === 'Admin'" @click="removeUser(row)">删除</el-button>
        </template>
      </el-table-column>
    </el-table>
    </div>

    <el-dialog v-model="createVisible" title="新建普通用户" width="420px">
      <el-form label-position="top">
        <el-form-item label="用户名"><el-input v-model="createForm.username" placeholder="2-32 位字符" /></el-form-item>
        <el-form-item label="初始密码"><el-input v-model="createForm.password" type="password" show-password placeholder="至少 8 位" /></el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="createVisible = false">取消</el-button>
        <el-button type="primary" @click="createUser">创建</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="passwordVisible" title="重置密码" width="420px">
      <p style="margin-top:0;color:var(--muted);font-size:13px">
        重置「{{ passwordTarget?.username }}」的密码后，该用户所有已登录设备将被强制下线。
      </p>
      <el-input v-model="newPassword" type="password" show-password placeholder="新密码，至少 8 位" />
      <template #footer>
        <el-button @click="passwordVisible = false">取消</el-button>
        <el-button type="primary" @click="submitPassword">确认重置</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.admin-page { height: 100%; overflow: auto; padding: 28px 32px; }
.page-head { display: flex; align-items: flex-start; justify-content: space-between; margin-bottom: 20px; }
.page-head h2 { margin: 0 0 6px; font-size: 21px; }
.page-head p { margin: 0; color: var(--muted); font-size: 13px; }
.table-scroll { width: 100%; }

@media (max-width: 768px) {
  .admin-page { padding: 16px max(12px, env(safe-area-inset-left)); }
  .page-head { flex-direction: column; gap: 12px; }
  .table-scroll { overflow-x: auto; -webkit-overflow-scrolling: touch; }
  .table-scroll :deep(.el-table) { min-width: 760px; }
}
</style>
