<template>
	<view class="proto-page mall-pay-result-page">
		<ProtoHeader title="支付结果" title-align="center" theme="green" back />

		<view class="mall-result-card">
			<view class="mall-result-icon" :class="status">
				<ProtoIcon :name="status === 'success' ? 'check' : 'clock'" :size="56" tone="white" />
			</view>
			<text class="mall-result-title">{{ title }}</text>
			<text class="mall-result-desc">{{ description }}</text>
			<text v-if="order" class="mall-result-amount">¥{{ formatYuan(order.totalAmount) }}</text>
		</view>

		<view class="mall-result-actions">
			<button v-if="status !== 'success'" class="mall-btn mall-btn-primary" hover-class="none" :disabled="paying" @tap="retryPay">
				{{ paying ? '支付中…' : '继续支付' }}
			</button>
			<button class="mall-btn mall-btn-ghost" hover-class="none" @tap="goOrder">查看订单</button>
			<button class="mall-btn mall-btn-ghost" hover-class="none" @tap="goMall">继续逛逛</button>
		</view>

		<view class="mall-result-tip">如有疑问可联系在线客服，或在「我的 - 商城订单」中查看订单状态</view>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchMallOrder, payMallOrder } from '@/common/api.js'
	import { formatYuan } from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				status: 'pending',
				orderId: '',
				order: null,
				paying: false
			}
		},
		computed: {
			title() {
				if (this.status === 'success') return '支付成功'
				if (this.status === 'fail') return '支付未完成'
				return '订单待支付'
			},
			description() {
				if (this.status === 'success') return '商家会尽快为你打包发货'
				if (this.status === 'fail') return '支付未成功，可稍后继续支付'
				return '订单已创建，请在 30 分钟内完成支付'
			}
		},
		async onLoad(options = {}) {
			this.status = String(options.status || 'pending')
			this.orderId = String(options.id || '')
			if (!this.orderId) return
			try {
				this.order = await fetchMallOrder(this.orderId)
				if (this.order?.status && this.order.status !== 'PendingPayment') {
					this.status = 'success'
				}
			} catch (error) {
				// 订单详情拿不到不影响结果页展示
			}
		},
		methods: {
			formatYuan,
			goOrder() {
				if (!this.orderId) {
					goPage('/pages/mall/order/list')
					return
				}
				uni.redirectTo({
					url: `/pages/mall/order/detail?id=${this.orderId}`,
					fail: () => goPage(`/pages/mall/order/detail?id=${this.orderId}`)
				})
			},
			goMall() {
				uni.switchTab({ url: '/pages/mall/index', fail: () => goPage('/pages/mall/index') })
			},
			async retryPay() {
				if (!this.orderId || this.paying) return
				this.paying = true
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
					this.status = 'success'
					showToast('支付成功')
				} catch (error) {
					showToast(error?.message || error?.errMsg || '支付未完成')
				} finally {
					this.paying = false
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-pay-result-page {
		background: #f4f7f8;
	}

	.mall-result-card {
		display: flex;
		align-items: center;
		flex-direction: column;
		margin: 40rpx 20rpx 0;
		padding: 56rpx 30rpx 44rpx;
		background: #ffffff;
		border-radius: 22rpx;
	}

	.mall-result-icon {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 108rpx;
		height: 108rpx;
		background: #c07a1e;
		border-radius: 54rpx;
	}

	.mall-result-icon.success {
		background: var(--proto-primary, #2aa9a9);
	}

	.mall-result-title {
		margin-top: 24rpx;
		color: #1e252b;
		font-size: 34rpx;
		font-weight: 700;
	}

	.mall-result-desc {
		margin-top: 12rpx;
		color: #7c8b93;
		font-size: 23rpx;
		text-align: center;
	}

	.mall-result-amount {
		margin-top: 20rpx;
		color: #e05252;
		font-size: 44rpx;
		font-weight: 700;
	}

	.mall-result-actions {
		display: flex;
		flex-direction: column;
		gap: 16rpx;
		padding: 34rpx 20rpx 0;
	}

	.mall-btn {
		height: 84rpx;
		border-radius: 42rpx;
		font-size: 27rpx;
		font-weight: 600;
		line-height: 84rpx;
	}

	.mall-btn::after {
		display: none;
	}

	.mall-btn-primary {
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
	}

	.mall-btn-ghost {
		color: var(--proto-primary-dark, #006a6a);
		background: #ffffff;
	}

	.mall-result-tip {
		padding: 40rpx 40rpx 0;
		color: #9aa8ae;
		font-size: 21rpx;
		line-height: 1.6;
		text-align: center;
	}
</style>
