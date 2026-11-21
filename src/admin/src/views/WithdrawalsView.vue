<template>
  <div class="view-stack withdrawal-view">
    <section class="page-heading">
      <div><p>审核商家提现申请，登记实际到账金额；打款凭证可选，上传后可在详情中查看。</p></div>
      <el-button :icon="Refresh" :loading="loading" @click="load">刷新</el-button>
    </section>

    <el-card class="panel-card list-card" shadow="never">
      <div class="withdrawal-tabs" role="tablist" aria-label="提现状态">
        <button v-for="tab in tabs" :key="tab.value" :class="{ active: status === tab.value }" @click="status = tab.value">
          {{ tab.label }} <span>{{ tab.value ? countByStatus(tab.value) : rows.length }}</span>
        </button>
      </div>
      <div class="table-toolbar withdrawal-toolbar">
        <div class="withdrawal-actions"><el-button :icon="Refresh" :loading="loading" @click="load" /><span class="toolbar-count">{{ filteredRows.length }} 条提现记录</span></div>
        <el-input v-model="keyword" clearable class="withdrawal-search" placeholder="搜索门店、姓名、卡号或提现单号" :prefix-icon="Search" />
      </div>

      <el-table v-loading="loading" :data="pagedRows" class="clean-table admin-data-table withdrawal-table" row-key="id" scrollbar-always-on>
        <el-table-column prop="withdrawalNumber" label="提现订单号" min-width="162" show-overflow-tooltip>
          <template #default="{ row }"><strong>{{ row.withdrawalNumber }}</strong></template>
        </el-table-column>
        <el-table-column label="商家 / 开户名" min-width="142">
          <template #default="{ row }">
            <div class="cell-stack"><strong>{{ row.store || '—' }}</strong><small class="table-sub">{{ row.payoutAccountName || '未填写开户名' }}</small></div>
          </template>
        </el-table-column>
        <el-table-column label="收款账户" min-width="182" show-overflow-tooltip>
          <template #default="{ row }">
            <div class="cell-stack">
              <span>{{ row.payoutBankName || '—' }}<template v-if="row.payoutBankBranch"> · {{ row.payoutBankBranch }}</template></span>
              <small class="table-sub">{{ maskedCard(row.payoutCardNumber || row.account) }}</small>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="提现 / 到账" width="122" align="right">
          <template #default="{ row }">
            <div class="cell-stack amount-stack">
              <strong class="price-text">{{ money(row.amount) }}</strong>
              <small class="table-sub">{{ row.actualAmountCents == null ? '未到账' : money(row.actualAmountCents) }}</small>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="状态" width="88" align="center">
          <template #default="{ row }"><el-tag :type="statusType(row.status)" effect="light">{{ statusLabel(row.status) }}</el-tag></template>
        </el-table-column>
        <el-table-column label="申请时间" min-width="148">
          <template #default="{ row }">{{ formatDateTime(row.createdAt) }}</template>
        </el-table-column>
        <el-table-column label="凭证" width="58" align="center">
          <template #default="{ row }">
            <el-image v-if="row.paymentVoucherUrl" class="voucher-thumb" :src="assetUrl(row.paymentVoucherUrl)" :preview-src-list="[assetUrl(row.paymentVoucherUrl)]" preview-teleported fit="cover" />
            <span v-else class="muted-text">—</span>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="172" fixed="right">
          <template #default="{ row }">
            <el-button v-if="row.status === 'pending'" link type="primary" @click="review(row, true)">通过</el-button>
            <el-button v-if="row.status === 'pending'" link type="danger" @click="review(row, false)">拒绝</el-button>
            <el-button v-if="row.status === 'processing'" link type="primary" @click="openComplete(row)">登记到账</el-button>
            <el-button link @click="openDetail(row)">详情</el-button>
          </template>
        </el-table-column>
      </el-table>

      <div class="list-footer">
        <span>共 {{ filteredRows.length }} 条记录 · 待审核 {{ countByStatus('pending') }} 条</span>
        <AdminPager v-model:current-page="page" v-model:page-size="pageSize" :total="filteredRows.length" />
      </div>
    </el-card>

    <el-dialog v-model="completeVisible" title="登记打款结果" width="520px" destroy-on-close>
      <div v-if="selected" class="withdrawal-dialog-content">
        <div class="dialog-summary"><span>{{ selected.store }} · {{ selected.withdrawalNumber }}</span><strong>{{ money(selected.amount) }}</strong></div>
        <div class="account-detail-grid">
          <div><small>开户名</small><strong>{{ selected.payoutAccountName || '—' }}</strong></div>
          <div><small>开户银行</small><strong>{{ selected.payoutBankName || '—' }}</strong></div>
          <div class="span-two"><small>开户支行</small><strong>{{ selected.payoutBankBranch || '—' }}</strong></div>
          <div class="span-two"><small>银行卡号</small><strong class="card-number">{{ selected.payoutCardNumber || selected.account || '—' }}</strong></div>
        </div>
        <el-form label-position="top" class="complete-form">
          <el-form-item label="实际到账金额（元）"><el-input v-model="actualAmount" inputmode="decimal" placeholder="请输入实际到账金额" /></el-form-item>
          <el-form-item label="打款流水号（选填）"><el-input v-model="paymentReference" maxlength="120" placeholder="银行转账流水号" /></el-form-item>
          <el-form-item label="打款凭证（选填）">
            <div class="proof-control">
              <input ref="proofInput" type="file" accept="image/jpeg,image/png,image/webp" hidden @change="uploadProof" />
              <el-button :loading="uploading" @click="proofInput?.click()">{{ proofUrl ? '更换凭证图片' : '选择并上传图片' }}</el-button>
              <span>{{ proofUrl ? '凭证已上传' : 'JPG、PNG、WEBP，最大 10MB，不上传也可登记到账' }}</span>
            </div>
            <el-image v-if="proofUrl" class="proof-preview" :src="assetUrl(proofUrl)" :preview-src-list="[assetUrl(proofUrl)]" preview-teleported fit="contain" />
          </el-form-item>
        </el-form>
        <p class="completion-warning">确认后将把提现状态更新为“已处理”，并同步商家端到账状态。请确认已完成线下打款。</p>
      </div>
      <template #footer><el-button @click="completeVisible = false">取消</el-button><el-button type="primary" :loading="saving" @click="completeWithdrawal">确认到账</el-button></template>
    </el-dialog>

    <el-dialog v-model="detailVisible" title="提现申请详情" width="560px">
      <div v-if="selected" class="withdrawal-dialog-content">
        <div class="account-detail-grid">
          <div><small>提现订单号</small><strong>{{ selected.withdrawalNumber || '—' }}</strong></div>
          <div><small>商家</small><strong>{{ selected.store }}</strong></div>
          <div><small>开户名</small><strong>{{ selected.payoutAccountName || '—' }}</strong></div>
          <div><small>开户银行</small><strong>{{ selected.payoutBankName || '—' }}</strong></div>
          <div class="span-two"><small>开户支行</small><strong>{{ selected.payoutBankBranch || '—' }}</strong></div>
          <div class="span-two"><small>银行卡号</small><strong class="card-number">{{ selected.payoutCardNumber || selected.account || '—' }}</strong></div>
          <div><small>提现金额</small><strong>{{ money(selected.amount) }}</strong></div>
          <div><small>实际到账</small><strong>{{ selected.actualAmountCents == null ? '—' : money(selected.actualAmountCents) }}</strong></div>
          <div><small>状态</small><strong>{{ statusLabel(selected.status) }}</strong></div>
          <div><small>审核时间</small><strong>{{ formatDateTime(selected.reviewedAt) }}</strong></div>
          <div class="span-two"><small>拒绝理由 / 审核备注</small><strong>{{ selected.reviewComment || '—' }}</strong></div>
          <div class="span-two"><small>打款流水号</small><strong>{{ selected.paymentReference || '—' }}</strong></div>
        </div>
        <el-image v-if="selected.paymentVoucherUrl" class="detail-voucher" :src="assetUrl(selected.paymentVoucherUrl)" :preview-src-list="[assetUrl(selected.paymentVoucherUrl)]" preview-teleported fit="contain" />
      </div>
    </el-dialog>
  </div>
</template>

<script setup>
import { computed, onMounted, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { Refresh, Search } from '@element-plus/icons-vue'
import { assetUrl, get, money, post, uploadFile } from '../api'
import { requestNotificationRefresh } from '../notifications'
import AdminPager from '../components/AdminPager.vue'

const tabs = [
  { label: '全部', value: '' },
  { label: '待审核', value: 'pending' },
  { label: '处理中', value: 'processing' },
  { label: '已处理', value: 'completed' },
  { label: '已拒绝', value: 'rejected' }
]
const rows = ref([])
const loading = ref(false)
const status = ref('')
const keyword = ref('')
const page = ref(1)
const pageSize = ref(10)
const selected = ref(null)
const completeVisible = ref(false)
const detailVisible = ref(false)
const actualAmount = ref('')
const paymentReference = ref('')
const proofUrl = ref('')
const proofInput = ref(null)
const uploading = ref(false)
const saving = ref(false)

const filteredRows = computed(() => {
  const query = keyword.value.trim().toLowerCase()
  return rows.value.filter((row) => {
    const statusMatches = !status.value || row.status === status.value
    const queryMatches = !query || [row.withdrawalNumber, row.store, row.payoutAccountName, row.payoutBankName, row.payoutBankBranch, row.payoutCardNumber, row.account]
      .some((value) => String(value || '').toLowerCase().includes(query))
    return statusMatches && queryMatches
  })
})
const pagedRows = computed(() => filteredRows.value.slice((page.value - 1) * pageSize.value, page.value * pageSize.value))
watch([status, keyword, pageSize], () => { page.value = 1 })

function countByStatus(value) { return rows.value.filter((row) => row.status === value).length }
function statusLabel(value) { return ({ pending: '待审核', processing: '处理中', completed: '已处理', rejected: '已拒绝' })[value] || value || '—' }
function statusType(value) { return ({ pending: 'warning', processing: 'primary', completed: 'success', rejected: 'danger' })[value] || 'info' }
function maskedCard(value) { const digits = String(value || ''); return digits ? `**** **** **** ${digits.slice(-4)}` : '—' }
function formatDateTime(value) { return value ? new Date(value).toLocaleString('zh-CN', { hour12: false }) : '—' }

async function load() {
  loading.value = true
  try {
    rows.value = await get('/admin/withdrawals')
  } catch (error) {
    ElMessage.error(error.message)
  } finally {
    loading.value = false
  }
}

async function review(row, approved) {
  let comment = approved ? '审核通过，等待人工打款' : ''
  if (!approved) {
    try {
      comment = await ElMessageBox.prompt('请输入拒绝原因。', '拒绝提现申请', {
        inputPlaceholder: '请填写拒绝原因',
        inputValidator: (value) => Boolean(value?.trim()) || '拒绝原因不能为空'
      }).then((result) => result.value.trim())
    } catch { return }
  } else {
    try { await ElMessageBox.confirm(`通过 ${row.withdrawalNumber} 并进入人工打款处理中？`, '审核通过', { type: 'warning' }) } catch { return }
  }
  try {
    await post(`/admin/withdrawals/${row.id}/review`, { approved, comment })
    ElMessage.success(approved ? '已通过，进入打款处理中' : '提现申请已拒绝')
    requestNotificationRefresh()
    await load()
  } catch (error) {
    ElMessage.error(error.message)
  }
}

function openComplete(row) {
  selected.value = row
  actualAmount.value = (Number(row.amount || 0) / 100).toFixed(2)
  paymentReference.value = ''
  proofUrl.value = ''
  completeVisible.value = true
}

function openDetail(row) {
  selected.value = row
  detailVisible.value = true
}

async function uploadProof(event) {
  const file = event.target.files?.[0]
  event.target.value = ''
  if (!file) return
  if (file.size > 10 * 1024 * 1024) {
    ElMessage.error('打款凭证不能超过 10MB')
    return
  }
  uploading.value = true
  try {
    const result = await uploadFile('/admin/uploads/withdrawal-proof', file)
    proofUrl.value = result.url
    ElMessage.success('打款凭证已上传')
  } catch (error) {
    ElMessage.error(error.message)
  } finally {
    uploading.value = false
  }
}

async function completeWithdrawal() {
  if (!selected.value || saving.value) return
  const amountCents = Math.round(Number(actualAmount.value) * 100)
  if (!Number.isFinite(amountCents) || amountCents <= 0 || amountCents > Number(selected.value.amount)) {
    ElMessage.warning('实际到账金额须大于 0 且不能超过提现金额')
    return
  }
  // 打款凭证为选填，未上传时只登记到账金额。
  try {
    await ElMessageBox.confirm('确认已完成线下打款，并登记该到账结果？', '确认到账', { type: 'warning' })
  } catch { return }
  saving.value = true
  try {
    await post(`/admin/withdrawals/${selected.value.id}/complete`, {
      actualAmountCents: amountCents,
      paymentVoucherUrl: proofUrl.value || null,
      paymentReference: paymentReference.value.trim() || null
    })
    ElMessage.success('提现已完成并同步到账状态')
    completeVisible.value = false
    requestNotificationRefresh()
    await load()
  } catch (error) {
    ElMessage.error(error.message)
  } finally {
    saving.value = false
  }
}

onMounted(load)
</script>

<style scoped>
.withdrawal-tabs { display: flex; gap: 8px; overflow-x: auto; margin: -4px 0 20px; border-bottom: 1px solid var(--admin-border); scrollbar-width: none; }
.withdrawal-tabs::-webkit-scrollbar { display: none; }
.withdrawal-tabs button { flex: 0 0 auto; padding: 12px 18px; color: var(--admin-muted); background: #eaf0f3; border: 0; border-radius: 4px 4px 0 0; cursor: pointer; font: inherit; white-space: nowrap; }
.withdrawal-tabs button.active { color: var(--admin-primary); background: var(--admin-surface); box-shadow: inset 0 2px var(--admin-primary); }
.withdrawal-tabs span { margin-left: 5px; opacity: .7; }
.withdrawal-toolbar { margin-bottom: 18px; }
.withdrawal-actions { display: flex; align-items: center; gap: 12px; }
.withdrawal-search { width: min(360px, 100%); }
/* 表格交给 el-table 自己横向滚动，不能再给表格根节点设固定宽度，
   否则固定列会按 1500px 定位，被卡片裁掉后右侧操作列整块消失。 */
.withdrawal-table { width: 100%; }
.withdrawal-table .cell-stack { display: grid; gap: 2px; line-height: 1.4; min-width: 0; }
.withdrawal-table .cell-stack > span,
.withdrawal-table .cell-stack > strong { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.withdrawal-table .cell-stack .table-sub { margin-top: 0; }
.amount-stack { justify-items: end; }
.voucher-thumb { width: 34px; height: 34px; border-radius: 3px; cursor: zoom-in; }
.muted-text { color: var(--admin-muted); }
.withdrawal-dialog-content { display: grid; gap: 18px; }
.dialog-summary { display: flex; justify-content: space-between; gap: 12px; align-items: center; padding: 12px 14px; background: var(--admin-surface-soft); border-radius: 4px; }
.dialog-summary span { overflow-wrap: anywhere; color: var(--admin-muted); }
.dialog-summary strong { flex: 0 0 auto; color: var(--admin-primary); }
.account-detail-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px 18px; }
.account-detail-grid > div { min-width: 0; display: grid; gap: 5px; }
.account-detail-grid small { color: var(--admin-muted); }
.account-detail-grid strong { overflow-wrap: anywhere; font-weight: 600; }
.account-detail-grid .span-two { grid-column: 1 / -1; }
.card-number { word-break: break-all; }
.complete-form { margin-top: 4px; }
.complete-form :deep(.el-form-item) { margin-bottom: 14px; }
.proof-control { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
.proof-control span { color: var(--admin-muted); font-size: 12px; }
.proof-preview { display: block; width: 140px; height: 100px; border: 1px solid var(--admin-border); border-radius: 4px; cursor: zoom-in; }
.completion-warning { margin: 0; color: #9a6b16; font-size: 13px; line-height: 1.55; }
.detail-voucher { width: 100%; height: 240px; border: 1px solid var(--admin-border); border-radius: 4px; cursor: zoom-in; }
@media (max-width: 720px) {
  .withdrawal-toolbar { align-items: stretch; flex-direction: column; }
  .withdrawal-search { width: 100%; }
  .account-detail-grid { grid-template-columns: minmax(0, 1fr); }
  .account-detail-grid .span-two { grid-column: auto; }
}
</style>
