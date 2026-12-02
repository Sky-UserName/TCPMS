<template>
	<view class="proto-page mall-list-page">
		<ProtoHeader title="商品列表" title-align="center" theme="green" back />

		<view class="mall-list-toolbar">
			<view class="mall-list-search">
				<ProtoIcon name="search" :size="28" />
				<input
					v-model="keyword"
					class="mall-list-input"
					confirm-type="search"
					placeholder="搜索商品名称"
					placeholder-class="mall-list-placeholder"
					:focus="autoFocus"
					@confirm="reload"
				/>
			</view>
			<text class="mall-list-cancel" @tap="reload">搜索</text>
		</view>

		<scroll-view scroll-x class="mall-list-categories">
			<view class="mall-list-chip" :class="{ active: !categoryId }" @tap="pickCategory('')">全部</view>
			<view
				v-for="item in categories"
				:key="item.id"
				class="mall-list-chip"
				:class="{ active: categoryId === item.id }"
				@tap="pickCategory(item.id)"
			>{{ item.name }}</view>
		</scroll-view>

		<view class="mall-sort-bar">
			<text
				v-for="item in sortOptions"
				:key="item.key"
				class="mall-sort-item"
				:class="{ active: sort === item.key }"
				@tap="pickSort(item.key)"
			>{{ item.label }}</text>
		</view>

		<view v-if="loading" class="mall-list-hint">正在加载…</view>
		<ProtoEmptyState v-else-if="!products.length" :title="emptyText" action-text="回到商城" @action="goMall" />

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

		<view v-if="products.length" class="mall-list-more">{{ hasMore ? (loadingMore ? '加载中…' : '上拉加载更多') : '没有更多了' }}</view>
	</view>
</template>

<script>
	import ProtoEmptyState from '@/components/ProtoEmptyState.vue'
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchMallCategories, fetchMallProduct, fetchMallProducts, getApiAssetUrl } from '@/common/api.js'
	import { addToCart, formatYuan, getCartCount } from '@/common/mall-cart.js'
	import { goPage, showToast } from '@/common/prototype.js'

	const PAGE_SIZE = 10

	export default {
		components: { ProtoEmptyState, ProtoHeader, ProtoIcon },
		data() {
			return {
				categories: [],
				categoryId: '',
				keyword: '',
				sort: 'default',
				products: [],
				page: 1,
				hasMore: true,
				loading: true,
				loadingMore: false,
				autoFocus: false,
				sortOptions: [
					{ key: 'default', label: '综合' },
					{ key: 'sales', label: '销量' },
					{ key: 'priceasc', label: '价格↑' },
					{ key: 'pricedesc', label: '价格↓' }
				]
			}
		},
		computed: {
			emptyText() {
				if (this.keyword) return `没有找到「${this.keyword}」相关商品`
				return '该分类下暂时没有商品'
			}
		},
		async onLoad(options = {}) {
			this.categoryId = String(options.categoryId || '')
			this.autoFocus = String(options.focus || '') === '1'
			this.categories = await fetchMallCategories()
			await this.reload()
		},
		onReachBottom() {
			if (!this.hasMore || this.loadingMore || this.loading) return
			this.loadMore()
		},
		methods: {
			formatYuan,
			asset(url) {
				return getApiAssetUrl(url)
			},
			async load(page = 1, append = false) {
				if (append) this.loadingMore = true
				else this.loading = true
				try {
					const data = await fetchMallProducts({
						categoryId: this.categoryId,
						keyword: this.keyword.trim(),
						sort: this.sort,
						page,
						pageSize: PAGE_SIZE
					})
					const list = Array.isArray(data) ? data : []
					this.products = append ? this.products.concat(list) : list
					this.page = page
					this.hasMore = list.length >= PAGE_SIZE
				} catch (error) {
					showToast(error?.message || '商品加载失败')
				} finally {
					this.loading = false
					this.loadingMore = false
				}
			},
			reload() {
				return this.load(1, false)
			},
			loadMore() {
				return this.load(this.page + 1, true)
			},
			pickCategory(id) {
				if (this.categoryId === id) return
				this.categoryId = id
				this.reload()
			},
			pickSort(key) {
				if (this.sort === key) return
				this.sort = key
				this.reload()
			},
			goDetail(item) {
				goPage(`/pages/mall/detail?id=${item.id}`)
			},
			goMall() {
				uni.switchTab({ url: '/pages/mall/index', fail: () => goPage('/pages/mall/index') })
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
					showToast(`已加入购物车（${getCartCount()}）`)
				} catch (error) {
					showToast(error?.message || '加入购物车失败')
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-list-page {
		background: #f4f7f8;
	}

	.mall-list-toolbar {
		display: flex;
		align-items: center;
		gap: 16rpx;
		padding: 8rpx 24rpx 12rpx;
	}

	.mall-list-search {
		display: flex;
		flex: 1;
		align-items: center;
		gap: 10rpx;
		height: 66rpx;
		padding: 0 20rpx;
		background: #ffffff;
		border-radius: 33rpx;
	}

	.mall-list-input {
		flex: 1;
		color: #1e252b;
		font-size: 25rpx;
	}

	.mall-list-placeholder {
		color: #a6b2b8;
		font-size: 25rpx;
	}

	.mall-list-cancel {
		color: var(--proto-primary-dark, #006a6a);
		font-size: 26rpx;
		font-weight: 600;
	}

	.mall-list-categories {
		white-space: nowrap;
	}

	.mall-list-chip {
		display: inline-block;
		margin: 0 0 0 16rpx;
		padding: 10rpx 24rpx;
		color: #5c6f76;
		background: #ffffff;
		border-radius: 26rpx;
		font-size: 23rpx;
	}

	.mall-list-chip.active {
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
	}

	.mall-sort-bar {
		display: flex;
		gap: 36rpx;
		padding: 22rpx 26rpx 6rpx;
	}

	.mall-sort-item {
		color: #7c8b93;
		font-size: 24rpx;
	}

	.mall-sort-item.active {
		color: var(--proto-primary-dark, #006a6a);
		font-weight: 700;
	}

	.mall-list-hint {
		padding: 80rpx 0;
		color: #8b969f;
		font-size: 24rpx;
		text-align: center;
	}

	.mall-grid {
		display: flex;
		flex-wrap: wrap;
		gap: 20rpx;
		padding: 18rpx 24rpx 0;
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

	.mall-list-more {
		padding: 30rpx 0 40rpx;
		color: #9aa8ae;
		font-size: 22rpx;
		text-align: center;
	}
</style>
