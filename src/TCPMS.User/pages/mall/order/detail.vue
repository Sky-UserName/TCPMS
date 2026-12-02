<template>
	<view class="proto-page mall-order-detail-page">
		<ProtoHeader title="订单详情" title-align="center" theme="green" back />

		<view v-if="loading" class="mall-detail-hint">正在加载…</view>
		<view v-else-if="!order" class="mall-detail-hint">订单不存在</view>

		<template v-else>
			<view class="mall-status-banner" :class="`status-${order.status}`">
				<text class="mall-status-title">{{ order.statusLabel }}</text>
				<text v-if="order.status === 'PendingPayment'" class="mall-status-desc">
					{{ countdownText }}
				</text>
				<text v-else-if="order.status === 'PendingShipment'" class="mall-status-desc">商家正在打包，请耐心等待</text>
				<text v-else-if="order.status === 'PendingReceipt'" class="mall-status-desc">商品已发出，收到后请确认收货</text>
				<text v-else-if="order.status === 'Completed'" class="mall-status-desc">交易已完成，感谢支持</text>
				<text v-else-if="order.status === 'Cancelled'" class="mall-status-desc">订单已关闭</text>
			</view>

			<view class="mall-detail-card">
				<view class="mall-address-title">
					<text class="mall-address-name">{{ order.receiverName }}</text>
					<text class="mall-address-phone">{{ order.receiverPhone }}</text>
				</view>
				<text class="mall-address-detail">{{ order.fullAddress }}</text>
			</view>

			<view v-if="order.expressNumber" class="mall-detail-card">
				<view class="mall-express-row">
					<text class="mall-express-label">物流</text>
					<view class="mall-express-copy">
						<text class="mall-express-company">{{ order.expressCompany || '快递' }}</text>
						<text class="mall-express-number" @tap="copyExpress">{{ order.expressNumber }}</text>
					</view>
				</view>
			</view>

			<view class="mall-detail-card">
				<view v-for="item in order.items" :key="item.skuId" class="mall-order-item">
					<image v-if="item.coverImage" class="mall-order-image" :src="asset(item.coverImage)" mode="aspectFill" />
					<view v-else class="mall-order-image mall-order-image-empty"><ProtoIcon name="store" :size="38" /></view>
					<view class="mall-order-body">
						<text class="mall-order-name">{{ item.name }}</text>
						<text class="mall-order-sku">{{ item.skuName }}</text>
						<view class="mall-order-foot">
							<text class="mall-order-price">¥{{ formatYuan(item.price) }}</text>
							<text class="mall-order-qty">×{{ item.quantity }}</text>
						</view>
					</view>
				</view>
			</view>

			<view class="mall-detail-card">
				<view class="mall-amount-row"><text>商品小计</text><text>¥{{ formatYuan(order.productAmount) }}</text></view>
				<view class="mall-amount-row"><text>运费</text><text>{{ order.freight ? `¥${formatYuan(order.freight)}` : '包邮' }}</text></view>
				<view class="mall-amount-row mall-amount-total"><text>实付</text><text class="mall-amount-value">¥{{ formatYuan(order.totalAmount) }}</text></view>
			</view>

			<view class="mall-detail-card">
				<view class="mall-meta-row"><text>订单编号</text><text class="mall-meta-value" @tap="copyOrderNumber">{{ order.orderNumber }}</text></view>
				<view class="mall-meta-row"><text>下单时间</text><text class="mall-meta-value">{{ formatTime(order.createdAt) }}</text></view>
				<view v-if="order.paidAt" class="mall-meta-row"><text>支付时间</text><text class="mall-meta-value">{{ formatTime(order.paidAt) }}</text></view>
				<view v-if="order.note" class="mall-meta-row"><text>备注</text><text class="mall-meta-value">{{ order.note }}</text></view>
			</view>

			<view class="mall-detail-space"></view>

			<view class="mall-detail-bar">
				<button v-if="order.status === 'PendingPayment'" class="mall-btn mall-btn-ghost" hover-class="none" @tap="cancel">取消订单</button>
				<button v-if="order.status === 'PendingPayment'" class="mall-btn mall-btn-primary" hover-class="none" @tap="pay">去支付</button>
				<button v-if="order.status === 'PendingReceipt'" class="mall-btn mall-btn-primary" hover-class="none" @tap="confirm">确认收货</button>
				<button v-if="order.status === 'Completed' || order.status === 'Cancelled'" class="mall-btn mall-btn-ghost" hover-class="none" @tap="buyAgain">再次购买</button>
			</view>
		</template>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { cancelMallOrder, confirmMallOrder, fetchMallOrder, getApiAssetUrl, payMallOrder } from '@/common/api.js'
	import { formatYuan } from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				orderId: '',
				order: null,
				loading: true,
				now: Date.now(),
				timer: null
			}
		},
		computed: {
			countdownText() {
				if (!this.order?.paymentExpiresAt) return ''
				const expire = new Date(this.order.paymentExpiresAt).getTime()
				if (!Number.isFinite(expire)) return ''
				const left = expire - this.now
				if (left <= 0) return '支付时间已过，订单将自动关闭'
				const minutes = Math.floor(left / 60000)
				const seconds = Math.floor((left % 60000) / 1000)
				return `请在 ${minutes} 分 ${String(seconds).padStart(2, '0')} 秒内完成支付`
			}
		},
		onLoad(options = {}) {
			this.orderId = String(options.id || '')
			this.loadOrder()
		},
		onShow() {
			if (this.order) this.loadOrder()
		},
		onUnload() {
			if (this.timer) clearInterval(this.timer)
		},
		methods: {
			formatYuan,
			asset(url) {
				return getApiAssetUrl(url)
			},
			formatTime(value) {
				if (!value) return '—'
				const date = new Date(value)
				if (Number.isNaN(date.getTime())) return '—'
				const pad = (input) => String(input).padStart(2, '0')
				return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`
			},
			async loadOrder() {
				if (!this.orderId) {
					this.loading = false
					return
				}
				try {
					this.order = await fetchMallOrder(this.orderId)
					this.startTimer()
				} catch (error) {
					showToast(error?.message || '订单加载失败')
				} finally {
					this.loading = false
				}
			},
			startTimer() {
				if (this.timer) return
				if (this.order?.status !== 'PendingPayment') return
				this.timer = setInterval(() => {
					this.now = Date.now()
				}, 1000)
			},
			copyOrderNumber() {
				uni.setClipboardData({ data: this.order?.orderNumber || '', success: () => showToast('订单号已复制') })
			},
			copyExpress() {
				uni.setClipboardData({ data: this.order?.expressNumber || '', success: () => showToast('运单号已复制') })
			},
			cancel() {
				uni.showModal({
					title: '取消订单',
					content: '取消后库存会释放，确定取消吗？',
					success: async (result) => {
						if (!result.confirm) return
						try {
							await cancelMallOrder(this.orderId)
							showToast('订单已取消')
							this.loadOrder()
						} catch (error) {
							showToast(error?.message || '取消失败')
						}
					}
				})
			},
			confirm() {
				uni.showModal({
					title: '确认收货',
					content: '确认已收到商品？',
					success: async (result) => {
						if (!result.confirm) return
						try {
							await confirmMallOrder(this.orderId)
							showToast('已确认收货')
							this.loadOrder()
						} catch (error) {
							showToast(error?.message || '操作失败')
						}
					}
				})
			},
			async pay() {
				try {
					const payment = await payMallOrder(this.orderId)
					await new Promise((resolve, reject) => {
						uni.requestPayment({
							provider: 'wxpay',
							timeStamp: payment.timeStamp,
							nonceStr: payment.nonceStr,
							package: payment.package,
							signType: payment.signType,
							paySign: payment.paySign,
							success: resolve,
							fail: reject
						})
					})
					showToast('支付成功')
					this.loadOrder()
				} catch (error) {
					showToast(error?.message || error?.errMsg || '支付未完成')
				}
			},
			buyAgain() {
				const item = this.order?.items?.[0]
				if (!item?.productId) {
					showToast('商品信息不可用')
					return
				}
				goPage(`/pages/mall/detail?id=${item.productId}`)
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-order-detail-page {
		background: #f4f7f8;
	}

	.mall-detail-hint {
		padding: 120rpx 0;
		color: #8b969f;
		font-size: 24rpx;
		text-align: center;
	}

	.mall-status-banner {
		margin: 16rpx 20rpx 0;
		padding: 30rpx 26rpx;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 20rpx;
	}

	.mall-status-banner.status-Cancelled {
		background: #93a3a9;
	}

	.mall-status-banner.status-Completed {
		background: #7f9aa0;
	}

	.mall-status-title {
		display: block;
		color: #ffffff;
		font-size: 32rpx;
		font-weight: 700;
	}

	.mall-status-desc {
		display: block;
		margin-top: 10rpx;
		color: rgba(255, 255, 255, 0.9);
		font-size: 23rpx;
	}

	.mall-detail-card {
		margin: 16rpx 20rpx 0;
		padding: 22rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.mall-address-title {
		display: flex;
		align-items: center;
		gap: 12rpx;
	}

	.mall-address-name {
		color: #1e252b;
		font-size: 27rpx;
		font-weight: 700;
	}

	.mall-address-phone {
		color: #5c6f76;
		font-size: 24rpx;
	}

	.mall-address-detail {
		display: block;
		margin-top: 10rpx;
		color: #4a565d;
		font-size: 24rpx;
		line-height: 1.5;
	}

	.mall-express-row {
		display: flex;
		align-items: center;
		gap: 16rpx;
	}

	.mall-express-label {
		color: #8b969f;
		font-size: 23rpx;
	}

	.mall-express-copy {
		display: flex;
		flex: 1;
		align-items: center;
		justify-content: space-between;
	}

	.mall-express-company {
		color: #1e252b;
		font-size: 24rpx;
	}

	.mall-express-number {
		color: var(--proto-primary-dark, #006a6a);
		font-size: 23rpx;
	}

	.mall-order-item {
		display: flex;
		gap: 16rpx;
		margin-bottom: 18rpx;
	}

	.mall-order-item:last-child {
		margin-bottom: 0;
	}

	.mall-order-image {
		flex: 0 0 auto;
		width: 140rpx;
		height: 140rpx;
		background: #eef3f5;
		border-radius: 14rpx;
	}

	.mall-order-image-empty {
		display: flex;
		align-items: center;
		justify-content: center;
		color: #b7c3c8;
	}

	.mall-order-body {
		display: flex;
		flex: 1;
		flex-direction: column;
		min-width: 0;
	}

	.mall-order-name {
		color: #1e252b;
		font-size: 26rpx;
		font-weight: 600;
		line-height: 1.4;
	}

	.mall-order-sku {
		margin-top: 8rpx;
		color: #8b969f;
		font-size: 22rpx;
	}

	.mall-order-foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: auto;
	}

	.mall-order-price {
		color: #e05252;
		font-size: 26rpx;
		font-weight: 600;
	}

	.mall-order-qty {
		color: #7c8b93;
		font-size: 23rpx;
	}

	.mall-amount-row {
		display: flex;
		align-items: center;
		justify-content: space-between;
		padding: 8rpx 0;
		color: #5c6f76;
		font-size: 24rpx;
	}

	.mall-amount-total {
		margin-top: 6rpx;
		padding-top: 16rpx;
		color: #1e252b;
		font-size: 26rpx;
		font-weight: 600;
		border-top: 1rpx solid #eef1f3;
	}

	.mall-amount-value {
		color: #e05252;
		font-size: 30rpx;
	}

	.mall-meta-row {
		display: flex;
		align-items: center;
		justify-content: space-between;
		padding: 8rpx 0;
		color: #8b969f;
		font-size: 22rpx;
	}

	.mall-meta-value {
		max-width: 440rpx;
		overflow: hidden;
		color: #4a565d;
		font-size: 22rpx;
		text-align: right;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.mall-detail-space {
		height: 160rpx;
	}

	.mall-detail-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 20;
		display: flex;
		gap: 16rpx;
		padding: 16rpx 24rpx;
		padding-bottom: calc(16rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		box-shadow: 0 -6rpx 20rpx rgba(31, 61, 74, 0.08);
	}

	.mall-btn {
		flex: 1;
		height: 82rpx;
		border-radius: 41rpx;
		font-size: 27rpx;
		font-weight: 600;
		line-height: 82rpx;
	}

	.mall-btn::after {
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
</style>
