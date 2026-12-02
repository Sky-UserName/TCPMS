<template>
	<view class="proto-page mall-cart-page">
		<ProtoHeader title="购物车" title-align="center" theme="green" back />

		<ProtoEmptyState
			v-if="!items.length"
			title="购物车还是空的，去挑几件民宿好物吧"
			action-text="去逛商城"
			@action="goMall"
		/>

		<template v-else>
			<view class="mall-cart-list">
				<view v-for="item in items" :key="item.skuId" class="mall-cart-item">
					<view class="mall-check" :class="{ checked: item.checked }" @tap="toggleItem(item)">
						<ProtoIcon v-if="item.checked" name="check" :size="20" tone="white" />
					</view>
					<image v-if="item.coverImage" class="mall-cart-image" :src="asset(item.coverImage)" mode="aspectFill" @tap="goDetail(item)" />
					<view v-else class="mall-cart-image mall-cart-image-empty" @tap="goDetail(item)">
						<ProtoIcon name="store" :size="40" />
					</view>
					<view class="mall-cart-body">
						<text class="mall-cart-name" @tap="goDetail(item)">{{ item.productName }}</text>
						<text class="mall-cart-sku">{{ item.skuName }}</text>
						<view class="mall-cart-foot">
							<view class="mall-cart-price">
								<text class="mall-price-symbol">¥</text>
								<text class="mall-price-value">{{ formatYuan(item.price) }}</text>
							</view>
							<view class="mall-stepper">
								<view class="mall-stepper-btn" :class="{ disabled: item.quantity <= 1 }" @tap="changeQuantity(item, -1)">
									<ProtoIcon name="minus" :size="20" />
								</view>
								<text class="mall-stepper-value">{{ item.quantity }}</text>
								<view class="mall-stepper-btn" :class="{ disabled: item.quantity >= maxOf(item) }" @tap="changeQuantity(item, 1)">
									<ProtoIcon name="plus" :size="20" />
								</view>
							</view>
						</view>
					</view>
					<view class="mall-cart-remove" @tap="removeItem(item)">
						<ProtoIcon name="close" :size="20" />
					</view>
				</view>
			</view>

			<view class="mall-cart-space"></view>

			<view class="mall-cart-bar">
				<view class="mall-check-all" @tap="toggleAll">
					<view class="mall-check" :class="{ checked: allChecked }">
						<ProtoIcon v-if="allChecked" name="check" :size="20" tone="white" />
					</view>
					<text>全选</text>
				</view>
				<view class="mall-cart-total">
					<text class="mall-cart-total-label">合计</text>
					<text class="mall-price-symbol">¥</text>
					<text class="mall-price-value">{{ formatYuan(checkedAmount) }}</text>
				</view>
				<button class="mall-cart-submit" hover-class="none" :disabled="!checkedCount" @tap="checkout">去结算({{ checkedCount }})</button>
			</view>
		</template>
	</view>
</template>

<script>
	import ProtoEmptyState from '@/components/ProtoEmptyState.vue'
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { getApiAssetUrl } from '@/common/api.js'
	import {
		formatYuan,
		getCart,
		removeFromCart,
		saveCart,
		toggleCartAll,
		toggleCartChecked,
		updateCartQuantity
	} from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoEmptyState, ProtoHeader, ProtoIcon },
		data() {
			return {
				items: []
			}
		},
		computed: {
			allChecked() {
				return this.items.length > 0 && this.items.every((item) => item.checked)
			},
			checkedItems() {
				return this.items.filter((item) => item.checked)
			},
			checkedCount() {
				return this.checkedItems.reduce((total, item) => total + item.quantity, 0)
			},
			checkedAmount() {
				return this.checkedItems.reduce((total, item) => total + item.price * item.quantity, 0)
			}
		},
		onShow() {
			this.items = getCart()
		},
		methods: {
			formatYuan,
			asset(url) {
				return getApiAssetUrl(url)
			},
			maxOf(item) {
				return Math.max(1, Math.min(99, item.stock || 99))
			},
			toggleItem(item) {
				this.items = toggleCartChecked(item.skuId, !item.checked)
			},
			toggleAll() {
				this.items = toggleCartAll(!this.allChecked)
			},
			changeQuantity(item, step) {
				const next = item.quantity + step
				if (next < 1) return
				if (next > this.maxOf(item)) {
					showToast('超过可购买数量')
					return
				}
				this.items = updateCartQuantity(item.skuId, next)
			},
			removeItem(item) {
				uni.showModal({
					title: '移除商品',
					content: `确定从购物车移除「${item.productName}」吗？`,
					success: (result) => {
						if (!result.confirm) return
						this.items = removeFromCart(item.skuId)
					}
				})
			},
			goDetail(item) {
				if (!item.productId) return
				goPage(`/pages/mall/detail?id=${item.productId}`)
			},
			goMall() {
				uni.switchTab({ url: '/pages/mall/index', fail: () => goPage('/pages/mall/index') })
			},
			checkout() {
				if (!this.checkedCount) {
					showToast('请先勾选商品')
					return
				}
				// 购物车结算走 cart 来源，购买页只允许改数量，不允许改规格。
				saveCart(this.items)
				goPage('/pages/mall/checkout?source=cart')
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-cart-page {
		background: #f4f7f8;
	}

	.mall-cart-list {
		padding: 12rpx 20rpx 0;
	}

	.mall-cart-item {
		position: relative;
		display: flex;
		align-items: center;
		gap: 16rpx;
		margin-bottom: 16rpx;
		padding: 18rpx;
		background: #ffffff;
		border-radius: 18rpx;
	}

	.mall-check {
		display: flex;
		flex: 0 0 auto;
		align-items: center;
		justify-content: center;
		width: 38rpx;
		height: 38rpx;
		background: #ffffff;
		border: 2rpx solid #cfd8dc;
		border-radius: 19rpx;
	}

	.mall-check.checked {
		background: var(--proto-primary, #2aa9a9);
		border-color: var(--proto-primary, #2aa9a9);
	}

	.mall-cart-image {
		flex: 0 0 auto;
		width: 150rpx;
		height: 150rpx;
		background: #eef3f5;
		border-radius: 14rpx;
	}

	.mall-cart-image-empty {
		display: flex;
		align-items: center;
		justify-content: center;
		color: #b7c3c8;
	}

	.mall-cart-body {
		display: flex;
		flex: 1;
		flex-direction: column;
		min-width: 0;
	}

	.mall-cart-name {
		display: -webkit-box;
		overflow: hidden;
		color: #1e252b;
		font-size: 25rpx;
		font-weight: 600;
		line-height: 34rpx;
		-webkit-box-orient: vertical;
		-webkit-line-clamp: 2;
	}

	.mall-cart-sku {
		margin-top: 6rpx;
		color: #8b969f;
		font-size: 21rpx;
	}

	.mall-cart-foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 14rpx;
	}

	.mall-cart-price {
		display: flex;
		align-items: baseline;
		gap: 4rpx;
	}

	.mall-price-symbol {
		color: #e05252;
		font-size: 20rpx;
		font-weight: 700;
	}

	.mall-price-value {
		color: #e05252;
		font-size: 30rpx;
		font-weight: 700;
	}

	.mall-stepper {
		display: flex;
		align-items: center;
		gap: 4rpx;
	}

	.mall-stepper-btn {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 46rpx;
		height: 46rpx;
		background: #f5f8fa;
		border-radius: 10rpx;
	}

	.mall-stepper-btn.disabled {
		opacity: 0.4;
	}

	.mall-stepper-value {
		min-width: 58rpx;
		color: #1e252b;
		font-size: 24rpx;
		text-align: center;
	}

	.mall-cart-remove {
		position: absolute;
		top: 10rpx;
		right: 10rpx;
		padding: 8rpx;
	}

	.mall-cart-space {
		height: 170rpx;
	}

	.mall-cart-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 20;
		display: flex;
		align-items: center;
		gap: 16rpx;
		padding: 16rpx 24rpx;
		padding-bottom: calc(16rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		box-shadow: 0 -6rpx 20rpx rgba(31, 61, 74, 0.08);
	}

	.mall-check-all {
		display: flex;
		align-items: center;
		gap: 10rpx;
		color: #5c6f76;
		font-size: 23rpx;
	}

	.mall-cart-total {
		display: flex;
		flex: 1;
		align-items: baseline;
		justify-content: flex-end;
		gap: 4rpx;
	}

	.mall-cart-total-label {
		margin-right: 4rpx;
		color: #5c6f76;
		font-size: 22rpx;
	}

	.mall-cart-submit {
		flex: 0 0 auto;
		height: 76rpx;
		margin: 0;
		padding: 0 34rpx;
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 38rpx;
		font-size: 26rpx;
		font-weight: 600;
		line-height: 76rpx;
	}

	.mall-cart-submit::after {
		display: none;
	}

	.mall-cart-submit[disabled] {
		opacity: 0.5;
	}
</style>
