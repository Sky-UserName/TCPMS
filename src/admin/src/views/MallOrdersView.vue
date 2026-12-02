<template>
  <div class="view-stack compact-view">
    <section class="page-heading">
      <div>
        <p>处理商城订单：发货、改价、关闭。订单数据与用户端「商城订单」实时一致。</p>
      </div>
      <div class="heading-actions">
        <el-button :icon="Refresh" :loading="loading" @click="load">刷新</el-button>
        <el-button :icon="Download" :loading="exporting" @click="exportCsv">导出 CSV</el-button>
      </div>
    </section>

    <el-card class="panel-card list-card" shadow="never">
      <el-alert v-if="loadError" class="member-source-alert" :title="`订单接口请求失败：${loadError}`" type="error" :closable="false" show-icon />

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
          <el-date-picker
            v-model="dateRange"
            type="daterange"
            value-format="YYYY-MM-DD"
            start-placeholder="下单开始"
            end-placeholder="下单结束"
            class="toolbar-date"
            @change="reload"
          />
          <el-input v-model="keyword" class="table-search" clearable placeholder="订单号 / 收货人 / 手机号" :prefix-icon="Search" @keyup.enter="reload" @clear="reload" />
          <el-button :icon="Search" title="搜索" @click="reload" />
        </div>
      </div>

      <el-table
        v-loading="loading"
        :data="rows"
        class="clean-table admin-data-table"
        row-key="id"
        empty-text="暂无订单"
      >
        <el-table-column label="订单" min-width="240">
          <template #default="{ row }">
            <div class="order-cell">
              <strong>{{ row.orderNumber }}</strong>
              <small>{{ formatDateTime(row.createdAt) }}</small>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="收货人" min-width="200">
          <template #default="{ row }">
            <div class="order-cell">
              <strong>{{ row.receiverName }}</strong>
              <small>{{ row.receiverPhone }} · {{ row.fullAddress }}</small>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="商品" min-width="220">
          <template #default="{ row }">
            <span class="table-sub">{{ itemSummary(row) }}</span>
          </template>
        </el-table-column>
        <el-table-column label="实付" width="120">
          <template #default="{ row }"><strong class="price-text">¥{{ Number(row.totalAmount).toFixed(2) }}</strong></template>
        </el-table-column>
        <el-table-column label="状态" width="110">
          <template #default="{ row }">
            <el-tag :type="statusTone(row.status)" effect="light">{{ row.statusLabel }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="物流" min-width="180">
          <template #default="{ row }">
            <span v-if="row.expressNumber">{{ row.expressCompany }} {{ row.expressNumber }}</span>
            <span v-else class="muted-text">未发货</span>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="240" fixed="right">
          <template #default="{ row }">
            <el-button type="primary" link @click="openDetail(row)">详情</el-button>
            <el-button v-if="row.status === 'PendingShipment'" type="primary" link @click="openShip(row)">发货</el-button>
            <el-button v-if="row.status === 'PendingPayment'" type="primary" link @click="openPrice(row)">改价</el-button>
            <el-button v-if="row.status === 'PendingPayment'" type="danger" link @click="closeOrder(row)">关闭</el-button>
          </template>
        </el-table-column>
      </el-table>

      <div class="list-footer">
        <span>共 {{ total }} 笔订单</span>
        <AdminPager v-model:current-page="page" v-model:page-size="pageSize" :page-sizes="[10, 20, 50]" :total="total" />
      </div>
    </el-card>

    <el-drawer v-model="detail.visible" title="订单详情" size="520px">
      <div v-if="detail.order" class="order-detail">
        <div class="detail-order-head">
          <div>
            <h3>{{ detail.order.orderNumber }}</h3>
            <p>{{ formatDateTime(detail.order.createdAt) }}</p>
          </div>
          <el-tag :type="statusTone(detail.order.status)" effect="light">{{ detail.order.statusLabel }}</el-tag>
        </div>

        <div class="detail-summary-grid">
          <div><small>收货人</small><strong>{{ detail.order.receiverName }} {{ detail.order.receiverPhone }}</strong></div>
          <div><small>收货地址</small><strong>{{ detail.order.fullAddress }}</strong></div>
          <div><small>商品件数</small><strong>{{ detail.order.itemCount }} 件</strong></div>
        </div>

        <div class="detail-block">
          <h4>商品明细</h4>
          <div v-for="item in detail.order.items" :key="item.skuId" class="detail-item">
            <el-image v-if="item.coverImage" class="table-thumb" :src="assetUrl(item.coverImage)" fit="cover" />
            <span v-else class="table-image-placeholder"><el-icon><Picture /></el-icon></span>
            <div class="detail-item-body">
              <strong>{{ item.name }}</strong>
              <small>{{ item.skuName }} · ¥{{ Number(item.price).toFixed(2) }} × {{ item.quantity }}</small>
            </div>
            <span>¥{{ Number(item.total).toFixed(2) }}</span>
          </div>
        </div>

        <div class="detail-block">
          <h4>金额</h4>
          <div class="detail-line"><span>商品金额</span><span>¥{{ Number(detail.order.productAmount).toFixed(2) }}</span></div>
          <div class="detail-line"><span>运费</span><span>¥{{ Number(detail.order.freight).toFixed(2) }}</span></div>
          <div class="detail-line detail-line-total"><span>实付</span><span>¥{{ Number(detail.order.totalAmount).toFixed(2) }}</span></div>
        </div>

        <div class="detail-block">
          <h4>记录</h4>
          <div class="detail-line"><span>下单</span><span>{{ formatDateTime(detail.order.createdAt) }}</span></div>
          <div v-if="detail.order.paidAt" class="detail-line"><span>支付</span><span>{{ formatDateTime(detail.order.paidAt) }}</span></div>
          <div v-if="detail.order.shippedAt" class="detail-line"><span>发货</span><span>{{ formatDateTime(detail.order.shippedAt) }}</span></div>
          <div v-if="detail.order.receivedAt" class="detail-line"><span>收货</span><span>{{ formatDateTime(detail.order.receivedAt) }}</span></div>
          <div v-if="detail.order.cancelledAt" class="detail-line"><span>关闭</span><span>{{ formatDateTime(detail.order.cancelledAt) }}（{{ detail.order.cancellationReason || '-' }}）</span></div>
          <div v-if="detail.order.expressNumber" class="detail-line"><span>物流</span><span>{{ detail.order.expressCompany }} {{ detail.order.expressNumber }}</span></div>
          <div v-if="detail.order.note" class="detail-line"><span>备注</span><span>{{ detail.order.note }}</span></div>
        </div>
      </div>
    </el-drawer>

    <el-dialog v-model="ship.visible" title="订单发货" width="520px" destroy-on-close>
      <el-form label-width="90px" class="dialog-form">
        <el-form-item label="快递公司">
          <el-select v-model="ship.company" filterable allow-create default-first-option placeholder="选择或输入快递公司" style="width: 100%">
            <el-option v-for="item in expressOptions" :key="item" :label="item" :value="item" />
          </el-select>
        </el-form-item>
        <el-form-item label="运单号">
          <el-input v-model="ship.number" maxlength="40" placeholder="请输入快递单号" />
        </el-form-item>
        <p class="form-hint">发货后订单进入「待收货」，用户可在小程序确认收货。</p>
      </el-form>
      <template #footer>
        <el-button @click="ship.visible = false">取消</el-button>
        <el-button type="primary" :loading="ship.saving" @click="submitShip">确认发货</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="price.visible" title="订单改价" width="460px" destroy-on-close>
      <el-form label-width="90px" class="dialog-form">
        <el-form-item label="原实付">
          <span>¥{{ Number(price.original).toFixed(2) }}</span>
        </el-form-item>
        <el-form-item label="改为">
          <el-input-number v-model="price.amount" :min="0.01" :precision="2" :controls="false" style="width: 100%" />
        </el-form-item>
        <p class="form-hint">改价只影响待付款订单，用户下次支付时按新金额扣款。</p>
      </el-form>
      <template #footer>
        <el-button @click="price.visible = false">取消</el-button>
        <el-button type="primary" :loading="price.saving" @click="submitPrice">确认改价</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { Download, Picture, Refresh, Search } from '@element-plus/icons-vue'
import { assetUrl, downloadFile, get, post } from '../api'
import AdminPager from '../components/AdminPager.vue'

const statusTabs = [
  { key: 'all', label: '全部' },
  { key: 'pendingPayment', label: '待付款' },
  { key: 'pendingShipment', label: '待发货' },
  { key: 'pendingReceipt', label: '待收货' },
  { key: 'completed', label: '已完成' },
  { key: 'cancelled', label: '已取消' }
]
const expressOptions = ['顺丰速运', '中通快递', '圆通速递', '韵达快递', '京东物流', '邮政 EMS', '极兔速递']

const rows = ref([])
const total = ref(0)
const loading = ref(false)
const loadError = ref('')
const exporting = ref(false)
const activeStatus = ref('all')
const keyword = ref('')
const dateRange = ref([])
const page = ref(1)
const pageSize = ref(10)

const detail = reactive({ visible: false, order: null })
const ship = reactive({ visible: false, saving: false, orderId: '', company: '顺丰速运', number: '' })
const price = reactive({ visible: false, saving: false, orderId: '', original: 0, amount: 0 })

function statusTone(value) {
  return ({
    PendingPayment: 'warning',
    PendingShipment: 'primary',
    PendingReceipt: 'primary',
    Completed: 'success',
    Cancelled: 'info',
    Refunding: 'warning',
    Refunded: 'success'
  })[value] || 'info'
}
function formatDateTime(value) {
  return value ? new Date(value).toLocaleString('zh-CN') : '-'
}
function itemSummary(row) {
  const items = row.items || []
  if (!items.length) return `${row.itemCount || 0} 件商品`
  const first = `${items[0].name} ×${items[0].quantity}`
  return items.length > 1 ? `${first} 等 ${items.length} 种` : first
}

function buildQuery(extra = {}) {
  const query = new URLSearchParams(extra)
  if (activeStatus.value && activeStatus.value !== 'all') query.set('status', activeStatus.value)
  if (keyword.value.trim()) query.set('keyword', keyword.value.trim())
  if (Array.isArray(dateRange.value) && dateRange.value.length === 2) {
    query.set('from', dateRange.value[0])
    query.set('to', dateRange.value[1])
  }
  return query
}

async function load() {
  loading.value = true
  loadError.value = ''
  try {
    const query = buildQuery({ page: String(page.value), pageSize: String(pageSize.value) })
    const data = await get(`/admin/mall/orders?${query.toString()}`)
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

function openDetail(row) {
  detail.order = row
  detail.visible = true
}

function openShip(row) {
  ship.orderId = row.id
  ship.company = row.expressCompany || '顺丰速运'
  ship.number = row.expressNumber || ''
  ship.visible = true
}

async function submitShip() {
  if (!ship.number.trim()) return ElMessage.warning('请填写运单号')
  ship.saving = true
  try {
    await post(`/admin/mall/orders/${ship.orderId}/ship`, {
      expressCompany: ship.company,
      expressNumber: ship.number.trim()
    })
    ship.visible = false
    ElMessage.success('已发货，订单转入待收货')
    await load()
  } catch (error) {
    ElMessage.error(error.message || '发货失败')
  } finally {
    ship.saving = false
  }
}

function openPrice(row) {
  price.orderId = row.id
  price.original = Number(row.totalAmount) || 0
  price.amount = Number(row.totalAmount) || 0
  price.visible = true
}

async function submitPrice() {
  if (!(Number(price.amount) > 0)) return ElMessage.warning('请输入有效金额')
  price.saving = true
  try {
    await post(`/admin/mall/orders/${price.orderId}/price`, { totalAmount: Number(price.amount) })
    price.visible = false
    ElMessage.success('改价成功')
    await load()
  } catch (error) {
    ElMessage.error(error.message || '改价失败')
  } finally {
    price.saving = false
  }
}

async function closeOrder(row) {
  try {
    await ElMessageBox.confirm(
      `确定关闭订单 ${row.orderNumber} 吗？关闭后会释放已锁定的库存。`,
      '关闭订单',
      { type: 'warning' }
    )
    await post(`/admin/mall/orders/${row.id}/close`, {})
    ElMessage.success('订单已关闭')
    await load()
  } catch (error) {
    if (error !== 'cancel') ElMessage.error(error.message || '关闭失败')
  }
}

async function exportCsv() {
  exporting.value = true
  try {
    const query = buildQuery()
    await downloadFile(`/admin/mall/orders/export?${query.toString()}`, 'mall-orders.csv')
    ElMessage.success('导出已开始')
  } catch (error) {
    ElMessage.error(error.message || '导出失败')
  } finally {
    exporting.value = false
  }
}

onMounted(load)
</script>

<style scoped>
.order-cell { display: flex; flex-direction: column; line-height: 1.5; }
.order-cell small { color: #8b969f; }
.toolbar-date { width: 260px; }
.order-detail { display: flex; flex-direction: column; gap: 18px; }
.detail-block { border-top: 1px solid #eef1f3; padding-top: 14px; }
.detail-block h4 { margin: 0 0 10px; font-size: 13px; color: #4a565d; }
.detail-item { display: flex; align-items: center; gap: 12px; padding: 8px 0; }
.detail-item-body { flex: 1; display: flex; flex-direction: column; line-height: 1.5; }
.detail-item-body small { color: #8b969f; }
.detail-line { display: flex; justify-content: space-between; padding: 6px 0; color: #5c6f76; font-size: 13px; }
.detail-line-total { color: #1e252b; font-weight: 600; border-top: 1px dashed #e6ebed; margin-top: 4px; padding-top: 10px; }
</style>
