<template>
	<view class="proto-page mall-orders-page">
		<ProtoHeader title="商城订单" title-align="center" theme="green" />

		<scroll-view scroll-x class="mall-order-tabs">
			<view
				v-for="tab in tabs"
				:key="tab.key"
				class="mall-order-tab"
				:class="{ active: activeTab === tab.key }"
				@tap="switchTab(tab.key)"
			>{{ tab.label }}</view>
		</scroll-view>

		<view v-if="loading && !orders.length" class="mall-orders-hint">正在加载…</view>
		<ProtoEmptyState
			v-else-if="!orders.length"
			:title="emptyText"
			action-text="去逛商城"
			@action="goMall"
		/>

		<view v-else class="mall-orders-list">
			<view v-for="order in orders" :key="order.id" class="mall-order-card-item" @tap="goDetail(order)">
				<view class="mall-order-card-head">
					<text class="mall-order-no">{{ order.orderNumber }}</text>
					<text class="mall-order-status" :class="`status-${order.status}`">{{ order.statusLabel }}</text>
				</view>

				<view class="mall-order-goods">
					<image
						v-if="order.items[0] && order.items[0].coverImage"
						class="mall-order-goods-image"
						:src="asset(order.items[0].coverImage)"
						mode="aspectFill"
					/>
					<view v-else class="mall-order-goods-image mall-order-goods-empty"><ProtoIcon name="store" :size="36" /></view>
					<view class="mall-order-goods-body">
						<text class="mall-order-goods-name">{{ firstItemName(order) }}</text>
						<text class="mall-order-goods-sku">{{ firstItemSku(order) }}</text>
					</view>
					<view class="mall-order-goods-amount">
						<text class="mall-order-goods-price">¥{{ formatYuan(order.totalAmount) }}</text>
						<text class="mall-order-goods-count">共 {{ order.itemCount }} 件</text>
					</view>
				</view>

				<view class="mall-order-card-foot">
					<text class="mall-order-time">{{ formatTime(order.createdAt) }}</text>
					<view class="mall-order-actions">
						<button v-if="order.status === 'PendingPayment'" class="mall-btn-sm mall-btn-ghost" hover-class="none" @tap.stop="cancel(order)">取消订单</button>
						<button v-if="order.status === 'PendingPayment'" class="mall-btn-sm mall-btn-primary" hover-class="none" @tap.stop="goPay(order)">去支付</button>
						<button v-if="order.status === 'PendingReceipt'" class="mall-btn-sm mall-btn-primary" hover-class="none" @tap.stop="confirm(order)">确认收货</button>
						<button v-if="order.status === 'Completed'" class="mall-btn-sm mall-btn-ghost" hover-class="none" @tap.stop="buyAgain(order)">再次购买</button>
					</view>
				</view>
			</view>
		</view>

		<view v-if="orders.length" class="mall-orders-more">{{ hasMore ? '上拉加载更多' : '没有更多了' }}</view>
	</view>
</template>

<script>
	import ProtoEmptyState from '@/components/ProtoEmptyState.vue'
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { cancelMallOrder, confirmMallOrder, fetchMallOrders, getApiAssetUrl } from '@/common/api.js'
	import { formatYuan } from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	const PAGE_SIZE = 10

	export default {
		components: { ProtoEmptyState, ProtoHeader, ProtoIcon },
		data() {
			return {
				tabs: [
					{ key: 'all', label: '全部' },
					{ key: 'pendingPayment', label: '待付款' },
					{ key: 'pendingShipment', label: '待发货' },
					{ key: 'pendingReceipt', label: '待收货' },
					{ key: 'completed', label: '已完成' },
					{ key: 'afterSale', label: '售后' }
				],
				activeTab: 'all',
				orders: [],
				page: 1,
				hasMore: true,
				loading: true
			}
		},
		computed: {
			emptyText() {
				const current = this.tabs.find((item) => item.key === this.activeTab)
				return current && current.key !== 'all' ? `暂无${current.label}订单` : '还没有商城订单'
			}
		},
		onLoad(options = {}) {
			this.activeTab = String(options.status || 'all')
			this.load(true)
		},
		onReachBottom() {
			if (!this.hasMore || this.loading) return
			this.load(false)
		},
		methods: {
			formatYuan,
			asset(url) {
				return getApiAssetUrl(url)
			},
			firstItemName(order) {
				const item = order.items && order.items[0]
				if (!item) return '商品'
				if (order.items.length > 1) return `${item.name} 等 ${order.items.length} 件商品`
				return item.name
			},
			firstItemSku(order) {
				const item = order.items && order.items[0]
				return item ? item.skuName : ''
			},
			formatTime(value) {
				if (!value) return ''
				const date = new Date(value)
				if (Number.isNaN(date.getTime())) return ''
				const pad = (input) => String(input).padStart(2, '0')
				return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`
			},
			switchTab(key) {
				if (this.activeTab === key) return
				this.activeTab = key
				this.load(true)
			},
			async load(reset) {
				this.loading = true
				const page = reset ? 1 : this.page + 1
				try {
					const data = await fetchMallOrders({ status: this.activeTab, page, pageSize: PAGE_SIZE })
					const list = Array.isArray(data?.items) ? data.items : []
					this.orders = reset ? list : this.orders.concat(list)
					this.page = page
					this.hasMore = list.length >= PAGE_SIZE
				} catch (error) {
					showToast(error?.message || '订单加载失败')
				} finally {
					this.loading = false
				}
			},
			goDetail(order) {
				goPage(`/pages/mall/order/detail?id=${order.id}`)
			},
			goPay(order) {
				goPage(`/pages/mall/pay-result?status=pending&id=${order.id}`)
			},
			cancel(order) {
				uni.showModal({
					title: '取消订单',
					content: '取消后商品库存会释放，确定取消吗？',
					success: async (result) => {
						if (!result.confirm) return
						try {
							await cancelMallOrder(order.id)
							showToast('订单已取消')
							this.load(true)
						} catch (error) {
							showToast(error?.message || '取消失败')
						}
					}
				})
			},
			confirm(order) {
				uni.showModal({
					title: '确认收货',
					content: '确认已收到商品？确认后订单完成。',
					success: async (result) => {
						if (!result.confirm) return
						try {
							await confirmMallOrder(order.id)
							showToast('已确认收货')
							this.load(true)
						} catch (error) {
							showToast(error?.message || '操作失败')
						}
					}
				})
			},
			buyAgain(order) {
				const item = order.items && order.items[0]
				if (!item?.productId) {
					showToast('商品信息不可用')
					return
				}
				goPage(`/pages/mall/detail?id=${item.productId}`)
			},
			goMall() {
				uni.switchTab({ url: '/pages/mall/index', fail: () => goPage('/pages/mall/index') })
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-orders-page {
		background: #f4f7f8;
	}

	.mall-order-tabs {
		white-space: nowrap;
		padding: 6rpx 0 14rpx;
	}

	.mall-order-tab {
		display: inline-block;
		margin-left: 16rpx;
		padding: 12rpx 28rpx;
		color: #5c6f76;
		background: #ffffff;
		border-radius: 28rpx;
		font-size: 24rpx;
	}

	.mall-order-tab.active {
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
	}

	.mall-orders-hint {
		padding: 120rpx 0;
		color: #8b969f;
		font-size: 24rpx;
		text-align: center;
	}

	.mall-orders-list {
		padding: 4rpx 20rpx 0;
	}

	.mall-order-card-item {
		margin-bottom: 16rpx;
		padding: 22rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.mall-order-card-head {
		display: flex;
		align-items: center;
		justify-content: space-between;
	}

	.mall-order-no {
		color: #8b969f;
		font-size: 21rpx;
	}

	.mall-order-status {
		color: var(--proto-primary-dark, #006a6a);
		font-size: 23rpx;
		font-weight: 700;
	}

	.mall-order-status.status-PendingPayment {
		color: #c07a1e;
	}

	.mall-order-status.status-Completed {
		color: #8b969f;
	}

	.mall-order-status.status-Cancelled {
		color: #a6b2b8;
	}

	.mall-order-goods {
		display: flex;
		gap: 16rpx;
		margin-top: 18rpx;
	}

	.mall-order-goods-image {
		flex: 0 0 auto;
		width: 130rpx;
		height: 130rpx;
		background: #eef3f5;
		border-radius: 14rpx;
	}

	.mall-order-goods-empty {
		display: flex;
		align-items: center;
		justify-content: center;
		color: #b7c3c8;
	}

	.mall-order-goods-body {
		display: flex;
		flex: 1;
		flex-direction: column;
		min-width: 0;
	}

	.mall-order-goods-name {
		display: -webkit-box;
		overflow: hidden;
		color: #1e252b;
		font-size: 25rpx;
		font-weight: 600;
		line-height: 34rpx;
		-webkit-box-orient: vertical;
		-webkit-line-clamp: 2;
	}

	.mall-order-goods-sku {
		margin-top: 8rpx;
		color: #8b969f;
		font-size: 21rpx;
	}

	.mall-order-goods-amount {
		display: flex;
		flex: 0 0 auto;
		flex-direction: column;
		align-items: flex-end;
	}

	.mall-order-goods-price {
		color: #1e252b;
		font-size: 27rpx;
		font-weight: 700;
	}

	.mall-order-goods-count {
		margin-top: 8rpx;
		color: #9aa8ae;
		font-size: 20rpx;
	}

	.mall-order-card-foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 18rpx;
		padding-top: 16rpx;
		border-top: 1rpx solid #eef1f3;
	}

	.mall-order-time {
		color: #9aa8ae;
		font-size: 20rpx;
	}

	.mall-order-actions {
		display: flex;
		gap: 12rpx;
	}

	.mall-btn-sm {
		height: 58rpx;
		margin: 0;
		padding: 0 24rpx;
		border-radius: 29rpx;
		font-size: 23rpx;
		line-height: 58rpx;
	}

	.mall-btn-sm::after {
		display: none;
	}

	.mall-btn-ghost {
		color: var(--proto-primary-dark, #006a6a);
		background: #eaf8f8;
	}

	.mall-btn-primary {
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
	}

	.mall-orders-more {
		padding: 24rpx 0 40rpx;
		color: #9aa8ae;
		font-size: 21rpx;
		text-align: center;
	}
</style>
