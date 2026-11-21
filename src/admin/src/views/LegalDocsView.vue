<template>
  <div class="view-stack compact-view legal-view">
    <section class="page-heading">
      <div>
        <p>维护小程序《用户协议》《隐私政策》《第三方服务与会员注册条款》的正文，保存后立即生效，无需重新发布小程序。</p>
      </div>
      <div class="heading-actions">
        <el-button :icon="Refresh" :loading="loading" @click="load">刷新</el-button>
        <el-button :icon="RefreshLeft" :disabled="!dirty || saving" @click="reset">撤销修改</el-button>
        <el-button type="primary" :icon="Check" :loading="saving" :disabled="loading || !pageContent" @click="save">保存并发布</el-button>
      </div>
    </section>

    <el-alert
      v-if="loadError"
      :title="loadError"
      type="error"
      :closable="false"
      show-icon
    >
      <el-button type="primary" link @click="load">重新加载</el-button>
    </el-alert>

    <div class="legal-layout">
      <el-card class="panel-card legal-nav" shadow="never">
        <div class="legal-nav-head">
          <strong>条款目录</strong>
          <span>{{ docTabs.length }} 篇</span>
        </div>
        <button
          v-for="doc in docTabs"
          :key="doc.key"
          type="button"
          class="legal-nav-item"
          :class="{ active: activeKey === doc.key }"
          @click="activeKey = doc.key"
        >
          <strong>{{ doc.label || '未命名条款' }}</strong>
          <small>{{ doc.title || '暂无正文标题' }}</small>
          <em>{{ doc.updatedAt || '未设置更新日期' }}</em>
        </button>
        <div v-if="!docTabs.length && !loading" class="legal-nav-empty">暂未读取到条款，请先点击刷新。</div>
        <div class="legal-nav-tip">
          <el-icon><InfoFilled /></el-icon>
          <span>小程序端读取 /pages/rule，登录页点击协议名称会跳到对应条款。</span>
        </div>
      </el-card>

      <el-card v-loading="loading" class="panel-card legal-editor" shadow="never">
        <template v-if="activeDraft">
          <div class="legal-editor-head">
            <div>
              <h3>{{ activeDraft.label || '未命名条款' }}</h3>
              <p>选项卡标识：<code>{{ activeDraft.key }}</code>　小程序入口：<code>/pages/rule?tab={{ activeDraft.key }}</code></p>
            </div>
            <el-tag v-if="savedAtLabel" size="small" type="info" effect="plain">最近保存 {{ savedAtLabel }}</el-tag>
          </div>

          <el-form label-position="top" class="legal-form">
            <div class="legal-form-grid">
              <el-form-item label="条款名称（选项卡展示）">
                <el-input v-model="activeDraft.label" maxlength="20" show-word-limit placeholder="例如：会员注册条款" />
              </el-form-item>
              <el-form-item label="更新时间">
                <el-input v-model="activeDraft.updatedAt" maxlength="30" placeholder="例如：2026年09月30日" />
              </el-form-item>
            </div>
            <el-form-item label="正文标题">
              <el-input v-model="activeDraft.title" maxlength="60" show-word-limit placeholder="一句话说明这篇条款解决什么问题" />
            </el-form-item>
            <el-form-item label="眉题（正文上方的小字）">
              <el-input v-model="activeDraft.kicker" maxlength="40" placeholder="例如：择居青旅用户协议" />
            </el-form-item>

            <el-form-item label="正文内容">
              <div class="legal-body-grid">
                <el-input
                  v-model="activeDraft.text"
                  type="textarea"
                  :rows="20"
                  resize="vertical"
                  placeholder="每行一段；以 ## 开头表示小标题；[[权限清单]] 为系统模块，保持原样即可"
                />
                <div class="legal-preview">
                  <div class="legal-preview-head">预览</div>
                  <div class="legal-preview-body">
                    <span class="preview-kicker">{{ activeDraft.kicker || '条款眉题' }}</span>
                    <span class="preview-updated">更新日期：{{ activeDraft.updatedAt || '--' }}</span>
                    <strong class="preview-title">{{ activeDraft.title || '正文标题' }}</strong>
                    <template v-for="(block, index) in previewBlocks" :key="index">
                      <span v-if="block.type === 'heading'" class="preview-heading">{{ block.text }}</span>
                      <span v-else-if="block.type === 'permissions'" class="preview-module">权限清单（{{ activeTabPermissions.length }} 项）</span>
                      <span v-else class="preview-paragraph">{{ block.text }}</span>
                    </template>
                  </div>
                </div>
              </div>
            </el-form-item>
          </el-form>
        </template>
        <el-empty v-else-if="!loading" description="暂无可编辑的条款" :image-size="70" />
      </el-card>
    </div>

    <el-card class="panel-card legal-meta" shadow="never">
      <template #header>
        <div class="legal-meta-head">
          <div>
            <strong>页面信息</strong>
            <span>展示在“规则与政策”页面顶部的说明卡片，三篇条款共用。</span>
          </div>
          <el-button text :icon="pageMetaOpen ? ArrowUp : ArrowDown" @click="pageMetaOpen = !pageMetaOpen">
            {{ pageMetaOpen ? '收起' : '展开' }}
          </el-button>
        </div>
      </template>
      <el-form v-show="pageMetaOpen" label-position="top" class="legal-form">
        <div class="legal-form-grid">
          <el-form-item label="页面副标题">
            <el-input v-model="pageMeta.subtitle" maxlength="40" placeholder="例如：择居青旅服务条款" />
          </el-form-item>
          <el-form-item label="合规标识（顶部小标签）">
            <el-input v-model="pageMeta.kicker" maxlength="40" placeholder="例如：合规与数字隐私标准" />
          </el-form-item>
          <el-form-item label="版本更新日期">
            <el-input v-model="pageMeta.version" maxlength="30" placeholder="例如：2026年09月30日" />
          </el-form-item>
          <el-form-item label="正式生效日期">
            <el-input v-model="pageMeta.effectiveAt" maxlength="30" placeholder="例如：2026年10月01日" />
          </el-form-item>
        </div>
        <el-form-item label="页面说明">
          <el-input v-model="pageMeta.summary" type="textarea" :rows="2" maxlength="160" show-word-limit placeholder="一句话说明平台如何处理隐私与合规" />
        </el-form-item>
      </el-form>
    </el-card>
  </div>
</template>

<script setup>
import { computed, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { ArrowDown, ArrowUp, Check, InfoFilled, Refresh, RefreshLeft } from '@element-plus/icons-vue'
import { get, put } from '../api'

const PAGE_KEY = 'rule'
// 登录页只关心这三篇；sdk（权限与第三方 SDK）选项卡仍然保留，保存时原样带回。
const LEGAL_KEYS = ['service', 'privacy', 'membership']
const DEFAULT_LABELS = { service: '用户协议', privacy: '隐私政策', membership: '会员注册条款' }
// 要点卡片已下线，老数据里残留的占位行在保存时自动丢弃。
const LEGACY_HIGHLIGHTS_MARKER = '[[要点卡片]]'
const PERMISSIONS_MARKER = '[[权限清单]]'

const loading = ref(false)
const saving = ref(false)
const loadError = ref('')
const savedAt = ref('')
const pageContent = ref(null)
const activeKey = ref(LEGAL_KEYS[0])
const pageMetaOpen = ref(false)
const drafts = reactive({})
const pageMeta = reactive({ subtitle: '', kicker: '', summary: '', version: '', effectiveAt: '' })

const savedAtLabel = computed(() => {
  if (!savedAt.value) return ''
  const date = new Date(savedAt.value)
  if (Number.isNaN(date.getTime())) return ''
  return date.toLocaleString('zh-CN', { month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' })
})

const docTabs = computed(() => LEGAL_KEYS.map((key) => drafts[key]).filter(Boolean))
const activeDraft = computed(() => drafts[activeKey.value] || null)
const activeOriginTab = computed(() => findTab(activeKey.value))
const activeTabPermissions = computed(() => activeOriginTab.value?.permissions || [])
const previewBlocks = computed(() => (activeDraft.value ? textToBlocks(activeDraft.value.text) : []))
const dirty = computed(() => Boolean(pageContent.value) && buildPayloadJson() !== snapshotJson.value)
const snapshotJson = ref('')

function findTab(key) {
  const tabs = pageContent.value?.tabs || []
  return tabs.find((tab) => tab.key === key) || null
}

// 正文在输入框里用极简格式表达：## 小标题，其余每行一段，权限模块用固定标记占位。
// 要点卡片模块已下线，历史数据里的 highlights 块直接跳过，保存后自然清理。
function blocksToText(blocks = []) {
  return blocks
    .filter((block) => block.type !== 'highlights')
    .map((block) => {
      if (block.type === 'heading') return `## ${block.text || ''}`
      if (block.type === 'permissions') return PERMISSIONS_MARKER
      return block.text || ''
    })
    .join('\n\n')
}

// 权限模块要保留原有属性，按类型排队复用。
function textToBlocks(text, originBlocks = []) {
  const permissionsQueue = originBlocks.filter((block) => block.type === 'permissions').map((block) => ({ ...block }))
  return String(text || '')
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter((line) => line.length > 0 && line !== LEGACY_HIGHLIGHTS_MARKER)
    .map((line) => {
      if (line.startsWith('#')) {
        return { type: 'heading', text: line.replace(/^#+\s*/, '') }
      }
      if (line === PERMISSIONS_MARKER) return permissionsQueue.shift() || { type: 'permissions' }
      return { type: 'paragraph', text: line }
    })
}

function stripDatePrefix(value) {
  return String(value || '').replace(/^更新日期[:：]\s*/, '')
}

function fillDrafts(content) {
  Object.keys(drafts).forEach((key) => delete drafts[key])
  ;(content.tabs || []).forEach((tab) => {
    if (!LEGAL_KEYS.includes(tab.key)) return
    drafts[tab.key] = {
      key: tab.key,
      label: tab.label || '',
      kicker: tab.kicker || '',
      title: tab.title || '',
      updatedAt: stripDatePrefix(tab.updatedAt),
      text: blocksToText(tab.blocks || [])
    }
  })
  // 老库可能还没有“会员注册条款”选项卡，补一个空稿，保存时会自动创建。
  LEGAL_KEYS.forEach((key) => {
    if (drafts[key]) return
    drafts[key] = {
      key,
      label: DEFAULT_LABELS[key] || '',
      kicker: '',
      title: '',
      updatedAt: '',
      text: ''
    }
  })
  if (!drafts[activeKey.value]) activeKey.value = docTabs.value[0]?.key || LEGAL_KEYS[0]
  pageMeta.subtitle = content.subtitle || ''
  pageMeta.kicker = content.kicker || ''
  pageMeta.summary = content.summary || ''
  pageMeta.version = content.version || ''
  pageMeta.effectiveAt = content.effectiveAt || ''
}

// 以服务端内容为底稿合并草稿，未在这三篇里的选项卡（如权限与 SDK）原样保留。
function buildPayload() {
  const content = JSON.parse(JSON.stringify(pageContent.value || {}))
  content.subtitle = pageMeta.subtitle
  content.kicker = pageMeta.kicker
  content.summary = pageMeta.summary
  content.version = pageMeta.version
  content.effectiveAt = pageMeta.effectiveAt
  const tabs = content.tabs || []
  content.tabs = tabs.map((tab) => {
    const draft = drafts[tab.key]
    if (!draft) return tab
    return applyDraftToTab(tab, draft)
  })
  // 草稿里有、服务端没有的条款，保存时补建选项卡。
  LEGAL_KEYS.forEach((key) => {
    if (tabs.some((tab) => tab.key === key)) return
    const draft = drafts[key]
    if (!draft) return
    content.tabs.push(applyDraftToTab({ key, label: draft.label, blocks: [], highlights: [], permissions: [] }, draft))
  })
  return content
}

function applyDraftToTab(tab, draft) {
  return {
    ...tab,
    key: tab.key || draft.key,
    label: draft.label,
    kicker: draft.kicker,
    title: draft.title,
    updatedAt: draft.updatedAt ? `更新日期：${draft.updatedAt}` : '',
    blocks: textToBlocks(draft.text, tab.blocks || [])
  }
}

function buildPayloadJson() {
  try {
    return JSON.stringify(buildPayload())
  } catch {
    return ''
  }
}

async function load({ silent = false } = {}) {
  loading.value = true
  loadError.value = ''
  try {
    const data = await get(`/admin/page-contents/${PAGE_KEY}`)
    pageContent.value = data?.content || null
    savedAt.value = data?.savedAt || ''
    if (!pageContent.value) {
      loadError.value = '未读取到协议内容，请确认后端已初始化 pages:rule 数据。'
      return
    }
    fillDrafts(pageContent.value)
    snapshotJson.value = buildPayloadJson()
    if (!silent) ElMessage.success('协议内容已同步')
  } catch (error) {
    loadError.value = error.message || '协议内容加载失败'
  } finally {
    loading.value = false
  }
}

function reset() {
  if (!pageContent.value) return
  fillDrafts(pageContent.value)
  snapshotJson.value = buildPayloadJson()
  ElMessage.info('已恢复到上次保存的内容')
}

async function save() {
  if (!pageContent.value) return
  const emptyDoc = docTabs.value.find((doc) => !String(doc.text || '').trim() && !activeTabHasModule(doc.key))
  if (emptyDoc) {
    activeKey.value = emptyDoc.key
    ElMessage.warning(`《${emptyDoc.label || '未命名条款'}》的正文不能为空`)
    return
  }
  try {
    await ElMessageBox.confirm('保存后小程序端立即生效，确定发布这次修改吗？', '保存确认', { type: 'warning' })
  } catch {
    return
  }

  saving.value = true
  try {
    const payload = buildPayload()
    const data = await put(`/admin/page-contents/${PAGE_KEY}`, payload)
    pageContent.value = data?.content || payload
    savedAt.value = data?.savedAt || new Date().toISOString()
    fillDrafts(pageContent.value)
    snapshotJson.value = buildPayloadJson()
    ElMessage.success('协议条款已保存，小程序端已生效')
  } catch (error) {
    ElMessage.error(error.message || '保存失败')
  } finally {
    saving.value = false
  }
}

// 正文留空但存在权限清单模块（如「权限与SDK」）时不算空稿。
function activeTabHasModule(key) {
  const tab = findTab(key)
  if (!tab) return false
  return (tab.permissions?.length || 0) > 0
}

load({ silent: true })
</script>

<style scoped>
.legal-layout {
  display: grid;
  grid-template-columns: 264px minmax(0, 1fr);
  gap: 16px;
  align-items: start;
}

.legal-nav {
  padding: 4px;
}

.legal-nav-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 12px 12px 10px;
  color: var(--admin-text);
  font-size: 14px;
}

.legal-nav-head span {
  color: var(--admin-muted);
  font-size: 12px;
}

.legal-nav-item {
  display: flex;
  flex-direction: column;
  width: 100%;
  gap: 4px;
  padding: 12px;
  border: 0;
  border-radius: 10px;
  background: transparent;
  color: var(--admin-text);
  text-align: left;
  cursor: pointer;
  transition: background 0.18s ease;
}

.legal-nav-item:hover {
  background: var(--admin-surface-soft);
}

.legal-nav-item.active {
  background: var(--admin-primary-soft);
}

.legal-nav-item strong {
  font-size: 14px;
}

.legal-nav-item small {
  color: var(--admin-muted);
  font-size: 12px;
  line-height: 1.5;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.legal-nav-item em {
  color: #9db0b2;
  font-size: 11px;
  font-style: normal;
}

.legal-nav-empty {
  padding: 16px 12px;
  color: var(--admin-muted);
  font-size: 12px;
}

.legal-nav-tip {
  display: flex;
  gap: 6px;
  margin-top: 8px;
  padding: 10px 12px;
  border-top: 1px dashed var(--admin-border);
  color: var(--admin-muted);
  font-size: 12px;
  line-height: 1.6;
}

.legal-editor-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
  padding-bottom: 14px;
  border-bottom: 1px solid var(--admin-border);
}

.legal-editor-head h3 {
  margin: 0;
  color: var(--admin-text);
  font-size: 17px;
}

.legal-editor-head p {
  margin: 6px 0 0;
  color: var(--admin-muted);
  font-size: 12px;
}

.legal-editor-head code {
  padding: 1px 5px;
  border-radius: 4px;
  background: var(--admin-surface-soft);
  color: var(--admin-primary-dark);
  font-size: 12px;
}

.legal-form {
  margin-top: 16px;
}

.legal-form-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 0 16px;
}

.legal-body-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.15fr) minmax(0, 1fr);
  gap: 14px;
  width: 100%;
}

.legal-preview {
  display: flex;
  flex-direction: column;
  min-height: 220px;
  max-height: 520px;
  border: 1px solid var(--admin-border);
  border-radius: 10px;
  background: var(--admin-surface-soft);
  overflow: hidden;
}

.legal-preview-head {
  padding: 8px 12px;
  border-bottom: 1px solid var(--admin-border);
  color: var(--admin-muted);
  font-size: 12px;
}

.legal-preview-body {
  display: flex;
  flex-direction: column;
  gap: 10px;
  padding: 14px;
  overflow-y: auto;
}

.preview-kicker {
  color: var(--admin-primary-dark);
  font-size: 12px;
  font-weight: 600;
  letter-spacing: 1px;
}

.preview-updated {
  margin-top: -6px;
  color: var(--admin-muted);
  font-size: 11px;
}

.preview-title {
  color: var(--admin-text);
  font-size: 16px;
  line-height: 1.4;
}

.preview-heading {
  margin-top: 4px;
  color: var(--admin-text);
  font-size: 14px;
  font-weight: 600;
}

.preview-paragraph {
  color: #40585b;
  font-size: 13px;
  line-height: 1.75;
}

.preview-module {
  padding: 8px 10px;
  border: 1px dashed var(--admin-border);
  border-radius: 8px;
  background: #ffffff;
  color: var(--admin-muted);
  font-size: 12px;
}

.legal-meta-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.legal-meta-head div {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.legal-meta-head strong {
  color: var(--admin-text);
  font-size: 14px;
}

.legal-meta-head span {
  color: var(--admin-muted);
  font-size: 12px;
}

@media (max-width: 1180px) {
  .legal-layout {
    grid-template-columns: minmax(0, 1fr);
  }

  .legal-body-grid {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
