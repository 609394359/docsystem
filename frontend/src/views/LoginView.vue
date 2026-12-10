<script setup>
import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { ElMessage } from 'element-plus';
import { api, messageOf } from '../api';
import { auth } from '../store/auth';

const route = useRoute();
const router = useRouter();
const form = ref({ username: '', password: '' });
const loading = ref(false);

async function submit() {
  loading.value = true;
  try {
    const { data } = await api.login(form.value.username, form.value.password);
    auth.set(data.token, data.user);
    ElMessage.success('欢迎回来');
    router.replace(typeof route.query.redirect === 'string' ? route.query.redirect : '/');
  } catch (error) {
    ElMessage.error(error.response?.status === 401 ? '用户名或密码错误' : messageOf(error, '登录失败'));
  } finally {
    loading.value = false;
  }
}
</script>

<template>
  <div class="auth-page">
    <div class="auth-card">
      <div class="brand-mark" style="width:44px;height:44px;font-size:20px">云</div>
      <h1>登录云笺</h1>
      <p class="subtitle">安全、私密的个人在线文档空间。</p>
      <el-form label-position="top" @submit.prevent="submit">
        <el-form-item label="用户名">
          <el-input v-model="form.username" placeholder="请输入用户名" autocomplete="username" />
        </el-form-item>
        <el-form-item label="密码">
          <el-input v-model="form.password" type="password" show-password placeholder="请输入密码" autocomplete="current-password"
                    @keyup.enter="submit" />
        </el-form-item>
        <el-button type="primary" size="large" style="width:100%" :loading="loading" @click="submit">登录</el-button>
      </el-form>
      <div class="auth-footer">登录后会话与 tokenVersion 绑定，禁用即时生效</div>
    </div>
  </div>
</template>
