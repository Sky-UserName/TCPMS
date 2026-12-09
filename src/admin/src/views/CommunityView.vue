<template>
  <div class="view-stack compact-view">
    <section class="page-heading">
      <div>
        <p>审核租客社区内容：通过、拒绝、置顶加精或下架。社区数据与小程序端实时一致。</p>
      </div>
      <div class="heading-actions">
        <el-button :icon="Refresh" :loading="loading" @click="load">刷新</el-button>
        <el-button :icon="CollectionTag" @click="openTopics">话题管理</el-button>
      </div>
    </section>

    <el-card class="panel-card list-card" shadow="never">
      <el-alert v-if="loadError" class="member-source-alert" :title="`社区接口请求失败：${loadError}`" type="error" :closable="false" show-icon />

      <div class="status-tabs">
        <button
          v-for="tab in statusTabs"
          :key="tab.key"
          type="button"
          role="tab"
          class="status-tab"
          :class="{ active: activeStatus === tab.key }"
          :aria-selected="activeStatus === tab.key"
          @click="switchStatus(tab.key)"
        >{{ tab.label }}</button>
      </div>

      <div class="list-toolbar">
        <div class="toolbar-left">
          <el-button :icon="Refresh" title="刷新" @click="load" />
        </div>
        <div class="toolbar-right">
          <el-input v-model="keyword" class="table-search" clearable placeholder="标题 / 正文 / 作者昵称" :prefix-icon="Search" @keyup.enter="reload" @clear="reload" />
          <el-button :icon="Search" title="搜索" @click="reload" />
        </div>
      </div>

      <el-table v-loading="loading" :data="rows" class="clean-table admin-data-table" row-key="id" empty-text="暂无帖子">
        <el-table-column label="帖子" min-width="300">
          <template #default="{ row }">
            <div class="post-cell">
              <div class="post-cell-title">
                <el-tag v-if="row.isPinned" size="small" type="warning" effect="plain">置顶</el-tag>
                <el-tag v-if="row.isFeatured" size="small" type="success" effect="plain">精选</el-tag>
                <strong>{{ row.title }}</strong>
              </div>
              <small>{{ row.summary }}</small>
            </div>
          </template>
        </el-table-column>

        <el-table-column label="作者" width="150">
          <template #default="{ row }">
            <div class="author-cell">
              <el-avatar :size="26" :src="assetUrl(row.authorAvatar)">{{ (row.authorName || '租').slice(0, 1) }}</el-avatar>
              <span>{{ row.authorName }}</span>
            </div>
          </template>
        </el-table-column>

        <el-table-column label="话题" width="110">
          <template #default="{ row }">
            <span class="table-sub">{{ row.topicName || '未分类' }}</span>
          </template>
        </el-table-column>

        <el-table-column label="互动" width="150">
          <template #default="{ row }">
            <span class="table-sub">赞 {{ row.likeCount }} · 评 {{ row.commentCount }} · 看 {{ row.viewCount }}</span>
          </template>
        </el-table-column>

        <el-table-column label="状态" width="100">
          <template #default="{ row }">
            <el-tag :type="statusTone(row.status)" effect="light" size="small">{{ row.statusLabel }}</el-tag>
          </template>
        </el-table-column>

        <el-table-column label="发布时间" width="160">
          <template #default="{ row }"><span class="table-sub">{{ formatDateTime(row.createdAt) }}</span></template>
        </el-table-column>

        <el-table-column label="操作" width="240" fixed="right">
          <template #default="{ row }">
            <el-button type="primary" link @click="openDetail(row)">详情</el-button>
            <el-button v-if="row.status === 'Published'" type="success" link @click="toggleFlag(row, 'isPinned')">{{ row.isPinned ? '取消置顶' : '置顶' }}</el-button>
            <el-button v-if="row.status === 'Published'" type="success" link @click="toggleFlag(row, 'isFeatured')">{{ row.isFeatured ? '取消精选' : '精选' }}</el-button>
            <el-button v-if="row.status === 'Pending' || row.status === 'Rejected'" type="primary" link @click="moderate(row, 'approve')">通过</el-button>
            <el-button v-if="row.status === 'Published'" type="warning" link @click="removePost(row)">下架</el-button>
            <el-button v-if="row.status === 'Pending'" type="danger" link @click="moderate(row, 'reject')">拒绝</el-button>
          </template>
        </el-table-column>
      </el-table>

      <div class="list-footer">
        <span>共 {{ total }} 条帖子</span>
        <AdminPager v-model:current-page="page" v-model:page-size="pageSize" :page-sizes="[10, 20, 50]" :total="total" />
      </div>
    </el-card>

    <el-drawer v-model="detail.visible" title="帖子详情" size="560px">
      <div v-if="detail.loading" class="detail-loading">正在加载…</div>
      <div v-else-if="detail.post" class="post-detail">
        <div class="detail-head">
          <div class="detail-head-main">
            <h3>{{ detail.post.title }}</h3>
            <p>{{ formatDateTime(detail.post.createdAt) }} · {{ detail.post.authorName }}</p>
          </div>
          <el-tag :type="statusTone(detail.post.status)" effect="light">{{ detail.post.statusLabel }}</el-tag>
        </div>

        <div class="detail-summary-grid">
          <div><small>话题</small><strong>{{ detail.post.topicName || '未分类' }}</strong></div>
          <div><small>互动</small><strong>赞 {{ detail.post.likeCount }} · 评 {{ detail.post.commentCount }} · 看 {{ detail.post.viewCount }}</strong></div>
        </div>

        <div v-if="detail.post.moderationNote" class="detail-note">
          <small>审核备注</small>
          <p>{{ detail.post.moderationNote }}</p>
        </div>

        <div class="detail-block">
          <h4>正文</h4>
          <p class="detail-content">{{ detail.post.content }}</p>
        </div>

        <div v-if="detail.post.images && detail.post.images.length" class="detail-block">
          <h4>图片（{{ detail.post.images.length }}）</h4>
          <div class="detail-images">
            <el-image
              v-for="(image, index) in detail.post.images"
              :key="`${image}-${index}`"
              class="detail-image"
              :src="assetUrl(image)"
              fit="cover"
              :preview-src-list="detail.post.images.map((item) => assetUrl(item))"
              :initial-index="index"
              preview-teleported
            />
          </div>
        </div>

        <div class="detail-block">
          <h4>评论（{{ detail.post.comments?.length || 0 }}）</h4>
          <div v-if="!detail.post.comments || !detail.post.comments.length" class="detail-empty">暂无评论</div>
          <div v-else class="detail-comments">
            <div v-for="comment in detail.post.comments" :key="comment.id" class="detail-comment">
              <div class="detail-comment-main">
                <strong>{{ comment.authorName }}</strong>
                <small>{{ formatDateTime(comment.createdAt) }}</small>
                <p>{{ comment.content }}</p>
              </div>
              <el-button type="danger" link @click="removeComment(comment)">删除</el-button>
            </div>
          </div>
        </div>

        <div class="detail-footer">
          <el-button v-if="detail.post.status !== 'Published'" type="primary" @click="moderate(detail.post, 'approve')">通过并发布</el-button>
          <el-button v-if="detail.post.status === 'Pending'" type="danger" plain @click="moderate(detail.post, 'reject')">拒绝</el-button>
          <el-button v-if="detail.post.status === 'Published'" type="warning" plain @click="removePost(detail.post)">下架</el-button>
        </div>
      </div>
    </el-drawer>

    <el-dialog v-model="topics.visible" title="话题管理" width="640px" destroy-on-close>
      <div class="topic-editor">
        <div class="topic-row topic-row-head">
          <span>话题名称</span><span>排序</span><span>帖子数</span><span>状态</span><span>操作</span>
        </div>
        <div v-for="item in topics.list" :key="item.id" class="topic-row">
          <el-input v-model="item.name" maxlength="20" />
          <el-input-number v-model="item.sortOrder" :min="0" :max="999" :controls="false" />
          <span>{{ item.postCount }}</span>
          <el-switch v-model="item.isEnabled" active-text="启用" />
          <div class="row-actions">
            <el-button type="primary" link :loading="topics.savingId === item.id" @click="saveTopic(item)">保存</el-button>
            <el-button type="danger" link :disabled="item.postCount > 0" @click="removeTopic(item)">删除</el-button>
          </div>
        </div>
        <div class="topic-row topic-row-new">
          <el-input v-model="topics.draftName" maxlength="20" placeholder="新增话题名称" />
          <el-input-number v-model="topics.draftSort" :min="0" :max="999" :controls="false" />
          <span>-</span>
          <span>-</span>
          <el-button type="primary" plain :loading="topics.creating" @click="createTopic">添加</el-button>
        </div>
        <p class="form-hint">话题下还有帖子时不能删除，可以先关闭启用让用户端不再展示。</p>
      </div>
      <template #footer><el-button @click="topics.visible = false">关闭</el-button></template>
    </el-dialog>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { CollectionTag, Refresh, Search } from '@element-plus/icons-vue'
import { assetUrl, del, get, post } from '../api'
import AdminPager from '../components/AdminPager.vue'

const statusTabs = [
  { key: '', label: '全部' },
  { key: 'Pending', label: '待审核' },
  { key: 'Published', label: '已发布' },
  { key: 'Rejected', label: '已拒绝' },
  { key: 'Removed', label: '已下架' }
]

const rows = ref([])
const total = ref(0)
const loading = ref(false)
const loadError = ref('')
const activeStatus = ref('')
const keyword = ref('')
const page = ref(1)
const pageSize = ref(10)

const detail = reactive({ visible: false, loading: false, post: null })
const topics = reactive({ visible: false, list: [], draftName: '', draftSort: 0, creating: false, savingId: '' })

function statusTone(status) {
  return ({ Published: 'success', Pending: 'warning', Rejected: 'danger', Removed: 'info' })[status] || 'info'
}

function formatDateTime(value) {
  if (!value) return '-'
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return '-'
  const pad = (num) => String(num).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`
}

async function load() {
  loading.value = true
  loadError.value = ''
  try {
    const query = new URLSearchParams({ page: String(page.value), pageSize: String(pageSize.value) })
    if (activeStatus.value) query.set('status', activeStatus.value)
    if (keyword.value.trim()) query.set('keyword', keyword.value.trim())
    const data = await get(`/admin/community/posts?${query.toString()}`)
    rows.value = Array.isArray(data?.items) ? data.items : []
    total.value = Number(data?.total) || 0
  } catch (error) {
    rows.value = []
    total.value = 0
    loadError.value = error.message || '请求失败'
  } finally {
    loading.value = false
  }
}

function reload() {
  // 已经在第一页时直接拉；否则改页码交给 watch(page) 触发，避免重复请求两次。
  if (page.value === 1) load()
  else page.value = 1
}

function switchStatus(key) {
  if (activeStatus.value === key) return
  activeStatus.value = key
  reload()
}

watch(pageSize, () => reload())
watch(page, () => load())

async function openDetail(row) {
  detail.post = row
  detail.visible = true
  detail.loading = true
  try {
    detail.post = await get(`/admin/community/posts/${row.id}`)
  } catch (error) {
    ElMessage.error(error.message || '详情加载失败')
  } finally {
    detail.loading = false
  }
}

async function moderate(row, action) {
  let note = null
  if (action === 'reject') {
    try {
      const result = await ElMessageBox.prompt('填写拒绝理由，用户在自己的帖子详情里能看到这句话。', '拒绝发布', {
        confirmButtonText: '拒绝',
        cancelButtonText: '取消',
        inputValue: '内容不符合社区规范',
        inputValidator: (value) => (String(value || '').trim() ? true : '请填写拒绝理由')
      })
      note = result.value.trim()
    } catch {
      return
    }
  }

  try {
    const result = await post(`/admin/community/posts/${row.id}/moderate`, { action, note })
    ElMessage.success(action === 'approve' ? '已通过，帖子已发布' : '已拒绝')
    if (detail.post && detail.post.id === row.id) {
      detail.post.status = result.status
      detail.post.statusLabel = result.statusLabel
      detail.post.moderationNote = result.moderationNote
    }
    await load()
  } catch (error) {
    ElMessage.error(error.message || '操作失败')
  }
}

async function toggleFlag(row, field) {
  const next = !row[field]
  try {
    await post(`/admin/community/posts/${row.id}/flags`, { [field]: next })
    row[field] = next
    ElMessage.success(field === 'isPinned' ? (next ? '已置顶' : '已取消置顶') : (next ? '已设为精选' : '已取消精选'))
    await load()
  } catch (error) {
    ElMessage.error(error.message || '操作失败')
  }
}

async function removePost(row) {
  try {
    await ElMessageBox.confirm('下架后该帖在小程序端不再展示，作者仍能看到自己的内容已下架。确定下架吗？', '下架帖子', { type: 'warning' })
    await del(`/admin/community/posts/${row.id}`)
    ElMessage.success('帖子已下架')
    if (detail.visible) detail.visible = false
    await load()
  } catch (error) {
    if (error !== 'cancel') ElMessage.error(error.message || '下架失败')
  }
}

async function removeComment(comment) {
  try {
    await ElMessageBox.confirm('删除后该评论不再展示，且无法恢复。', '删除评论', { type: 'warning' })
    await del(`/admin/community/comments/${comment.id}`)
    ElMessage.success('评论已删除')
    if (detail.post?.id) {
      detail.post = await get(`/admin/community/posts/${detail.post.id}`)
    }
    await load()
  } catch (error) {
    if (error !== 'cancel') ElMessage.error(error.message || '删除失败')
  }
}

async function openTopics() {
  topics.visible = true
  await loadTopics()
}

async function loadTopics() {
  try {
    const list = await get('/admin/community/topics')
    topics.list = Array.isArray(list) ? list : []
  } catch (error) {
    topics.list = []
    ElMessage.error(error.message || '话题加载失败')
  }
}

async function createTopic() {
  const name = topics.draftName.trim()
  if (!name) {
    ElMessage.warning('请填写话题名称')
    return
  }
  topics.creating = true
  try {
    await post('/admin/community/topics', { name, sortOrder: Number(topics.draftSort) || 0, isEnabled: true })
    ElMessage.success('话题已新增')
    topics.draftName = ''
    topics.draftSort = 0
    await loadTopics()
  } catch (error) {
    ElMessage.error(error.message || '新增失败')
  } finally {
    topics.creating = false
  }
}

async function saveTopic(item) {
  topics.savingId = item.id
  try {
    await post(`/admin/community/topics/${item.id}`, {
      name: item.name,
      sortOrder: Number(item.sortOrder) || 0,
      isEnabled: item.isEnabled
    })
    ElMessage.success('话题已保存')
    await loadTopics()
  } catch (error) {
    ElMessage.error(error.message || '保存失败')
  } finally {
    topics.savingId = ''
  }
}

async function removeTopic(item) {
  try {
    await ElMessageBox.confirm(`确定删除话题「${item.name}」吗？`, '删除话题', { type: 'warning' })
    await del(`/admin/community/topics/${item.id}`)
    ElMessage.success('话题已删除')
    await loadTopics()
  } catch (error) {
    if (error !== 'cancel') ElMessage.error(error.message || '删除失败')
  }
}

onMounted(load)
</script>

<style scoped>
.post-cell { display: flex; flex-direction: column; gap: 4px; }
.post-cell-title { display: flex; align-items: center; gap: 6px; }
.post-cell small { color: #8b969f; font-size: 12px; line-height: 1.5; }
.author-cell { display: flex; align-items: center; gap: 8px; }

.detail-loading { padding: 40px; color: #8b969f; text-align: center; }
.post-detail { display: flex; flex-direction: column; gap: 18px; }
.detail-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; }
.detail-head h3 { margin: 0 0 6px; font-size: 17px; }
.detail-head p { margin: 0; color: #8b969f; font-size: 12px; }
.detail-summary-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; padding: 12px 14px; background: #f7f9fa; border-radius: 10px; }
.detail-summary-grid small { display: block; margin-bottom: 4px; color: #8b969f; font-size: 12px; }
.detail-summary-grid strong { font-size: 13px; }
.detail-note { padding: 10px 14px; background: #fdf4e8; border-radius: 10px; }
.detail-note small { color: #a8651a; font-size: 12px; }
.detail-note p { margin: 4px 0 0; color: #7a5217; font-size: 13px; }
.detail-block h4 { margin: 0 0 8px; font-size: 13px; color: #5f6b72; }
.detail-content { margin: 0; color: #303133; font-size: 14px; line-height: 1.75; white-space: pre-wrap; }
.detail-images { display: flex; flex-wrap: wrap; gap: 8px; }
.detail-image { width: 96px; height: 96px; border-radius: 8px; border: 1px solid #eef2f3; }
.detail-empty { color: #a8b3b8; font-size: 13px; }
.detail-comments { display: flex; flex-direction: column; gap: 12px; }
.detail-comment { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; padding-bottom: 10px; border-bottom: 1px dashed #eef2f3; }
.detail-comment-main strong { font-size: 13px; }
.detail-comment-main small { margin-left: 8px; color: #a8b3b8; font-size: 11px; }
.detail-comment-main p { margin: 4px 0 0; color: #4a565d; font-size: 13px; line-height: 1.6; }
.detail-footer { display: flex; gap: 10px; padding-top: 8px; border-top: 1px solid #f0f3f4; }

.topic-editor { display: flex; flex-direction: column; gap: 10px; }
.topic-row { display: grid; grid-template-columns: 1.6fr .8fr .6fr .8fr 1fr; gap: 10px; align-items: center; }
.topic-row-head { color: #8b969f; font-size: 12px; }
.topic-row-new { padding-top: 12px; border-top: 1px dashed #e6ebed; }
.row-actions { display: flex; gap: 6px; }
</style>
