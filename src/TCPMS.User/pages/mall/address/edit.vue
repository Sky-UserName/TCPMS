<template>
	<view class="proto-page mall-address-edit-page">
		<ProtoHeader :title="isEdit ? '编辑地址' : '新增地址'" title-align="center" theme="green" back />

		<view class="mall-form-card">
			<view class="mall-form-row">
				<text class="mall-form-label">收货人</text>
				<input v-model.trim="form.receiverName" class="mall-form-input" maxlength="20" placeholder="请输入收货人姓名" placeholder-class="mall-form-placeholder" />
			</view>
			<view class="mall-form-row">
				<text class="mall-form-label">手机号</text>
				<input v-model.trim="form.phone" class="mall-form-input" type="number" maxlength="11" placeholder="请输入手机号" placeholder-class="mall-form-placeholder" />
			</view>
			<picker mode="region" :value="regionValue" @change="onRegionChange">
				<view class="mall-form-row">
					<text class="mall-form-label">所在地区</text>
					<text class="mall-form-value" :class="{ empty: !regionText }">{{ regionText || '请选择省 / 市 / 区' }}</text>
					<ProtoIcon name="chevron-right" :size="22" />
				</view>
			</picker>
			<view class="mall-form-row mall-form-row-top">
				<text class="mall-form-label">详细地址</text>
				<textarea v-model.trim="form.detail" class="mall-form-textarea" maxlength="120" placeholder="街道、门牌号、楼层等" placeholder-class="mall-form-placeholder" />
			</view>
		</view>

		<view class="mall-form-card mall-form-switch">
			<text class="mall-form-label">设为默认地址</text>
			<switch :checked="form.isDefault" color="#2aa9a9" @change="onDefaultChange" />
		</view>

		<view class="mall-address-space"></view>
		<view class="mall-address-bar">
			<button class="mall-address-save" hover-class="none" :disabled="saving" @tap="save">{{ saving ? '保存中…' : '保存' }}</button>
		</view>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchMallAddresses, saveMallAddress } from '@/common/api.js'
	import { showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				addressId: '',
				saving: false,
				form: {
					receiverName: '',
					phone: '',
					province: '',
					city: '',
					district: '',
					detail: '',
					isDefault: false
				}
			}
		},
		computed: {
			isEdit() {
				return Boolean(this.addressId)
			},
			regionText() {
				const { province, city, district } = this.form
				return [province, city, district].filter(Boolean).join(' ')
			},
			regionValue() {
				return [
					this.form.province || '广东省',
					this.form.city || '广州市',
					this.form.district || '越秀区'
				]
			}
		},
		async onLoad(options = {}) {
			this.addressId = String(options.id || '')
			if (!this.addressId) return
			try {
				const list = await fetchMallAddresses()
				const target = list.find((item) => item.id === this.addressId)
				if (target) {
					this.form = {
						receiverName: target.receiverName || '',
						phone: target.phone || '',
						province: target.province || '',
						city: target.city || '',
						district: target.district || '',
						detail: target.detail || '',
						isDefault: Boolean(target.isDefault)
					}
				}
			} catch (error) {
				showToast(error?.message || '地址加载失败')
			}
		},
		methods: {
			onRegionChange(event) {
				const [province, city, district] = event.detail.value || []
				this.form.province = province || ''
				this.form.city = city || ''
				this.form.district = district || ''
			},
			onDefaultChange(event) {
				this.form.isDefault = Boolean(event.detail.value)
			},
			async save() {
				if (this.saving) return
				if (!this.form.receiverName) {
					showToast('请填写收货人')
					return
				}
				if (!/^1[3-9]\d{9}$/.test(this.form.phone)) {
					showToast('请填写正确的手机号')
					return
				}
				if (!this.form.province || !this.form.city || !this.form.district) {
					showToast('请选择所在地区')
					return
				}
				if (!this.form.detail) {
					showToast('请填写详细地址')
					return
				}
				this.saving = true
				try {
					await saveMallAddress({
						id: this.addressId || null,
						...this.form
					})
					showToast('已保存')
					uni.navigateBack({ delta: 1 })
				} catch (error) {
					showToast(error?.message || '保存失败')
				} finally {
					this.saving = false
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.mall-address-edit-page {
		background: #f4f7f8;
	}

	.mall-form-card {
		margin: 16rpx 20rpx 0;
		padding: 6rpx 22rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.mall-form-row {
		display: flex;
		align-items: center;
		gap: 18rpx;
		min-height: 96rpx;
		border-bottom: 1rpx solid #eef1f3;
	}

	.mall-form-row:last-child {
		border-bottom: none;
	}

	.mall-form-row-top {
		align-items: flex-start;
		padding: 26rpx 0;
	}

	.mall-form-label {
		flex: 0 0 150rpx;
		color: #4a565d;
		font-size: 25rpx;
	}

	.mall-form-input {
		flex: 1;
		color: #1e252b;
		font-size: 25rpx;
		text-align: right;
	}

	.mall-form-value {
		flex: 1;
		color: #1e252b;
		font-size: 25rpx;
		text-align: right;
	}

	.mall-form-value.empty {
		color: #a6b2b8;
	}

	.mall-form-textarea {
		flex: 1;
		width: auto;
		height: 120rpx;
		color: #1e252b;
		font-size: 25rpx;
		line-height: 1.5;
	}

	.mall-form-placeholder {
		color: #a6b2b8;
		font-size: 25rpx;
	}

	.mall-form-switch {
		display: flex;
		align-items: center;
		justify-content: space-between;
		padding: 8rpx 22rpx;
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

	.mall-address-save {
		height: 84rpx;
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 42rpx;
		font-size: 27rpx;
		font-weight: 600;
		line-height: 84rpx;
	}

	.mall-address-save::after {
		display: none;
	}

	.mall-address-save[disabled] {
		opacity: 0.5;
	}
</style>
