<script setup>
import { computed, onMounted, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import { api, messageOf } from '../api';
import DocEditor from '../components/DocEditor.vue';

const flat = ref([]);
const revision = ref(0);
const selectedNode = ref(null);
const activeDoc = ref(null);
const filter = ref('');
const loading = ref(false);

const treeData = computed(() => {
  const source = filter.value.trim()
    ? flat.value.filter((n) => n.title.toLowerCase().includes(filter.value.trim().toLowerCase()))
    : flat.value;
  const map = new Map(source.map((n) => [n.nodeId, { ...n, children: [] }]));
  const roots = [];
  for (const item of map.values()) {
    const parent = item.parentId ? map.get(item.parentId) : null;
    if (parent) parent.children.push(item);
    else roots.push(item);
  }
  const sort = (list) => {
    list.sort((a, b) => a.sortOrder - b.sortOrder);
    list.forEach((item) => sort(item.children));
  };
  sort(roots);
  return roots;
});

const docCount = computed(() => flat.value.filter((n) => n.type === 'Document').length);

async function loadTree() {
  loading.value = true;
  try {
    const { data } = await api.getTree();
    flat.value = data.nodes;
    revision.value = data.revision;
    if (selectedNode.value) {
      selectedNode.value = flat.value.find((n) => n.nodeId === selectedNode.value.nodeId) || null;
    }
    if (activeDoc.value) {
      activeDoc.value = flat.value.find((n) => n.nodeId === activeDoc.value.nodeId) || null;
    }
  } catch (error) {
    ElMessage.error(messageOf(error, '加载目录失败'));
  } finally {
    loading.value = false;
  }
}

function parentForNewNode() {
  const selected = selectedNode.value;
  if (!selected) return null;
  return selected.type === 'Folder' ? selected.nodeId : selected.parentId || null;
}

async function createNode(type) {
  try {
    const { value: title } = await ElMessageBox.prompt(
      `请输入${type === 'Folder' ? '目录' : '文档'}名称`, type === 'Folder' ? '新建目录' : '新建文档',
      { inputPattern: /\S+/, inputErrorMessage: '名称不能为空' }
    );
    const { data } = await api.createNode({
      type, title: title.trim(), parentId: parentForNewNode(), expectedRevision: revision.value
    });
    await loadTree();
    const node = flat.value.find((n) => n.nodeId === data.node.nodeId);
    selectedNode.value = node;
    if (type === 'Document') activeDoc.value = node;
    ElMessage.success('已创建');
  } catch (error) {
    if (error !== 'cancel' && error?.message !== 'cancel') ElMessage.error(messageOf(error, '创建失败'));
  }
}

async function renameNode(data) {
  try {
    const { value: title } = await ElMessageBox.prompt('请输入新名称', '重命名', {
      inputValue: data.title, inputPattern: /\S+/, inputErrorMessage: '名称不能为空'
    });
    const { data: result } = await api.patchNode(data.nodeId, {
      title: title.trim(), expectedRevision: revision.value
    });
    revision.value = result.revision;
    await loadTree();
  } catch (error) {
    if (error !== 'cancel' && error?.message !== 'cancel') ElMessage.error(messageOf(error, '重命名失败'));
  }
}

async function removeNode(data) {
  const hasChildren = flat.value.some((n) => n.parentId === data.nodeId);
  try {
    await ElMessageBox.confirm(
      hasChildren ? `「${data.title}」包含子节点，将一并删除，确认继续？` : `确认删除「${data.title}」？`,
      '删除节点', { type: 'warning', confirmButtonText: '删除', cancelButtonText: '取消' }
    );
    await api.deleteNode(data.nodeId, hasChildren);
    if (selectedNode.value?.nodeId === data.nodeId) selectedNode.value = null;
    if (activeDoc.value?.nodeId === data.nodeId) activeDoc.value = null;
    await loadTree();
    ElMessage.success('已删除');
  } catch (error) {
    if (error !== 'cancel' && error?.message !== 'cancel') ElMessage.error(messageOf(error, '删除失败'));
  }
}

function nodeClick(data) {
  selectedNode.value = data;
  if (data.type === 'Document') activeDoc.value = data;
}

function allowDrop(dragging, target, type) {
  if (dragging.data.nodeId === target.data.nodeId) return false;
  if (type === 'inner') return target.data.type === 'Folder';
  return target.data.parentId !== null || type === 'inner';
}

async function handleDrop(dragging, target, type) {
  const targetParentId = type === 'inner' ? target.data.nodeId : target.data.parentId;
  try {
    const { data } = await api.patchNode(dragging.data.nodeId, {
      targetParentId: targetParentId || null,
      moveToRoot: !targetParentId,
      expectedRevision: revision.value
    });
    revision.value = data.revision;
    ElMessage.success('已移动');
    await loadTree();
  } catch (error) {
    ElMessage.error(messageOf(error, '移动失败'));
    await loadTree();
  }
}

onMounted(loadTree);
</script>

<template>
  <div class="workspace">
    <aside class="sidebar">
      <div class="side-head">
        <div>
          <h2>我的文档</h2>
          <span class="side-meta">{{ docCount }} 篇文档 · 版本 {{ revision }}</span>
        </div>
      </div>
      <div class="side-actions">
        <el-button size="small" @click="createNode('Folder')">新建目录</el-button>
        <el-button size="small" type="primary" @click="createNode('Document')">新建文档</el-button>
      </div>
      <el-input v-model="filter" placeholder="筛选文档标题" clearable size="small" class="side-filter" />
      <div v-loading="loading" class="tree-wrap">
        <el-tree
          :data="treeData"
          node-key="nodeId"
          :props="{ children: 'children', label: 'title' }"
          :expand-on-click-node="false"
          :draggable="true"
          :allow-drop="allowDrop"
          highlight-current
          @node-click="nodeClick"
          @node-drop="handleDrop"
        >
          <template #default="{ data }">
            <div class="tree-node" :class="{ active: activeDoc?.nodeId === data.nodeId }">
              <el-icon class="node-icon"><folder v-if="data.type === 'Folder'" /><document v-else /></el-icon>
              <span class="node-label" :title="data.title">{{ data.title }}</span>
              <span class="node-tools">
                <el-button link size="small" title="重命名" @click.stop="renameNode(data)">
                  <el-icon><edit /></el-icon>
                </el-button>
                <el-button link size="small" title="删除" @click.stop="removeNode(data)">
                  <el-icon><delete /></el-icon>
                </el-button>
              </span>
            </div>
          </template>
        </el-tree>
        <el-empty v-if="!treeData.length && !loading" description="暂无文档，点击上方按钮创建" :image-size="70" />
      </div>
      <div class="side-tip">拖动节点可调整位置 · 编辑器支持粘贴/拖拽上传图片</div>
    </aside>
    <DocEditor :node="activeDoc" />
  </div>
</template>

<style scoped>
.workspace { height: 100%; display: flex; min-height: 0; }
.sidebar {
  width: 292px; flex: 0 0 292px; display: flex; flex-direction: column;
  background: #fbfcfe; border-right: 1px solid var(--line); min-height: 0;
}
.side-head { padding: 20px 18px 10px; }
.side-head h2 { margin: 0 0 4px; font-size: 17px; }
.side-meta { font-size: 12px; color: var(--muted); }
.side-actions { display: flex; gap: 8px; padding: 8px 18px 12px; }
.side-actions .el-button { flex: 1; margin: 0; }
.side-filter { margin: 0 18px 10px; width: calc(100% - 36px); }
.tree-wrap { flex: 1; min-height: 0; overflow: auto; padding: 0 10px; }
.tree-node { display: flex; align-items: center; gap: 6px; width: 100%; padding-right: 4px; }
.node-icon { color: #818cf8; flex: 0 0 auto; }
.node-label { flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 13px; }
.tree-node.active .node-label { color: var(--accent); font-weight: 600; }
.node-tools { display: none; }
.tree-node:hover .node-tools { display: inline-flex; gap: 2px; }
.side-tip { padding: 12px 18px; border-top: 1px solid var(--line); font-size: 11px; color: #94a3b8; line-height: 1.5; }
:deep(.el-tree-node__content) { height: 34px; }
@media (max-width: 800px) {
  .sidebar { width: 220px; flex-basis: 220px; }
}
</style>
