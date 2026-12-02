<template>
	<view class="proto-page mall-page">
		<ProtoHeader title="商城" title-align="center" theme="green" :back="false" />

		<view class="mall-toolbar">
			<view class="mall-search" @tap="goSearch">
				<ProtoIcon name="search" :size="30" />
				<text class="mall-search-text">搜索民宿好物</text>
			</view>
			<view class="mall-cart-entry" @tap="goCart">
				<ProtoIcon name="store" :size="36" />
				<text v-if="cartCount" class="mall-cart-badge">{{ cartCount > 99 ? '99+' : cartCount }}</text>
			</view>
		</view>

		<swiper v-if="banners.length" class="mall-banner" circular autoplay :interval="4000" :indicator-dots="banners.length > 1" indicator-color="rgba(255,255,255,0.45)" indicator-active-color="#ffffff">
			<swiper-item v-for="(banner, index) in banners" :key="`${banner}-${index}`">
				<image class="mall-banner-image" :src="asset(banner)" mode="aspectFill" />
			</swiper-item>
		</swiper>

		<view class="mall-category-bar">
			<view class="mall-category-chip" :class="{ active: !activeCategory }" @tap="selectCategory('')">全部</view>
			<view
				v-for="item in categories"
				:key="item.id"
				class="mall-category-chip"
				:class="{ active: activeCategory === item.id }"
				@tap="selectCategory(item.id)"
			>{{ item.name }}</view>
		</view>

		<view v-if="loading" class="mall-hint">正在加载商品…</view>
		<view v-else-if="!products.length" class="mall-hint">该分类下暂时没有商品</view>

		<view v-else class="mall-grid">
			<view v-for="item in products" :key="item.id" class="mall-card" @tap="goDetail(item)">
				<view class="mall-card-cover">
					<image v-if="item.coverImage" :src="asset(item.coverImage)" mode="aspectFill" />
					<view v-else class="mall-card-cover-empty"><ProtoIcon name="store" :size="52" /></view>
					<view v-if="item.soldOut" class="mall-card-soldout">已售罄</view>
				</view>
				<text class="mall-card-name">{{ item.name }}</text>
				<view class="mall-card-foot">
					<view class="mall-card-price">
						<text class="mall-price-symbol">¥</text>
						<text class="mall-price-value">{{ formatYuan(item.price) }}</text>
						<text v-if="item.originalPrice" class="mall-price-origin">¥{{ formatYuan(item.originalPrice) }}</text>
					</view>
					<view class="mall-add" :class="{ disabled: item.soldOut }" @tap.stop="quickAdd(item)">
						<ProtoIcon name="plus" :size="26" tone="white" />
					</view>
				</view>
			</view>
		</view>

		<view class="mall-bottom-space"></view>
		<ProtoBottomNav active="mall" variant="root" />
	</view>
</template>

<script>
	import ProtoBottomNav from '@/components/ProtoBottomNav.vue'
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchMallHome, fetchMallProduct, getApiAssetUrl } from '@/common/api.js'
	import { addToCart, formatYuan, getCartCount } from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoBottomNav, ProtoHeader, ProtoIcon },
		data() {
			return {
				banners: [],
				categories: [],
				products: [],
				activeCategory: '',
				loading: true,
				cartCount: 0
			}
		},
		onShow() {
			this.cartCount = getCartCount()
		},
		onLoad() {
			this.loadHome()
		},
		onPullDownRefresh() {
			this.loadHome().finally(() => uni.stopPullDownRefresh())
		},
		methods: {
			formatYuan,
			asset(url) {
				return getApiAssetUrl(url)
			},
			async loadHome() {
				this.loading = true
				try {
					const data = await fetchMallHome()
					this.banners = Array.isArray(data?.banners) ? data.banners : []
					this.categories = Array.isArray(data?.categories) ? data.categories : []
					this.products = Array.isArray(data?.products) ? data.products : []
				} catch (error) {
					showToast(error?.message || '商城加载失败')
				} finally {
					this.loading = false
					this.cartCount = getCartCount()
				}
			},
			selectCategory(id) {
				if (this.activeCategory === id) return
				// 分类切换交给列表页，首页保持「推荐位」的定位。
				goPage(`/pages/mall/list?categoryId=${encodeURIComponent(id)}`)
			},
			goSearch() {
				goPage('/pages/mall/list?focus=1')
			},
			goCart() {
				goPage('/pages/mall/cart')
			},
			goDetail(item) {
				goPage(`/pages/mall/detail?id=${item.id}`)
			},
			async quickAdd(item) {
				if (item.soldOut) {
					showToast('该商品已售罄')
					return
				}
				try {
					const detail = await fetchMallProduct(item.id)
					const sku = (detail?.skus || []).find((entry) => !entry.soldOut)
					if (!sku) {
						showToast('该商品暂时无货')
						return
					}
					addToCart({
						skuId: sku.id,
						productId: detail.id,
						productName: detail.name,
						skuName: sku.name,
						price: sku.price,
						originalPrice: sku.originalPrice,
						coverImage: detail.coverImage,
						stock: sku.stock
					}, 1)
					this.cartCount = getCartCount()
					showToast('已加入购物车')
				} catch (error) {
					showToast(error?.message || '加入购物车失败')
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-page {
		background: #f4f7f8;
	}

	.mall-toolbar {
		display: flex;
		align-items: center;
		gap: 16rpx;
		padding: 8rpx 24rpx 16rpx;
	}

	.mall-search {
		display: flex;
		flex: 1;
		align-items: center;
		gap: 10rpx;
		height: 68rpx;
		padding: 0 22rpx;
		background: #ffffff;
		border-radius: 34rpx;
	}

	.mall-search-text {
		color: #9aa8ae;
		font-size: 24rpx;
	}

	.mall-cart-entry {
		position: relative;
		display: flex;
		align-items: center;
		justify-content: center;
		width: 68rpx;
		height: 68rpx;
		background: #ffffff;
		border-radius: 34rpx;
	}

	.mall-cart-badge {
		position: absolute;
		top: -6rpx;
		right: -6rpx;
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

	.mall-banner {
		height: 300rpx;
		margin: 0 24rpx;
		overflow: hidden;
		border-radius: 22rpx;
	}

	.mall-banner-image {
		width: 100%;
		height: 100%;
	}

	.mall-category-bar {
		display: flex;
		gap: 14rpx;
		padding: 24rpx 24rpx 8rpx;
		overflow-x: auto;
		white-space: nowrap;
	}

	.mall-category-chip {
		flex: 0 0 auto;
		padding: 12rpx 26rpx;
		color: #5c6f76;
		background: #ffffff;
		border-radius: 28rpx;
		font-size: 24rpx;
	}

	.mall-category-chip.active {
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
	}

	.mall-hint {
		padding: 80rpx 24rpx;
		color: #8b969f;
		font-size: 24rpx;
		text-align: center;
	}

	.mall-grid {
		display: flex;
		flex-wrap: wrap;
		gap: 20rpx;
		padding: 16rpx 24rpx 0;
	}

	.mall-card {
		display: flex;
		flex: 0 0 calc(50% - 10rpx);
		flex-direction: column;
		width: calc(50% - 10rpx);
		padding: 12rpx 12rpx 16rpx;
		background: #ffffff;
		border-radius: 18rpx;
		box-shadow: 0 6rpx 18rpx rgba(31, 61, 74, 0.06);
	}

	.mall-card-cover {
		position: relative;
		width: 100%;
		height: 300rpx;
		overflow: hidden;
		background: #eef3f5;
		border-radius: 14rpx;
	}

	.mall-card-cover image {
		width: 100%;
		height: 100%;
	}

	.mall-card-cover-empty {
		display: flex;
		align-items: center;
		justify-content: center;
		height: 100%;
		color: #b7c3c8;
	}

	.mall-card-soldout {
		position: absolute;
		top: 12rpx;
		left: 12rpx;
		padding: 4rpx 14rpx;
		color: #ffffff;
		background: rgba(30, 37, 43, 0.62);
		border-radius: 20rpx;
		font-size: 18rpx;
	}

	.mall-card-name {
		display: -webkit-box;
		overflow: hidden;
		height: 66rpx;
		margin-top: 14rpx;
		color: #1e252b;
		font-size: 25rpx;
		font-weight: 600;
		line-height: 33rpx;
		-webkit-box-orient: vertical;
		-webkit-line-clamp: 2;
	}

	.mall-card-foot {
		display: flex;
		align-items: flex-end;
		justify-content: space-between;
		margin-top: 12rpx;
	}

	.mall-card-price {
		display: flex;
		align-items: baseline;
		gap: 6rpx;
		min-width: 0;
	}

	.mall-price-symbol {
		color: #e05252;
		font-size: 20rpx;
		font-weight: 700;
	}

	.mall-price-value {
		color: #e05252;
		font-size: 32rpx;
		font-weight: 700;
	}

	.mall-price-origin {
		color: #aab4ba;
		font-size: 20rpx;
		text-decoration: line-through;
	}

	.mall-add {
		display: flex;
		flex: 0 0 auto;
		align-items: center;
		justify-content: center;
		width: 52rpx;
		height: 52rpx;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 26rpx;
	}

	.mall-add.disabled {
		background: #cfd8dc;
	}

	.mall-bottom-space {
		height: 140rpx;
	}
</style>
