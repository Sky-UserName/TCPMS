<template>
	<view class="proto-page mall-checkout-page">
		<ProtoHeader title="确认订单" title-align="center" theme="green" back />

		<view v-if="loading" class="mall-checkout-hint">正在准备订单…</view>

		<template v-else>
			<view class="mall-address-card" @tap="pickAddress">
				<view v-if="address" class="mall-address-body">
					<view class="mall-address-title">
						<text class="mall-address-name">{{ address.receiverName }}</text>
						<text class="mall-address-phone">{{ address.phone }}</text>
						<text v-if="address.isDefault" class="mall-address-tag">默认</text>
					</view>
					<text class="mall-address-detail">{{ address.fullAddress }}</text>
				</view>
				<view v-else class="mall-address-empty">
					<ProtoIcon name="location" :size="36" />
					<text>新增收货地址</text>
				</view>
				<ProtoIcon name="chevron-right" :size="24" />
			</view>

			<view class="mall-order-card">
				<view v-for="item in items" :key="item.skuId" class="mall-order-item">
					<image v-if="item.coverImage" class="mall-order-image" :src="asset(item.coverImage)" mode="aspectFill" />
					<view v-else class="mall-order-image mall-order-image-empty"><ProtoIcon name="store" :size="38" /></view>
					<view class="mall-order-body">
						<text class="mall-order-name">{{ item.productName }}</text>
						<text class="mall-order-sku">{{ item.skuName }}</text>
						<view class="mall-order-foot">
							<text class="mall-order-price">¥{{ formatYuan(item.price) }}</text>
							<text class="mall-order-qty">×{{ item.quantity }}</text>
						</view>
					</view>
				</view>

				<view v-if="source === 'buyNow' && skuOptions.length" class="mall-order-spec">
					<text class="mall-order-spec-label">规格</text>
					<view class="mall-sku-list">
						<view
							v-for="sku in skuOptions"
							:key="sku.id"
							class="mall-sku-item"
							:class="{ active: selectedSkuId === sku.id, disabled: sku.soldOut }"
							@tap="selectSku(sku)"
						>{{ sku.name }}</view>
					</view>
				</view>

				<view v-if="source === 'buyNow'" class="mall-order-qty-row">
					<text class="mall-order-spec-label">数量</text>
					<view class="mall-stepper">
						<view class="mall-stepper-btn" :class="{ disabled: singleQuantity <= 1 }" @tap="changeSingleQuantity(-1)">
							<ProtoIcon name="minus" :size="20" />
						</view>
						<text class="mall-stepper-value">{{ singleQuantity }}</text>
						<view class="mall-stepper-btn" :class="{ disabled: singleQuantity >= singleMax }" @tap="changeSingleQuantity(1)">
							<ProtoIcon name="plus" :size="20" />
						</view>
					</view>
				</view>
			</view>

			<view class="mall-order-card">
				<view class="mall-amount-row">
					<text>商品小计</text>
					<text>¥{{ formatYuan(productAmount) }}</text>
				</view>
				<view class="mall-amount-row">
					<text>运费</text>
					<text>{{ freight ? `¥${formatYuan(freight)}` : '包邮' }}</text>
				</view>
				<view class="mall-amount-row mall-amount-total">
					<text>合计</text>
					<text class="mall-amount-value">¥{{ formatYuan(totalAmount) }}</text>
				</view>
				<text class="mall-freight-tip">满 ¥99 包邮，当前{{ freight ? '未满' : '已满' }}包邮门槛</text>
			</view>

			<view class="mall-order-card">
				<text class="mall-note-label">订单备注</text>
				<input v-model="note" class="mall-note-input" maxlength="50" placeholder="选填，如配送时间、放置位置" placeholder-class="mall-note-placeholder" />
			</view>

			<view class="mall-checkout-space"></view>

			<view class="mall-checkout-bar">
				<view class="mall-checkout-total">
					<text class="mall-checkout-label">合计</text>
					<text class="mall-price-symbol">¥</text>
					<text class="mall-price-value">{{ formatYuan(totalAmount) }}</text>
				</view>
				<button class="mall-submit" hover-class="none" :disabled="submitting || !items.length" @tap="submit">
					{{ submitting ? '提交中…' : '提交订单' }}
				</button>
			</view>
		</template>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import {
		createMallOrder,
		fetchMallAddresses,
		fetchMallProduct,
		getApiAssetUrl,
		mockPayMallOrder,
		payMallOrder
	} from '@/common/api.js'
	import { ALLOW_MOCK_PAY } from '@/common/env.js'
	import { formatYuan, getCart, removeFromCart } from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	const FREE_SHIPPING_CENTS = 9900
	const FREIGHT_CENTS = 1200
	const PICKED_ADDRESS_KEY = 'tcpms.mallPickedAddress'

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				source: 'buyNow',
				loading: true,
				submitting: false,
				address: null,
				items: [],
				skuOptions: [],
				selectedSkuId: '',
				singleQuantity: 1,
				note: ''
			}
		},
		computed: {
			productAmount() {
				return this.items.reduce((total, item) => total + item.price * item.quantity, 0)
			},
			freight() {
				if (!this.items.length) return 0
				return Math.round(this.productAmount * 100) >= FREE_SHIPPING_CENTS ? 0 : FREIGHT_CENTS / 100
			},
			totalAmount() {
				return this.productAmount + this.freight
			},
			singleMax() {
				const item = this.items[0]
				if (!item) return 1
				return Math.max(1, Math.min(99, item.stock || 99))
			}
		},
		async onLoad(options = {}) {
			this.source = String(options.source || 'buyNow')
			if (this.source === 'buyNow') {
				await this.loadBuyNow(options)
			} else {
				await this.loadCartItems()
			}
			await this.loadDefaultAddress()
			this.loading = false
		},
		onShow() {
			// 地址页选完后写进 storage，回到本页时取一次并立即清掉，避免下次进来串地址。
			try {
				const picked = uni.getStorageSync(PICKED_ADDRESS_KEY)
				if (picked && picked.id) {
					this.address = picked
					uni.removeStorageSync(PICKED_ADDRESS_KEY)
				}
			} catch (error) {
				// 读不到就用默认地址
			}
		},
		methods: {
			formatYuan,
			asset(url) {
				return getApiAssetUrl(url)
			},
			async loadBuyNow(options) {
				const productId = String(options.productId || '')
				const skuId = String(options.skuId || '')
				const quantity = Math.max(1, Number(options.quantity) || 1)
				if (!productId || !skuId) {
					showToast('商品信息不完整，请重新选择')
					return
				}
				try {
					const product = await fetchMallProduct(productId)
					this.skuOptions = product?.skus || []
					const sku = this.skuOptions.find((item) => item.id === skuId) || this.skuOptions[0]
					if (!sku) {
						showToast('该商品暂时无货')
						return
					}
					this.selectedSkuId = sku.id
					this.singleQuantity = Math.min(quantity, Math.max(1, sku.stock))
					this.items = [{
						skuId: sku.id,
						productId: product.id,
						productName: product.name,
						skuName: sku.name,
						price: sku.price,
						coverImage: product.coverImage,
						stock: sku.stock,
						quantity: this.singleQuantity
					}]
				} catch (error) {
					showToast(error?.message || '商品加载失败')
				}
			},
			async loadCartItems() {
				const checked = getCart().filter((item) => item.checked)
				if (!checked.length) {
					showToast('请先在购物车选择商品')
					uni.navigateBack({ fail: () => goPage('/pages/mall/cart') })
					return
				}
				this.items = checked
			},
			async loadDefaultAddress() {
				try {
					const list = await fetchMallAddresses()
					if (!list.length) return
					this.address = list.find((item) => item.isDefault) || list[0]
				} catch (error) {
					// 地址加载失败不阻断下单，用户仍可点地址卡去新增
				}
			},
			pickAddress() {
				goPage('/pages/mall/address/list?select=1')
			},
			selectSku(sku) {
				if (sku.soldOut) {
					showToast('该规格已售罄')
					return
				}
				this.selectedSkuId = sku.id
				const quantity = Math.min(this.singleQuantity, Math.max(1, sku.stock))
				this.singleQuantity = quantity
				const current = this.items[0]
				if (!current) return
				this.items = [{
					...current,
					skuId: sku.id,
					skuName: sku.name,
					price: sku.price,
					stock: sku.stock,
					quantity
				}]
			},
			changeSingleQuantity(step) {
				const next = this.singleQuantity + step
				if (next < 1) return
				if (next > this.singleMax) {
					showToast('超过可购买数量')
					return
				}
				this.singleQuantity = next
				const current = this.items[0]
				if (current) current.quantity = next
				this.items = [...this.items]
			},
			async submit() {
				if (this.submitting) return
				if (!this.address?.id) {
					showToast('请先选择收货地址')
					return
				}
				if (!this.items.length) {
					showToast('没有可结算的商品')
					return
				}
				this.submitting = true
				try {
					const created = await createMallOrder({
						addressId: this.address.id,
						source: this.source,
						note: this.note.trim(),
						items: this.items.map((item) => ({ skuId: item.skuId, quantity: item.quantity }))
					})
					if (this.source === 'cart') {
						this.items.forEach((item) => removeFromCart(item.skuId))
					}
					await this.pay(created.id)
				} catch (error) {
					showToast(error?.message || '下单失败，请稍后重试')
				} finally {
					this.submitting = false
				}
			},
			async pay(orderId) {
				if (!orderId) {
					showToast('订单创建异常，请到商城订单查看')
					return
				}
				try {
					const payment = await payMallOrder(orderId)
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
					uni.redirectTo({ url: `/pages/mall/pay-result?status=success&id=${orderId}` })
				} catch (error) {
					// 本地联调兜底：微信支付没配好时，允许用模拟支付把流程走完。
					const isApiError = Boolean(error?.code) && !error?.errMsg
					if (ALLOW_MOCK_PAY && isApiError && error.code === 'wechat_pay_not_configured') {
						const confirmed = await new Promise((resolve) => {
							uni.showModal({
								title: '微信支付未配置',
								content: '开发环境下可用模拟支付继续联调，订单会直接进入待发货。',
								confirmText: '模拟支付',
								cancelText: '稍后支付',
								success: (res) => resolve(Boolean(res.confirm)),
								fail: () => resolve(false)
							})
						})
						if (confirmed) {
							try {
								await mockPayMallOrder(orderId)
								uni.redirectTo({ url: `/pages/mall/pay-result?status=success&id=${orderId}` })
								return
							} catch (mockError) {
								showToast(mockError?.message || '模拟支付失败')
							}
						}
					}
					// 支付没走完不影响订单：订单已创建并锁库存，用户可到「待付款」继续支付。
					uni.redirectTo({ url: `/pages/mall/pay-result?status=pending&id=${orderId}` })
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-checkout-page {
		background: #f4f7f8;
	}

	.mall-checkout-hint {
		padding: 120rpx 0;
		color: #8b969f;
		font-size: 24rpx;
		text-align: center;
	}

	.mall-address-card {
		display: flex;
		align-items: center;
		gap: 16rpx;
		margin: 16rpx 20rpx 0;
		padding: 26rpx 24rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.mall-address-body {
		flex: 1;
		min-width: 0;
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

	.mall-address-tag {
		padding: 2rpx 10rpx;
		color: var(--proto-primary-dark, #006a6a);
		background: #eaf8f8;
		border-radius: 8rpx;
		font-size: 18rpx;
	}

	.mall-address-detail {
		display: block;
		margin-top: 10rpx;
		color: #4a565d;
		font-size: 24rpx;
		line-height: 1.5;
	}

	.mall-address-empty {
		display: flex;
		flex: 1;
		align-items: center;
		gap: 12rpx;
		color: var(--proto-primary-dark, #006a6a);
		font-size: 26rpx;
		font-weight: 600;
	}

	.mall-order-card {
		margin: 16rpx 20rpx 0;
		padding: 22rpx;
		background: #ffffff;
		border-radius: 20rpx;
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

	.mall-order-spec,
	.mall-order-qty-row {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		margin-top: 20rpx;
		padding-top: 20rpx;
		border-top: 1rpx solid #eef1f3;
	}

	.mall-order-qty-row {
		align-items: center;
	}

	.mall-order-spec-label {
		flex: 0 0 auto;
		color: #5c6f76;
		font-size: 24rpx;
	}

	.mall-sku-list {
		display: flex;
		flex: 1;
		flex-wrap: wrap;
		justify-content: flex-end;
		gap: 12rpx;
	}

	.mall-sku-item {
		padding: 10rpx 22rpx;
		color: #4a565d;
		background: #f5f8fa;
		border: 1rpx solid transparent;
		border-radius: 12rpx;
		font-size: 23rpx;
	}

	.mall-sku-item.active {
		color: var(--proto-primary-dark, #006a6a);
		background: #eaf8f8;
		border-color: var(--proto-primary, #2aa9a9);
	}

	.mall-sku-item.disabled {
		opacity: 0.45;
	}

	.mall-stepper {
		display: flex;
		align-items: center;
		gap: 6rpx;
	}

	.mall-stepper-btn {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 48rpx;
		height: 48rpx;
		background: #f5f8fa;
		border-radius: 10rpx;
	}

	.mall-stepper-btn.disabled {
		opacity: 0.4;
	}

	.mall-stepper-value {
		min-width: 64rpx;
		color: #1e252b;
		font-size: 25rpx;
		text-align: center;
	}

	.mall-amount-row {
		display: flex;
		align-items: center;
		justify-content: space-between;
		padding: 10rpx 0;
		color: #5c6f76;
		font-size: 24rpx;
	}

	.mall-amount-total {
		margin-top: 6rpx;
		padding-top: 18rpx;
		color: #1e252b;
		font-size: 26rpx;
		font-weight: 600;
		border-top: 1rpx solid #eef1f3;
	}

	.mall-amount-value {
		color: #e05252;
		font-size: 30rpx;
	}

	.mall-freight-tip {
		display: block;
		margin-top: 10rpx;
		color: #9aa8ae;
		font-size: 20rpx;
	}

	.mall-note-label {
		color: #1e252b;
		font-size: 25rpx;
		font-weight: 600;
	}

	.mall-note-input {
		height: 68rpx;
		margin-top: 12rpx;
		color: #1e252b;
		font-size: 24rpx;
	}

	.mall-note-placeholder {
		color: #a6b2b8;
		font-size: 24rpx;
	}

	.mall-checkout-space {
		height: 160rpx;
	}

	.mall-checkout-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 20;
		display: flex;
		align-items: center;
		gap: 20rpx;
		padding: 16rpx 24rpx;
		padding-bottom: calc(16rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		box-shadow: 0 -6rpx 20rpx rgba(31, 61, 74, 0.08);
	}

	.mall-checkout-total {
		display: flex;
		flex: 1;
		align-items: baseline;
		gap: 4rpx;
	}

	.mall-checkout-label {
		margin-right: 4rpx;
		color: #5c6f76;
		font-size: 22rpx;
	}

	.mall-price-symbol {
		color: #e05252;
		font-size: 22rpx;
		font-weight: 700;
	}

	.mall-price-value {
		color: #e05252;
		font-size: 38rpx;
		font-weight: 700;
	}

	.mall-submit {
		flex: 0 0 auto;
		height: 82rpx;
		margin: 0;
		padding: 0 46rpx;
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 41rpx;
		font-size: 27rpx;
		font-weight: 600;
		line-height: 82rpx;
	}

	.mall-submit::after {
		display: none;
	}

	.mall-submit[disabled] {
		opacity: 0.5;
	}
</style>
