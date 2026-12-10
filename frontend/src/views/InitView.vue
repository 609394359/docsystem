<script setup>
import { ref } from 'vue';
import { useRouter } from 'vue-router';
import { ElMessage } from 'element-plus';
import { api, getSystemStatus, messageOf } from '../api';
import { auth } from '../store/auth';

const router = useRouter();
const form = ref({ username: '', password: '' });
const loading = ref(false);

async function submit() {
  if (!form.value.username || form.value.password.length < 8) {
    ElMessage.warning('用户名不能为空，密码至少 8 位');
    return;
  }
  loading.value = true;
  try {
    const { data } = await api.init(form.value.username, form.value.password);
    const login = await api.login(form.value.username, form.value.password);
    auth.set(login.data.token, login.data.user);
    await getSystemStatus(true);
    ElMessage.success(`管理员 ${data.username} 创建成功`);
    router.replace('/');
  } catch (error) {
    ElMessage.error(messageOf(error, '初始化失败'));
  } finally {
    loading.value = false;
  }
}
</script>

<template>
  <div class="auth-page">
    <div class="auth-card">
      <div class="brand-mark" style="width:44px;height:44px;font-size:20px">云</div>
      <h1>初始化系统</h1>
      <p class="subtitle">创建唯一管理员账号，此后初始化入口将永久关闭。</p>
      <el-form label-position="top" @submit.prevent="submit">
        <el-form-item label="管理员用户名">
          <el-input v-model="form.username" placeholder="例如 admin" autocomplete="username" />
        </el-form-item>
        <el-form-item label="密码">
          <el-input v-model="form.password" type="password" show-password placeholder="至少 8 位" autocomplete="new-password" />
        </el-form-item>
        <el-button type="primary" size="large" style="width:100%" :loading="loading" @click="submit">
          创建管理员并进入
        </el-button>
      </el-form>
      <div class="auth-footer">数据仅保存在服务器的 /data 目录</div>
    </div>
  </div>
</template>
