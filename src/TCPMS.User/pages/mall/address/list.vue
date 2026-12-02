<template>
	<view class="proto-page mall-address-page">
		<ProtoHeader title="收货地址" title-align="center" theme="green" back />

		<ProtoEmptyState v-if="!loading && !addresses.length" title="还没有收货地址" action-text="新增地址" @action="create" />

		<view v-else class="mall-address-list">
			<view v-for="item in addresses" :key="item.id" class="mall-address-item" @tap="choose(item)">
				<view class="mall-address-main">
					<view class="mall-address-title">
						<text class="mall-address-name">{{ item.receiverName }}</text>
						<text class="mall-address-phone">{{ item.phone }}</text>
						<text v-if="item.isDefault" class="mall-address-tag">默认</text>
					</view>
					<text class="mall-address-detail">{{ item.fullAddress }}</text>
				</view>
				<view class="mall-address-ops">
					<text class="mall-address-op" @tap.stop="edit(item)">编辑</text>
					<text class="mall-address-op danger" @tap.stop="remove(item)">删除</text>
				</view>
			</view>
		</view>

		<view class="mall-address-space"></view>
		<view class="mall-address-bar">
			<button class="mall-address-add" hover-class="none" @tap="create">新增收货地址</button>
		</view>
	</view>
</template>

<script>
	import ProtoEmptyState from '@/components/ProtoEmptyState.vue'
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import { fetchMallAddresses, removeMallAddress } from '@/common/api.js'
	import { goPage, showToast } from '@/common/prototype.js'

	const PICKED_ADDRESS_KEY = 'tcpms.mallPickedAddress'

	export default {
		components: { ProtoEmptyState, ProtoHeader },
		data() {
			return {
				addresses: [],
				loading: true,
				selectMode: false
			}
		},
		onLoad(options = {}) {
			this.selectMode = String(options.select || '') === '1'
		},
		onShow() {
			this.load()
		},
		methods: {
			async load() {
				this.loading = true
				try {
					this.addresses = await fetchMallAddresses()
				} catch (error) {
					showToast(error?.message || '地址加载失败')
				} finally {
					this.loading = false
				}
			},
			choose(item) {
				if (!this.selectMode) {
					this.edit(item)
					return
				}
				// 选择模式：把整条地址写入 storage，购买页 onShow 取一次即清。
				try {
					uni.setStorageSync(PICKED_ADDRESS_KEY, item)
				} catch (error) {
					showToast('地址选择失败，请重试')
					return
				}
				uni.navigateBack({ fail: () => goPage('/pages/mall/checkout?source=buyNow') })
			},
			create() {
				goPage('/pages/mall/address/edit')
			},
			edit(item) {
				goPage(`/pages/mall/address/edit?id=${item.id}`)
			},
			remove(item) {
				uni.showModal({
					title: '删除地址',
					content: `确定删除「${item.receiverName} ${item.detail}」吗？`,
					success: async (result) => {
						if (!result.confirm) return
						try {
							await removeMallAddress(item.id)
							showToast('已删除')
							this.load()
						} catch (error) {
							showToast(error?.message || '删除失败')
						}
					}
				})
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-address-page {
		background: #f4f7f8;
	}

	.mall-address-list {
		padding: 16rpx 20rpx 0;
	}

	.mall-address-item {
		display: flex;
		align-items: center;
		gap: 16rpx;
		margin-bottom: 16rpx;
		padding: 24rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.mall-address-main {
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

	.mall-address-ops {
		display: flex;
		flex: 0 0 auto;
		flex-direction: column;
		gap: 12rpx;
		align-items: flex-end;
	}

	.mall-address-op {
		color: var(--proto-primary-dark, #006a6a);
		font-size: 22rpx;
	}

	.mall-address-op.danger {
		color: #c04a4a;
	}

	.mall-address-space {
		height: 170rpx;
	}

	.mall-address-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 20;
		padding: 16rpx 24rpx;
		padding-bottom: calc(16rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		box-shadow: 0 -6rpx 20rpx rgba(31, 61, 74, 0.08);
	}

	.mall-address-add {
		height: 84rpx;
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 42rpx;
		font-size: 27rpx;
		font-weight: 600;
		line-height: 84rpx;
	}

	.mall-address-add::after {
		display: none;
	}
</style>
