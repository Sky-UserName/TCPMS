<template>
	<view class="proto-page finance-page">
		<ProtoHeader title="财务统计" theme="green" />

		<view class="finance-wallet">
			<view class="finance-wallet-heading"><view><text class="finance-property">{{ storeName }}</text><ProtoIcon name="chevron-down" :size="22" /></view><button hover-class="none" @tap="withdraw">提现</button></view>
			<text class="finance-total">¥{{ yuan(availableCents) }}</text>
			<text class="finance-total-label">可提现金额</text>
			<view class="finance-wallet-grid">
				<view v-for="item in walletItems" :key="item.label"><text>{{ item.value }}</text><text>{{ item.label }}</text></view>
			</view>
			<text v-if="withdrawalFrozenCents > 0" class="finance-wallet-note">其中 ¥{{ yuan(withdrawalFrozenCents) }} 为提现审核中</text>
		</view>

		<view class="finance-section-title"><text>经营概览</text><text>数据实时同步</text></view>
		<view v-for="section in sections" :key="section.title" class="finance-data-card proto-card">
			<view class="finance-card-heading"><text>{{ section.title }}</text><view v-if="section.more" class="finance-more" @tap="openDetail(section)"><text>更多</text><ProtoIcon name="chevron-right" :size="20" /></view></view>
			<view class="finance-metric-grid">
				<view v-for="metric in section.metrics" :key="metric.label" class="finance-metric"><text class="finance-metric-value" :class="{ money: metric.money }">{{ metric.value }}</text><text class="finance-metric-label">{{ metric.label }}</text></view>
			</view>
		</view>
		<view v-if="withdrawals.length" class="finance-data-card proto-card withdrawal-history">
			<view class="finance-card-heading"><text>提现记录</text></view>
			<view v-for="item in withdrawals" :key="item.id" class="withdrawal-history-row">
				<view><text class="withdrawal-history-amount">¥{{ yuan(item.amountCents) }}</text><text class="withdrawal-history-number">{{ item.withdrawalNumber || '提现申请' }}</text></view>
				<view class="withdrawal-history-state"><text>{{ item.status }}</text><text v-if="item.actualAmountCents">到账 ¥{{ yuan(item.actualAmountCents) }}</text></view>
			</view>
		</view>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { showToast } from '@/common/prototype.js'
	import { fetchMerchantFinance, fetchMerchantProfile } from '@/common/api.js'

	// 模块级工具函数只在 script 里用；模板拿不到它，需要 methods 里再暴露一个同名方法。
	const formatCents = (cents) => (Number(cents || 0) / 100).toFixed(2)

	const metricSection = (title, metric, more) => ({
		title,
		more,
		metrics: [
			{ value: String(metric.pendingCount || 0), label: '待使用订单' },
			{ value: String(metric.doneCount || 0), label: '核销订单' },
			{ value: String(metric.cancelCount || 0), label: '取消订单' },
			{ value: `¥${formatCents(metric.pendingAmountCents)}`, label: '待使用金额', money: true },
			{ value: `¥${formatCents(metric.doneAmountCents)}`, label: '核销订单金额', money: true },
			{ value: `¥${formatCents(metric.cancelAmountCents)}`, label: '取消订单金额', money: true }
		]
	})

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				storeName: '我的民宿',
				finance: {
					all: {},
					wallet: { frozenCents: 0, availableCents: 0, withdrawnCents: 0, cancelledCents: 0 }
				}
			}
		},
		computed: {
			// 顶部主数字展示可提现金额，与「提现」按钮的口径保持一致。
			availableCents() {
				return Number((this.finance.wallet || {}).availableCents || 0)
			},
			// 累计金额只算真正付过款的订单（待使用 + 已核销），不含已取消/退款和未支付订单。
			revenueCents() {
				const all = this.finance.all || {}
				return Number(all.pendingAmountCents || 0) + Number(all.doneAmountCents || 0)
			},
			// 冻结 = 待核销订单金额 + 提现审核中金额，两者都还没落到可提现里。
			frozenCents() {
				const wallet = this.finance.wallet || {}
				return Number(wallet.frozenCents || 0) + this.withdrawalFrozenCents
			},
			withdrawalFrozenCents() {
				const wallet = this.finance.wallet || {}
				const explicit = Number(wallet.withdrawalFrozenCents || 0)
				if (explicit > 0) return explicit
				// 旧版后端没返回这个字段时，用「已核销 - 可提现 - 已提现」反推审核中的金额，
				// 保证钱包四个数字能对上，不会出现「明明核销了却提不了」的错觉。
				const done = Number((this.finance.all || {}).doneAmountCents || 0)
				const available = Number(wallet.availableCents || 0)
				const withdrawn = Number(wallet.withdrawnCents || 0)
				return Math.max(0, done - available - withdrawn)
			},
			walletItems() {
				const wallet = this.finance.wallet || {}
				return [
					{ value: `¥${formatCents(this.frozenCents)}`, label: '冻结中' },
					{ value: `¥${formatCents(this.revenueCents)}`, label: '累计金额' },
					{ value: `¥${formatCents(wallet.withdrawnCents)}`, label: '已提现' },
					{ value: `¥${formatCents(wallet.cancelledCents)}`, label: '已取消' }
				]
			},
			sections() {
				return [
					metricSection('今日数据', this.finance.today || {}, false),
					metricSection('近7天数据', this.finance.days7 || {}, true),
					metricSection('近30天数据', this.finance.days30 || {}, true),
					metricSection('全部数据', this.finance.all || {}, true)
				]
			},
			withdrawals() {
				return Array.isArray(this.finance.withdrawals) ? this.finance.withdrawals : []
			}
		},
		async onShow() {
			await this.loadFinance()
		},
		methods: {
			// 模板只能访问实例上的属性/方法，模块级 formatCents 要在 methods 里暴露成 yuan。
			yuan(cents) {
				return formatCents(cents)
			},
			async loadFinance() {
				try {
					const [profile, finance] = await Promise.all([fetchMerchantProfile(), fetchMerchantFinance()])
					if (profile?.storeName) this.storeName = profile.storeName
					this.finance = finance || this.finance
				} catch (error) {
					showToast(error?.message || '财务数据加载失败')
				}
			},
			// 可提现为 0 时说清楚原因：钱是压在审核中的提现里，还是根本没有已核销收入。
			withdraw() {
				const available = Number((this.finance.wallet || {}).availableCents || 0)
				if (available > 0) {
					uni.navigateTo({ url: '/pages/merchant/withdraw' })
					return
				}
				if (this.withdrawalFrozenCents > 0) {
					showToast(`有 ¥${formatCents(this.withdrawalFrozenCents)} 提现正在审核中`)
					return
				}
				showToast('暂无可提现余额，订单核销后可提现')
			},
			openDetail(section) {
				showToast(`${section.title}由服务端按订单创建时间统计`)
			}
		}
	}
</script>

<style lang="scss" scoped>
	.finance-page {
		padding-bottom: 50rpx;
		background: #f4fafb;
	}

	.finance-page .proto-header {
		background: #2aa9a9 !important;
		border-bottom-color: rgba(255, 255, 255, 0.18);
	}

	.finance-wallet {
		margin: 22rpx 24rpx 28rpx;
		padding: 28rpx 28rpx 24rpx;
		color: #ffffff;
		background: #2aa9a9;
		border-radius: 26rpx;
		box-shadow: 0 14rpx 28rpx rgba(42, 169, 169, 0.26);
	}

	.finance-wallet-heading,
	.finance-wallet-heading > view {
		display: flex;
		align-items: center;
	}

	.finance-wallet-heading {
		gap: 16rpx;
		justify-content: space-between;
	}

	.finance-property {
		display: block;
		max-width: 390rpx;
		overflow: hidden;
		font-size: 29rpx;
		font-weight: 800;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.finance-wallet-heading button {
		display: flex;
		align-items: center;
		justify-content: center;
		flex: 0 0 auto;
		width: 136rpx;
		height: 58rpx;
		padding: 0;
		color: #006a6a;
		background: #ffffff;
		border-radius: 30rpx;
		font-size: 22rpx;
		font-weight: 700;
		line-height: 1;
		white-space: nowrap;
	}

	.finance-total {
		display: block;
		margin-top: 24rpx;
		font-size: 46rpx;
		font-weight: 800;
	}

	.finance-total-label {
		display: block;
		margin-top: 4rpx;
		color: rgba(255, 255, 255, 0.82);
		font-size: 19rpx;
	}

	.finance-wallet-grid {
		display: flex;
		margin-top: 26rpx;
		padding-top: 20rpx;
		border-top: 1rpx solid rgba(255, 255, 255, 0.2);
	}

	.finance-wallet-grid > view {
		display: flex;
		flex: 1;
		align-items: center;
		flex-direction: column;
		min-width: 0;
	}

	.finance-wallet-grid > view > text:first-child {
		font-size: 24rpx;
		font-weight: 750;
	}

	.finance-wallet-grid > view > text:last-child {
		margin-top: 6rpx;
		color: rgba(255, 255, 255, 0.76);
		font-size: 17rpx;
	}

	// 冻结金额里可能包含提现审核中的部分，写明来源，避免「有钱却提不了」的困惑。
	.finance-wallet-note {
		display: block;
		margin-top: 14rpx;
		color: rgba(255, 255, 255, 0.78);
		font-size: 18rpx;
	}

	.finance-section-title {
		display: flex;
		align-items: baseline;
		justify-content: space-between;
		margin: 0 24rpx 14rpx;
	}

	.finance-section-title > text:first-child {
		color: var(--proto-text, #20252b);
		font-size: 29rpx;
		font-weight: 800;
	}

	.finance-section-title > text:last-child {
		color: var(--proto-muted, #6f8085);
		font-size: 18rpx;
	}

	.finance-data-card {
		margin-top: 14rpx;
		padding: 24rpx 22rpx 26rpx;
	}

	.finance-card-heading {
		display: flex;
		align-items: center;
		justify-content: space-between;
		color: var(--proto-text, #20252b);
		font-size: 27rpx;
		font-weight: 750;
	}

	.finance-more {
		display: flex;
		align-items: center;
		color: var(--proto-primary-dark, #006a6a);
		font-size: 19rpx;
		font-weight: 500;
		white-space: nowrap;
	}

	.finance-metric-grid {
		display: flex;
		flex-wrap: wrap;
		margin-top: 24rpx;
		row-gap: 24rpx;
	}

	.finance-metric {
		display: flex;
		align-items: center;
		flex-direction: column;
		width: 33.3333%;
		min-width: 0;
	}

	.finance-metric-value {
		color: var(--proto-text, #20252b);
		font-size: 34rpx;
		font-weight: 800;
	}

	.finance-metric-value.money {
		color: #d9363e;
		font-size: 28rpx;
	}

	.finance-metric-label {
		margin-top: 7rpx;
		color: var(--proto-muted, #6f8085);
		font-size: 18rpx;
		white-space: nowrap;
		text-align: center;
	}

	.withdrawal-history {
		margin: 14rpx 24rpx 0;
	}

	.withdrawal-history-row {
		display: flex;
		align-items: center;
		justify-content: space-between;
		gap: 16rpx;
		padding: 16rpx 0;
		border-top: 1rpx solid #edf1f2;
	}

	.withdrawal-history-row > view,
	.withdrawal-history-state {
		display: flex;
		flex-direction: column;
		gap: 5rpx;
	}

	.withdrawal-history-amount { color: var(--proto-text); font-size: 23rpx; font-weight: 750; }
	.withdrawal-history-number { color: var(--proto-muted); font-size: 16rpx; }
	.withdrawal-history-state { align-items: flex-end; color: var(--proto-primary-dark); font-size: 19rpx; }
	.withdrawal-history-state text + text { color: var(--proto-muted); font-size: 16rpx; }
</style>
