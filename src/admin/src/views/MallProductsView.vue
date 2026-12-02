<template>
  <div class="view-stack compact-view">
    <section class="page-heading">
      <div>
        <p>维护商城商品、规格与库存。商品一旦产生订单只能下架，不能删除。</p>
      </div>
      <div class="heading-actions">
        <el-button :icon="Refresh" :loading="loading" @click="load">刷新</el-button>
        <el-button :icon="Files" @click="openCategories">分类管理</el-button>
        <el-button type="primary" :icon="Plus" @click="openCreate">新增商品</el-button>
      </div>
    </section>

    <el-card class="panel-card list-card" shadow="never">
      <el-alert v-if="loadError" class="member-source-alert" :title="`商品接口请求失败：${loadError}`" type="error" :closable="false" show-icon />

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
          <el-button type="success" plain :disabled="!selected.length" @click="batchStatus('Active')">批量上架</el-button>
          <el-button type="warning" plain :disabled="!selected.length" @click="batchStatus('Offline')">批量下架</el-button>
          <el-button type="danger" plain :disabled="selected.length !== 1" @click="removeRow(selected[0])">删除</el-button>
        </div>
        <div class="toolbar-right">
          <el-select v-model="filters.categoryId" clearable placeholder="全部分类" class="toolbar-select" @change="reload">
            <el-option v-for="item in categories" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-select v-model="filters.stockState" clearable placeholder="全部库存" class="toolbar-select" @change="reload">
            <el-option label="库存预警（≤10）" value="low" />
            <el-option label="已售罄" value="soldOut" />
          </el-select>
          <el-input v-model="keyword" class="table-search" clearable placeholder="搜索商品名称" :prefix-icon="Search" @keyup.enter="reload" @clear="reload" />
          <el-button :icon="Search" title="搜索" @click="reload" />
        </div>
      </div>

      <el-table
        v-loading="loading"
        :data="rows"
        class="clean-table admin-data-table"
        row-key="id"
        empty-text="暂无商品，点右上角「新增商品」开始上架"
        @selection-change="selected = $event"
      >
        <el-table-column type="selection" width="48" fixed="left" />
        <el-table-column label="商品" min-width="300">
          <template #default="{ row }">
            <div class="user-cell">
              <el-image v-if="row.coverImage" class="table-thumb" :src="assetUrl(row.coverImage)" fit="cover" :preview-src-list="[assetUrl(row.coverImage)]" preview-teleported>
                <template #error><span class="table-image-placeholder"><el-icon><Picture /></el-icon></span></template>
              </el-image>
              <span v-else class="table-image-placeholder"><el-icon><Picture /></el-icon></span>
              <div>
                <strong>{{ row.name }}</strong>
                <small>{{ row.subtitle || `${(row.skus || []).length} 个规格` }}</small>
              </div>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="分类" width="130">
          <template #default="{ row }">{{ row.categoryName || '-' }}</template>
        </el-table-column>
        <el-table-column label="售价" width="150">
          <template #default="{ row }">
            <div class="price-cell">
              <strong class="price-text">¥{{ Number(row.price).toFixed(2) }}</strong>
              <small v-if="row.originalPrice">¥{{ Number(row.originalPrice).toFixed(2) }}</small>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="库存" width="110">
          <template #default="{ row }">
            <span :class="stockClass(row.stock)">{{ row.stock }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="sales" label="销量" width="90" />
        <el-table-column label="排序" width="80">
          <template #default="{ row }">{{ row.sortOrder ?? 0 }}</template>
        </el-table-column>
        <el-table-column label="状态" width="110">
          <template #default="{ row }">
            <el-tag :type="statusTone(row.status)" effect="light">{{ statusLabel(row.status) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="220" fixed="right">
          <template #default="{ row }">
            <el-button type="primary" link @click="openEdit(row)">编辑</el-button>
            <el-button type="primary" link @click="toggleStatus(row)">{{ row.status === 'Active' ? '下架' : '上架' }}</el-button>
            <el-button type="primary" link @click="copyRow(row)">复制</el-button>
            <el-button type="danger" link @click="removeRow(row)">删除</el-button>
          </template>
        </el-table-column>
      </el-table>

      <div class="list-footer">
        <span>共 {{ total }} 件商品</span>
        <AdminPager v-model:current-page="page" v-model:page-size="pageSize" :page-sizes="[10, 20, 50]" :total="total" />
      </div>
    </el-card>

    <el-dialog v-model="dialog.visible" :title="dialog.mode === 'create' ? '新增商品' : '编辑商品'" width="860px" destroy-on-close top="6vh">
      <el-form ref="formRef" :model="form" :rules="formRules" label-width="98px" class="dialog-form">
        <div class="form-grid">
          <el-form-item label="商品名称" prop="name">
            <el-input v-model="form.name" maxlength="60" show-word-limit placeholder="例如：民宿同款香薰礼盒" />
          </el-form-item>
          <el-form-item label="商品分类" prop="categoryId">
            <el-select v-model="form.categoryId" placeholder="请选择分类" style="width: 100%">
              <el-option v-for="item in categories" :key="item.id" :label="item.name" :value="item.id" />
            </el-select>
          </el-form-item>
          <el-form-item label="副标题">
            <el-input v-model="form.subtitle" maxlength="80" placeholder="一句话卖点，可留空" />
          </el-form-item>
          <el-form-item label="排序">
            <el-input-number v-model="form.sortOrder" :min="0" :max="9999" controls-position="right" style="width: 100%" />
          </el-form-item>
        </div>

        <el-form-item label="商品主图">
          <div class="image-upload-control">
            <el-image v-if="form.coverImage" class="image-upload-preview" :src="assetUrl(form.coverImage)" fit="cover" :preview-src-list="[assetUrl(form.coverImage)]" preview-teleported />
            <div class="image-upload-actions">
              <el-upload :show-file-list="false" :http-request="uploadCover" accept="image/*" :disabled="uploading">
                <el-button type="primary" plain :icon="Upload" :loading="uploading">上传主图</el-button>
              </el-upload>
              <el-button v-if="form.coverImage" link type="danger" @click="form.coverImage = ''">清除</el-button>
              <span class="form-hint">建议 1:1 正方形，主图会用于列表和详情首屏</span>
            </div>
          </div>
        </el-form-item>

        <el-form-item label="规格 SKU">
          <div class="sku-editor">
            <div v-for="(sku, index) in form.skus" :key="index" class="sku-row">
              <el-input v-model="sku.name" placeholder="规格名，如 三支装" class="sku-name" />
              <el-input-number v-model="sku.price" :min="0.01" :precision="2" :controls="false" placeholder="售价" class="sku-number" />
              <el-input-number v-model="sku.originalPrice" :min="0" :precision="2" :controls="false" placeholder="划线价" class="sku-number" />
              <el-input-number v-model="sku.stock" :min="0" :precision="0" :controls="false" placeholder="库存" class="sku-number" />
              <el-checkbox v-model="sku.isEnabled">启用</el-checkbox>
              <el-button link type="danger" :disabled="form.skus.length <= 1" @click="form.skus.splice(index, 1)">删除</el-button>
            </div>
            <el-button type="primary" plain :icon="Plus" size="small" @click="addSku">添加规格</el-button>
          </div>
        </el-form-item>

        <el-form-item label="商品详情">
          <RichTextEditor v-model="form.detailHtml" :min-height="240" placeholder="在这里填写商品图文详情，可直接插入图片并输入文字" />
        </el-form-item>

        <div class="form-grid">
          <el-form-item label="状态">
            <el-select v-model="form.status" style="width: 100%">
              <el-option label="在售" value="Active" />
              <el-option label="已下架" value="Offline" />
              <el-option label="草稿" value="Draft" />
            </el-select>
          </el-form-item>
          <el-form-item label="当前总库存">
            <span class="form-hint">由各规格库存自动汇总：{{ totalStock }} 件</span>
          </el-form-item>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="dialog.visible = false">取消</el-button>
        <el-button type="primary" :loading="dialog.saving" @click="save">保存商品</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="categoryDialog.visible" title="商品分类管理" width="620px" destroy-on-close>
      <div class="category-editor">
        <div class="category-row category-row-head">
          <span>分类名称</span><span>排序</span><span>商品数</span><span>操作</span>
        </div>
        <div v-for="item in categoryDialog.list" :key="item.id" class="category-row">
          <el-input v-model="item.name" maxlength="20" />
          <el-input-number v-model="item.sortOrder" :min="0" :max="999" :controls="false" />
          <span>{{ item.productCount }}</span>
          <div class="row-actions">
            <el-button type="primary" link :loading="categoryDialog.savingId === item.id" @click="saveCategory(item)">保存</el-button>
            <el-button type="danger" link :disabled="item.productCount > 0" @click="removeCategory(item)">删除</el-button>
          </div>
        </div>
        <div class="category-row category-row-new">
          <el-input v-model="categoryDialog.draftName" maxlength="20" placeholder="新增分类名称" />
          <el-input-number v-model="categoryDialog.draftSort" :min="0" :max="999" :controls="false" />
          <span>-</span>
          <el-button type="primary" plain :loading="categoryDialog.creating" @click="createCategory">添加</el-button>
        </div>
        <p class="form-hint">分类下还有商品时不能删除，需要先把商品移到其他分类。</p>
      </div>
      <template #footer><el-button @click="categoryDialog.visible = false">关闭</el-button></template>
    </el-dialog>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { Delete, Files, Picture, Plus, Refresh, Search, Upload } from '@element-plus/icons-vue'
import { assetUrl, del, get, post, uploadFile } from '../api'
import AdminPager from '../components/AdminPager.vue'
import RichTextEditor from '../components/RichTextEditor.vue'
import { normalizeRichHtml } from '../utils/rich-text'

const statusTabs = [
  { key: '', label: '全部' },
  { key: 'Active', label: '在售' },
  { key: 'Offline', label: '已下架' },
  { key: 'Draft', label: '草稿' }
]

const rows = ref([])
const total = ref(0)
const loading = ref(false)
const loadError = ref('')
const activeStatus = ref('')
const keyword = ref('')
const page = ref(1)
const pageSize = ref(10)
const selected = ref([])
const categories = ref([])
const uploading = ref(false)

const filters = reactive({ categoryId: '', stockState: '' })
const dialog = reactive({ visible: false, mode: 'create', saving: false })
const formRef = ref()
const form = reactive(emptyForm())
const formRules = {
  name: [{ required: true, message: '请输入商品名称', trigger: 'blur' }],
  categoryId: [{ required: true, message: '请选择商品分类', trigger: 'change' }]
}
const categoryDialog = reactive({ visible: false, list: [], draftName: '', draftSort: 0, creating: false, savingId: '' })

const totalStock = computed(() => form.skus.reduce((sum, item) => sum + (Number(item.stock) || 0), 0))

function emptyForm() {
  return {
    id: '',
    name: '',
    subtitle: '',
    categoryId: '',
    coverImage: '',
    detailHtml: '',
    status: 'Active',
    sortOrder: 0,
    skus: [{ id: null, name: '', price: 0, originalPrice: null, stock: 0, isEnabled: true }]
  }
}

function addSku() {
  form.skus.push({ id: null, name: '', price: 0, originalPrice: null, stock: 0, isEnabled: true })
}

function statusLabel(value) {
  return ({ Active: '在售', Offline: '已下架', Draft: '草稿' })[value] || value || '-'
}
function statusTone(value) {
  return ({ Active: 'success', Offline: 'info', Draft: 'warning' })[value] || 'info'
}
function stockClass(stock) {
  if (Number(stock) <= 0) return 'danger-text'
  if (Number(stock) <= 10) return 'warning-text'
  return ''
}

async function loadCategories() {
  try {
    const data = await get('/admin/mall/categories')
    categories.value = Array.isArray(data) ? data : []
  } catch (error) {
    categories.value = []
    ElMessage.error(error.message || '分类加载失败')
  }
}

async function load() {
  loading.value = true
  loadError.value = ''
  try {
    const query = new URLSearchParams({
      page: String(page.value),
      pageSize: String(pageSize.value)
    })
    if (activeStatus.value) query.set('status', activeStatus.value)
    if (keyword.value.trim()) query.set('keyword', keyword.value.trim())
    if (filters.categoryId) query.set('categoryId', filters.categoryId)
    if (filters.stockState) query.set('stockState', filters.stockState)
    const data = await get(`/admin/mall/products?${query.toString()}`)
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

function openCreate() {
  Object.assign(form, emptyForm())
  if (categories.value.length) form.categoryId = categories.value[0].id
  dialog.mode = 'create'
  dialog.visible = true
}

function openEdit(row) {
  Object.assign(form, {
    id: row.id,
    name: row.name,
    subtitle: row.subtitle || '',
    categoryId: row.categoryId,
    coverImage: row.coverImage || '',
    detailHtml: row.detailHtml || '',
    status: row.status,
    sortOrder: row.sortOrder ?? 0,
    skus: (row.skus || []).map((sku) => ({
      id: sku.id,
      name: sku.name,
      price: Number(sku.price),
      originalPrice: sku.originalPrice == null ? null : Number(sku.originalPrice),
      stock: Number(sku.stock),
      isEnabled: sku.isEnabled !== false
    }))
  })
  if (!form.skus.length) addSku()
  dialog.mode = 'edit'
  dialog.visible = true
}

async function uploadCover(options) {
  uploading.value = true
  try {
    const result = await uploadFile('/admin/uploads/carousel', options.file)
    form.coverImage = result?.url || ''
    options.onSuccess?.(result)
    ElMessage.success('主图已上传')
  } catch (error) {
    options.onError?.(error)
    ElMessage.error(error.message || '图片上传失败')
  } finally {
    uploading.value = false
  }
}

async function save() {
  const valid = await formRef.value?.validate().catch(() => false)
  if (!valid) return
  const skus = form.skus.filter((item) => String(item.name || '').trim())
  if (!skus.length) return ElMessage.warning('至少填写一个规格')
  if (skus.some((item) => !(Number(item.price) > 0))) return ElMessage.warning('规格价格需要大于 0')

  dialog.saving = true
  try {
    await post('/admin/mall/products', {
      id: form.id || null,
      categoryId: form.categoryId,
      name: form.name.trim(),
      subtitle: form.subtitle.trim(),
      coverImage: form.coverImage,
      // 富文本编辑器产出的是带标签的 HTML，提交前再洗一遍：只留小程序 rich-text 认的标签与内联样式。
      detailHtml: normalizeRichHtml(form.detailHtml),
      status: form.status,
      sortOrder: Number(form.sortOrder) || 0,
      skus: skus.map((item) => ({
        id: item.id || null,
        name: item.name.trim(),
        price: Number(item.price),
        originalPrice: item.originalPrice == null ? null : Number(item.originalPrice),
        stock: Number(item.stock) || 0,
        isEnabled: item.isEnabled !== false
      }))
    })
    dialog.visible = false
    ElMessage.success('商品已保存')
    await load()
  } catch (error) {
    ElMessage.error(error.message || '保存失败')
  } finally {
    dialog.saving = false
  }
}

async function toggleStatus(row) {
  const next = row.status === 'Active' ? 'Offline' : 'Active'
  try {
    await post(`/admin/mall/products/${row.id}/status`, { status: next })
    row.status = next
    ElMessage.success(next === 'Active' ? '商品已上架' : '商品已下架')
  } catch (error) {
    ElMessage.error(error.message || '状态更新失败')
  }
}

async function batchStatus(status) {
  if (!selected.value.length) return
  try {
    await post('/admin/mall/products/batch-status', {
      ids: selected.value.map((row) => row.id),
      status
    })
    ElMessage.success(`已${status === 'Active' ? '上架' : '下架'} ${selected.value.length} 件商品`)
    selected.value = []
    await load()
  } catch (error) {
    ElMessage.error(error.message || '批量操作失败')
  }
}

async function copyRow(row) {
  try {
    await post(`/admin/mall/products/${row.id}/copy`, {})
    ElMessage.success('已复制为草稿，可在列表里继续编辑')
    await load()
  } catch (error) {
    ElMessage.error(error.message || '复制失败')
  }
}

async function removeRow(row) {
  if (!row) return
  try {
    await ElMessageBox.confirm(
      `确定删除「${row.name}」吗？已产生订单的商品只能下架，删除会被拒绝。`,
      '删除确认',
      { type: 'warning' }
    )
    await del(`/admin/mall/products/${row.id}`)
    ElMessage.success('商品已删除')
    await load()
  } catch (error) {
    if (error !== 'cancel') ElMessage.error(error.message || '删除失败')
  }
}

async function openCategories() {
  categoryDialog.visible = true
  categoryDialog.draftName = ''
  categoryDialog.draftSort = categories.value.length
  try {
    const data = await get('/admin/mall/categories')
    categoryDialog.list = (Array.isArray(data) ? data : []).map((item) => ({ ...item }))
  } catch (error) {
    categoryDialog.list = []
    ElMessage.error(error.message || '分类加载失败')
  }
}

async function saveCategory(item) {
  if (!String(item.name || '').trim()) return ElMessage.warning('分类名称不能为空')
  categoryDialog.savingId = item.id
  try {
    await post('/admin/mall/categories', {
      id: item.id,
      name: item.name.trim(),
      sortOrder: Number(item.sortOrder) || 0,
      isEnabled: item.isEnabled !== false
    })
    ElMessage.success('分类已保存')
    await loadCategories()
    await load()
  } catch (error) {
    ElMessage.error(error.message || '保存失败')
  } finally {
    categoryDialog.savingId = ''
  }
}

async function createCategory() {
  const name = categoryDialog.draftName.trim()
  if (!name) return ElMessage.warning('请输入分类名称')
  categoryDialog.creating = true
  try {
    await post('/admin/mall/categories', {
      id: null,
      name,
      sortOrder: Number(categoryDialog.draftSort) || 0,
      isEnabled: true
    })
    categoryDialog.draftName = ''
    categoryDialog.draftSort += 1
    ElMessage.success('分类已添加')
    await openCategories()
    await loadCategories()
  } catch (error) {
    ElMessage.error(error.message || '添加失败')
  } finally {
    categoryDialog.creating = false
  }
}

async function removeCategory(item) {
  try {
    await ElMessageBox.confirm(`确定删除分类「${item.name}」吗？`, '删除确认', { type: 'warning' })
    await del(`/admin/mall/categories/${item.id}`)
    ElMessage.success('分类已删除')
    await openCategories()
    await loadCategories()
  } catch (error) {
    if (error !== 'cancel') ElMessage.error(error.message || '删除失败')
  }
}

onMounted(async () => {
  await loadCategories()
  await load()
})
</script>

<style scoped>
.price-cell { display: flex; flex-direction: column; line-height: 1.4; }
.price-cell small { color: #a8b3b8; text-decoration: line-through; }
.toolbar-select { width: 150px; }
.sku-editor { display: flex; flex-direction: column; gap: 10px; width: 100%; }
.sku-row { display: flex; align-items: center; gap: 10px; }
.sku-name { flex: 1.4; }
.sku-number { flex: 1; }
.image-upload-control { display: flex; gap: 16px; align-items: flex-start; }
.image-upload-preview { width: 112px; height: 112px; border-radius: 10px; border: 1px solid #e6ebed; }
.image-upload-actions { display: flex; flex-direction: column; gap: 8px; align-items: flex-start; }
.category-editor { display: flex; flex-direction: column; gap: 10px; }
.category-row { display: grid; grid-template-columns: 1.6fr .8fr .6fr 1fr; gap: 10px; align-items: center; }
.category-row-head { color: #8b969f; font-size: 12px; }
.category-row-new { border-top: 1px dashed #e6ebed; padding-top: 12px; }
.warning-text { color: #c07a1e; font-weight: 600; }
</style>
