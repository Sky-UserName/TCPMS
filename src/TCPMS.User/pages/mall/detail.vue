<template>
	<view class="proto-page mall-detail-page">
		<ProtoHeader title="商品详情" title-align="center" theme="green" back />

		<view v-if="loading" class="mall-detail-hint">正在加载…</view>
		<view v-else-if="!product" class="mall-detail-hint">商品不存在或已下架</view>

		<template v-else>
			<swiper v-if="images.length" class="mall-detail-swiper" circular :indicator-dots="images.length > 1" indicator-color="rgba(255,255,255,0.45)" indicator-active-color="#ffffff">
				<swiper-item v-for="(image, index) in images" :key="`${image}-${index}`">
					<image class="mall-detail-image" :src="asset(image)" mode="aspectFill" />
				</swiper-item>
			</swiper>

			<view class="mall-detail-card">
				<view class="mall-detail-price-row">
					<view class="mall-detail-price">
						<text class="mall-price-symbol">¥</text>
						<text class="mall-price-value">{{ formatYuan(currentPrice) }}</text>
						<text v-if="currentOriginalPrice" class="mall-price-origin">¥{{ formatYuan(currentOriginalPrice) }}</text>
					</view>
					<text class="mall-detail-sales">已售 {{ product.sales || 0 }}</text>
				</view>
				<text class="mall-detail-name">{{ product.name }}</text>
				<text v-if="product.subtitle" class="mall-detail-subtitle">{{ product.subtitle }}</text>
			</view>

			<view class="mall-detail-card">
				<text class="mall-detail-section-title">选择规格</text>
				<view class="mall-sku-list">
					<view
						v-for="sku in product.skus"
						:key="sku.id"
						class="mall-sku-item"
						:class="{ active: selectedSkuId === sku.id, disabled: sku.soldOut }"
						@tap="selectSku(sku)"
					>
						<text class="mall-sku-name">{{ sku.name }}</text>
						<text class="mall-sku-price">¥{{ formatYuan(sku.price) }}</text>
						<text v-if="sku.soldOut" class="mall-sku-tag">售罄</text>
					</view>
				</view>

				<view class="mall-quantity-row">
					<text class="mall-detail-section-title">购买数量</text>
					<view class="mall-stepper">
						<view class="mall-stepper-btn" :class="{ disabled: quantity <= 1 }" @tap="changeQuantity(-1)">
							<ProtoIcon name="minus" :size="22" />
						</view>
						<text class="mall-stepper-value">{{ quantity }}</text>
						<view class="mall-stepper-btn" :class="{ disabled: quantity >= maxQuantity }" @tap="changeQuantity(1)">
							<ProtoIcon name="plus" :size="22" />
						</view>
					</view>
				</view>
				<text class="mall-stock-tip">{{ stockTip }}</text>
			</view>

			<view class="mall-detail-card">
				<text class="mall-detail-section-title">商品详情</text>
				<rich-text v-if="product.detailHtml" class="mall-detail-rich" :nodes="product.detailHtml"></rich-text>
				<text v-else class="mall-detail-empty">暂无详情</text>
			</view>

			<view class="mall-detail-space"></view>

			<view class="mall-buy-bar">
				<view class="mall-buy-cart" @tap="goCart">
					<ProtoIcon name="store" :size="38" />
					<text class="mall-buy-cart-label">购物车</text>
					<text v-if="cartCount" class="mall-cart-badge">{{ cartCount > 99 ? '99+' : cartCount }}</text>
				</view>
				<view class="mall-buy-actions">
					<button class="mall-btn mall-btn-ghost" hover-class="none" :disabled="!canBuy" @tap="addCurrentToCart">加入购物车</button>
					<button class="mall-btn mall-btn-primary" hover-class="none" :disabled="!canBuy" @tap="buyNow">立即购买</button>
				</view>
			</view>
		</template>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchMallProduct, getApiAssetUrl } from '@/common/api.js'
	import { addToCart, formatYuan, getCartCount } from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				productId: '',
				product: null,
				images: [],
				selectedSkuId: '',
				quantity: 1,
				loading: true,
				cartCount: 0
			}
		},
		computed: {
			selectedSku() {
				if (!this.product) return null
				return (this.product.skus || []).find((item) => item.id === this.selectedSkuId) || null
			},
			currentPrice() {
				return this.selectedSku ? this.selectedSku.price : (this.product?.price || 0)
			},
			currentOriginalPrice() {
				return this.selectedSku ? this.selectedSku.originalPrice : (this.product?.originalPrice || null)
			},
			maxQuantity() {
				const stock = this.selectedSku ? this.selectedSku.stock : 0
				return Math.max(1, Math.min(99, stock))
			},
			canBuy() {
				return Boolean(this.selectedSku) && !this.selectedSku.soldOut
			},
			stockTip() {
				if (!this.selectedSku) return '请选择规格'
				if (this.selectedSku.soldOut) return '该规格已售罄，换个规格试试'
				return `库存 ${this.selectedSku.stock} 件`
			}
		},
		onShow() {
			this.cartCount = getCartCount()
		},
		async onLoad(options = {}) {
			this.productId = String(options.id || '')
			await this.loadProduct()
		},
		methods: {
			formatYuan,
			asset(url) {
				return getApiAssetUrl(url)
			},
			// 后台富文本里图片存的是 /uploads/... 相对路径，rich-text 不会自动补域名，必须转绝对地址。
			resolveRichHtml(html) {
				const raw = String(html || '')
				if (!raw) return ''
				return raw.replace(
					/(<img\b[^>]*?\bsrc=")(\/[^"]*)(")/gi,
					(match, prefix, src, suffix) => `${prefix}${getApiAssetUrl(src)}${suffix}`
				)
			},
			async loadProduct() {
				if (!this.productId) {
					this.loading = false
					return
				}
				this.loading = true
				try {
					const data = await fetchMallProduct(this.productId)
					// 详情 HTML 里的图片需要先补全域名，否则 rich-text 会按小程序包内路径去找图。
					this.product = { ...data, detailHtml: this.resolveRichHtml(data?.detailHtml) }
					this.images = Array.isArray(data?.images) ? data.images.filter(Boolean) : []
					const firstAvailable = (data?.skus || []).find((item) => !item.soldOut)
					this.selectedSkuId = firstAvailable ? firstAvailable.id : ((data?.skus || [])[0]?.id || '')
					this.quantity = 1
				} catch (error) {
					showToast(error?.message || '商品加载失败')
				} finally {
					this.loading = false
				}
			},
			selectSku(sku) {
				if (sku.soldOut) {
					showToast('该规格已售罄')
					return
				}
				this.selectedSkuId = sku.id
				// 换规格后数量可能超过新规格库存，夹一下避免下单被拒。
				this.quantity = Math.min(this.quantity, this.maxQuantity)
			},
			changeQuantity(step) {
				const next = this.quantity + step
				if (next < 1) return
				if (next > this.maxQuantity) {
					showToast('超过可购买数量')
					return
				}
				this.quantity = next
			},
			buildCartItem() {
				const sku = this.selectedSku
				if (!sku || !this.product) return null
				return {
					skuId: sku.id,
					productId: this.product.id,
					productName: this.product.name,
					skuName: sku.name,
					price: sku.price,
					originalPrice: sku.originalPrice,
					coverImage: this.product.coverImage,
					stock: sku.stock
				}
			},
			addCurrentToCart() {
				if (!this.canBuy) {
					showToast(this.stockTip)
					return
				}
				const item = this.buildCartItem()
				if (!item) return
				addToCart(item, this.quantity)
				this.cartCount = getCartCount()
				showToast('已加入购物车')
			},
			buyNow() {
				if (!this.canBuy) {
					showToast(this.stockTip)
					return
				}
				goPage(`/pages/mall/checkout?source=buyNow&productId=${this.product.id}&skuId=${this.selectedSkuId}&quantity=${this.quantity}`)
			},
			goCart() {
				goPage('/pages/mall/cart')
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-detail-page {
		background: #f4f7f8;
	}

	.mall-detail-hint {
		padding: 120rpx 0;
		color: #8b969f;
		font-size: 24rpx;
		text-align: center;
	}

	.mall-detail-swiper {
		height: 640rpx;
		background: #eef3f5;
	}

	.mall-detail-image {
		width: 100%;
		height: 100%;
	}

	.mall-detail-card {
		margin: 18rpx 20rpx 0;
		padding: 24rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.mall-detail-price-row {
		display: flex;
		align-items: flex-end;
		justify-content: space-between;
	}

	.mall-detail-price {
		display: flex;
		align-items: baseline;
		gap: 8rpx;
	}

	.mall-price-symbol {
		color: #e05252;
		font-size: 24rpx;
		font-weight: 700;
	}

	.mall-price-value {
		color: #e05252;
		font-size: 48rpx;
		font-weight: 700;
	}

	.mall-price-origin {
		color: #aab4ba;
		font-size: 22rpx;
		text-decoration: line-through;
	}

	.mall-detail-sales {
		color: #9aa8ae;
		font-size: 22rpx;
	}

	.mall-detail-name {
		display: block;
		margin-top: 14rpx;
		color: #1e252b;
		font-size: 32rpx;
		font-weight: 700;
		line-height: 1.4;
	}

	.mall-detail-subtitle {
		display: block;
		margin-top: 10rpx;
		color: #7c8b93;
		font-size: 24rpx;
		line-height: 1.5;
	}

	.mall-detail-section-title {
		color: #1e252b;
		font-size: 26rpx;
		font-weight: 600;
	}

	.mall-sku-list {
		display: flex;
		flex-wrap: wrap;
		gap: 16rpx;
		margin-top: 18rpx;
	}

	.mall-sku-item {
		position: relative;
		min-width: 180rpx;
		padding: 16rpx 22rpx;
		background: #f5f8fa;
		border: 1rpx solid transparent;
		border-radius: 14rpx;
	}

	.mall-sku-item.active {
		background: #eaf8f8;
		border-color: var(--proto-primary, #2aa9a9);
	}

	.mall-sku-item.disabled {
		opacity: 0.5;
	}

	.mall-sku-name {
		display: block;
		color: #1e252b;
		font-size: 24rpx;
	}

	.mall-sku-price {
		display: block;
		margin-top: 6rpx;
		color: #e05252;
		font-size: 22rpx;
	}

	.mall-sku-tag {
		position: absolute;
		top: 8rpx;
		right: 10rpx;
		color: #9aa8ae;
		font-size: 18rpx;
	}

	.mall-quantity-row {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 28rpx;
		padding-top: 24rpx;
		border-top: 1rpx solid #eef1f3;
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
		width: 52rpx;
		height: 52rpx;
		background: #f5f8fa;
		border-radius: 10rpx;
	}

	.mall-stepper-btn.disabled {
		opacity: 0.4;
	}

	.mall-stepper-value {
		min-width: 70rpx;
		color: #1e252b;
		font-size: 26rpx;
		text-align: center;
	}

	.mall-stock-tip {
		display: block;
		margin-top: 12rpx;
		color: #9aa8ae;
		font-size: 21rpx;
	}

	.mall-detail-rich {
		display: block;
		margin-top: 14rpx;
		color: #4a565d;
		font-size: 25rpx;
		line-height: 1.7;
	}

	.mall-detail-empty {
		display: block;
		margin-top: 14rpx;
		color: #9aa8ae;
		font-size: 24rpx;
	}

	.mall-detail-space {
		height: 160rpx;
	}

	.mall-buy-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 20;
		display: flex;
		align-items: center;
		gap: 18rpx;
		padding: 16rpx 24rpx;
		padding-bottom: 16rpx;
		padding-bottom: calc(16rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		box-shadow: 0 -6rpx 20rpx rgba(31, 61, 74, 0.08);
	}

	.mall-buy-cart {
		position: relative;
		display: flex;
		flex-direction: column;
		align-items: center;
		justify-content: center;
		width: 96rpx;
	}

	.mall-buy-cart-label {
		margin-top: 2rpx;
		color: #7c8b93;
		font-size: 18rpx;
	}

	.mall-cart-badge {
		position: absolute;
		top: -8rpx;
		right: 4rpx;
		min-width: 32rpx;
		height: 32rpx;
		padding: 0 8rpx;
		color: #ffffff;
		background: #e05252;
		border-radius: 16rpx;
		font-size: 18rpx;
		line-height: 32rpx;
		text-align: center;
	}

	.mall-buy-actions {
		display: flex;
		flex: 1;
		gap: 14rpx;
	}

	.mall-btn {
		flex: 1;
		height: 84rpx;
		border-radius: 42rpx;
		font-size: 27rpx;
		font-weight: 600;
		line-height: 84rpx;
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

	.mall-btn[disabled] {
		opacity: 0.5;
	}
</style>
