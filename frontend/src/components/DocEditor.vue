<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { MdEditor, MdPreview } from 'md-editor-v3';
import 'md-editor-v3/lib/style.css';
import { ElMessage } from 'element-plus';
import { api, messageOf } from '../api';

const props = defineProps({
  node: { type: Object, default: null }
});

const content = ref('');
const docVersion = ref(1);
const dirty = ref(false);
const saving = ref(false);
const status = ref('');
const conflict = ref(null);
const conflictOpen = ref(false);
const previewOnly = ref(true);
const assetBlobs = ref(new Map());
const assetLoading = ref(0);
const pendingAssets = new Set();
const ASSET_URL_RE = /\/api\/assets\/[a-f0-9]{32}\.(jpg|png|gif|webp)/g;

// 文档保存的是 /api/assets/... 路径；渲染时替换为前端解密得到的 Blob URL
const renderContent = computed({
  get: () => {
    let value = content.value || '';
    for (const [original, blobUrl] of assetBlobs.value) {
      value = value.split(original).join(blobUrl || '');
    }
    return value;
  },
  set: (value) => {
    let restored = value || '';
    for (const [original, blobUrl] of assetBlobs.value) {
      if (blobUrl) restored = restored.split(blobUrl).join(original);
    }
    content.value = restored;
  }
});

function clearAssetBlobs() {
  for (const blobUrl of assetBlobs.value.values()) {
    if (blobUrl) URL.revokeObjectURL(blobUrl);
  }
  assetBlobs.value = new Map();
  assetLoading.value = 0;
  pendingAssets.clear();
}

function ensureAssetBlobs() {
  const urls = [...new Set((content.value || '').match(ASSET_URL_RE) || [])];
  for (const url of urls) {
    if (assetBlobs.value.has(url) || pendingAssets.has(url)) continue;
    pendingAssets.add(url);
    assetLoading.value += 1;
    api.getAssetBlobUrl(url)
      .then((blobUrl) => {
        const next = new Map(assetBlobs.value);
        next.set(url, blobUrl);
        assetBlobs.value = next;
      })
      .catch(() => {
        const next = new Map(assetBlobs.value);
        next.set(url, '');
        assetBlobs.value = next;
      })
      .finally(() => {
        pendingAssets.delete(url);
        assetLoading.value = Math.max(0, assetLoading.value - 1);
      });
  }
}

// 移除编辑器内置的「仅预览」按钮，模式切换统一由标题栏按钮控制
const editorToolbar = [
  'bold', 'underline', 'italic', 'strikeThrough', '-', 'title', 'sub', 'sup', 'quote',
  'unorderedList', 'orderedList', 'task', '-', 'codeRow', 'code', 'link', 'image',
  'table', 'mermaid', 'katex', '-', 'revoke', 'next', 'save', '=', 'prettier',
  'pageFullscreen', 'fullscreen', 'preview', 'htmlPreview', 'catalog', 'github'
];

let timer = null;
let applying = false;

watch(() => props.node?.nodeId, async (id) => {
  clearTimeout(timer);
  clearAssetBlobs();
  conflictOpen.value = false;
  previewOnly.value = true;
  if (!id) {
    content.value = '';
    docVersion.value = 1;
    dirty.value = false;
    status.value = '';
    return;
  }
  applying = true;
  try {
    const { data } = await api.getDoc(id);
    content.value = data.content;
    docVersion.value = data.docVersion;
    dirty.value = false;
    status.value = `已加载 · v${data.docVersion}`;
    await nextTick();
  } catch (error) {
    ElMessage.error(messageOf(error, '加载文档失败'));
  } finally {
    applying = false;
  }
}, { immediate: true });

watch(content, () => {
  ensureAssetBlobs();
  if (applying) return;
  dirty.value = true;
  status.value = '有未保存修改';
  scheduleSave();
});

function scheduleSave() {
  clearTimeout(timer);
  timer = setTimeout(saveNow, 1500);
}

async function saveNow() {
  if (!props.node || saving.value || !dirty.value) return;
  clearTimeout(timer);
  const snapshot = content.value;
  saving.value = true;
  status.value = '保存中…';
  try {
    const { data } = await api.saveDoc(props.node.nodeId, snapshot, docVersion.value);
    docVersion.value = data.docVersion;
    if (content.value === snapshot) {
      dirty.value = false;
      status.value = `已保存 · v${data.docVersion}`;
    } else {
      scheduleSave();
    }
  } catch (error) {
    if (error.response?.status === 409) {
      conflict.value = error.response.data;
      conflictOpen.value = true;
      status.value = '检测到内容冲突';
    } else {
      status.value = '保存失败';
      ElMessage.error(messageOf(error, '保存失败'));
    }
  } finally {
    saving.value = false;
  }
}

function onGlobalKeydown(event) {
  if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
    event.preventDefault();
    saveNow();
  }
}

async function uploadImage(files, callback) {
  try {
    const urls = [];
    for (const file of files) {
      const { data } = await api.uploadImage(file);
      urls.push(data.url);
    }
    callback(urls);
    ElMessage.success('图片已上传');
  } catch (error) {
    ElMessage.error(messageOf(error, '图片上传失败'));
  }
}

async function loadLatest() {
  applying = true;
  content.value = conflict.value.content;
  docVersion.value = conflict.value.docVersion;
  dirty.value = false;
  conflictOpen.value = false;
  status.value = `已加载最新 · v${docVersion.value}`;
  await nextTick();
  applying = false;
}

async function forceOverwrite() {
  const server = conflict.value;
  conflictOpen.value = false;
  const snapshot = content.value;
  saving.value = true;
  try {
    const { data } = await api.saveDoc(props.node.nodeId, snapshot, server.docVersion);
    docVersion.value = data.docVersion;
    dirty.value = false;
    status.value = `已强制覆盖 · v${data.docVersion}`;
  } catch (error) {
    ElMessage.error(messageOf(error, '覆盖保存失败'));
  } finally {
    saving.value = false;
  }
}

onMounted(() => window.addEventListener('keydown', onGlobalKeydown));
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onGlobalKeydown);
  clearTimeout(timer);
  clearAssetBlobs();
});
</script>

<template>
  <section v-if="node" class="editor-pane">
    <header class="editor-head">
      <div class="editor-title">
        <span class="title-text">{{ node.title }}</span>
        <el-tag size="small" type="info" effect="plain">v{{ docVersion }}</el-tag>
      </div>
      <div class="editor-actions">
        <span class="save-status" :class="{ dirty }">{{ status }}</span>
        <el-button size="small" @click="previewOnly = !previewOnly">
          <el-icon style="margin-right:4px"><edit v-if="previewOnly" /><view v-else /></el-icon>
          {{ previewOnly ? '编辑' : '预览' }}
        </el-button>
        <el-button v-if="!previewOnly" size="small" type="primary" :loading="saving" :disabled="!dirty" @click="saveNow">保存</el-button>
      </div>
    </header>
    <div class="editor-body">
      <div v-if="assetLoading" class="asset-loading">正在解密文档图片…</div>
      <md-preview
        v-else-if="previewOnly"
        v-model="renderContent"
        editor-id="workspace-md-preview"
        theme="light"
        preview-theme="vuepress"
      />
      <md-editor
        v-else
        v-model="renderContent"
        editor-id="workspace-md-editor"
        theme="light"
        preview-theme="vuepress"
        :toolbar="editorToolbar"
        :on-upload-img="uploadImage"
        @save="saveNow"
      />
    </div>

    <el-dialog v-model="conflictOpen" title="文档版本冲突" width="560px" :close-on-click-modal="false">
      <p style="margin-top:0;color:var(--muted);font-size:13px">
        该文档已被其他标签页更新至版本 {{ conflict?.docVersion }}。请选择如何处理本地修改。
      </p>
      <pre class="conflict-preview">{{ conflict?.content }}</pre>
      <template #footer>
        <el-button @click="loadLatest">加载最新内容</el-button>
        <el-button type="danger" @click="forceOverwrite">强制覆盖保存</el-button>
      </template>
    </el-dialog>
  </section>

  <section v-else class="editor-empty">
    <div class="empty-icon">✎</div>
    <h3>选择一篇文档开始写作</h3>
    <p>在左侧目录树中点击文档，或使用「新建文档」按钮创建。</p>
  </section>
</template>

<style scoped>
.editor-pane { flex: 1; min-width: 0; height: 100%; display: flex; flex-direction: column; }
.editor-head {
  height: 58px; flex: 0 0 58px; padding: 0 22px;
  display: flex; align-items: center; justify-content: space-between;
  background: #fff; border-bottom: 1px solid var(--line);
}
.editor-title { display: flex; align-items: center; gap: 10px; min-width: 0; }
.title-text { font-size: 16px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.editor-actions { display: flex; align-items: center; gap: 12px; }
.save-status { font-size: 12px; color: #94a3b8; }
.save-status.dirty { color: #d97706; }
.editor-body { flex: 1; min-height: 0; background: #fff; }
.editor-body :deep(.md-editor) { height: 100%; }
.asset-loading { height: 100%; display: grid; place-items: center; color: var(--muted); font-size: 13px; }
.editor-empty {
  flex: 1; min-width: 0; height: 100%; display: flex; flex-direction: column; align-items: center; justify-content: center;
  color: var(--muted); background: #fff;
}
.empty-icon { font-size: 42px; color: #c7d2fe; }
.editor-empty h3 { margin: 12px 0 4px; color: var(--ink); }
.editor-empty p { margin: 0; padding: 0 24px; text-align: center; font-size: 13px; }

@media (max-width: 768px) {
  .editor-head {
    height: auto; min-height: 52px; flex: 0 0 auto;
    padding: 8px 12px; gap: 6px; flex-wrap: wrap;
  }
  .title-text { font-size: 15px; }
  .editor-actions { gap: 6px; }
  .save-status { max-width: 110px; font-size: 11px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .editor-body :deep(.md-editor-toolbar-wrapper) { overflow: hidden; }
  .editor-body :deep(.md-editor-toolbar) { overflow-x: auto; overflow-y: hidden; flex-wrap: nowrap; }
  .editor-body :deep(.md-editor-preview) { padding: 12px 14px 40px; }
  .editor-body :deep(.md-editor-preview table) { display: block; overflow-x: auto; }
}
</style>
