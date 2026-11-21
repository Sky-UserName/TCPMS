<template>
	<view class="proto-page merchant-settings-page">
		<ProtoHeader title="民宿设置" theme="green" />
		<view class="settings-body">
			<view class="settings-section">
				<text class="settings-section-title">基础资料</text>
				<text class="settings-section-desc">展示给住客的民宿名称与联系电话</text>

				<view class="settings-field">
					<text class="settings-label">民宿名称</text>
					<input
						v-model="form.storeName"
						class="settings-input"
						:class="{ 'is-focus': focusKey === 'storeName' }"
						maxlength="30"
						placeholder="请输入民宿名称"
						placeholder-class="settings-placeholder"
						@focus="focusKey = 'storeName'"
						@blur="focusKey = ''"
					/>
				</view>

				<view class="settings-field">
					<text class="settings-label">联系电话</text>
					<input
						v-model="form.phone"
						class="settings-input"
						:class="{ 'is-focus': focusKey === 'phone' }"
						type="number"
						maxlength="20"
						placeholder="请输入联系电话"
						placeholder-class="settings-placeholder"
						@focus="focusKey = 'phone'"
						@blur="focusKey = ''"
					/>
				</view>

				<view class="settings-tip">修改民宿名称或电话后会重新进入审核；预定须知请到「预定须知」页面维护。</view>
			</view>

			<view class="settings-section">
				<text class="settings-section-title">提现账户</text>
				<text class="settings-section-desc">提现申请通过审核后，平台按此账户打款</text>

				<view class="settings-field">
					<text class="settings-label">开户名</text>
					<input
						v-model="payoutAccount.accountName"
						class="settings-input"
						:class="{ 'is-focus': focusKey === 'accountName' }"
						maxlength="50"
						placeholder="请输入银行卡开户名"
						placeholder-class="settings-placeholder"
						@focus="focusKey = 'accountName'"
						@blur="focusKey = ''"
					/>
				</view>

				<view class="settings-field">
					<text class="settings-label">开户银行</text>
					<input
						v-model="payoutAccount.bankName"
						class="settings-input"
						:class="{ 'is-focus': focusKey === 'bankName' }"
						maxlength="80"
						placeholder="例如：中国工商银行"
						placeholder-class="settings-placeholder"
						@focus="focusKey = 'bankName'"
						@blur="focusKey = ''"
					/>
				</view>

				<view class="settings-field">
					<text class="settings-label">开户支行</text>
					<input
						v-model="payoutAccount.bankBranch"
						class="settings-input"
						:class="{ 'is-focus': focusKey === 'bankBranch' }"
						maxlength="120"
						placeholder="请输入开户支行全称"
						placeholder-class="settings-placeholder"
						@focus="focusKey = 'bankBranch'"
						@blur="focusKey = ''"
					/>
				</view>

				<view class="settings-field">
					<text class="settings-label">开户卡号</text>
					<input
						v-model="payoutAccount.cardNumber"
						class="settings-input settings-input-number"
						:class="{ 'is-focus': focusKey === 'cardNumber' }"
						type="number"
						maxlength="25"
						placeholder="请输入银行卡号"
						placeholder-class="settings-placeholder"
						@focus="focusKey = 'cardNumber'"
						@blur="focusKey = ''"
					/>
				</view>

				<view class="settings-tip">提现申请提交后将使用本账户信息；修改账户不会影响已提交的申请。</view>
			</view>

		</view>

		<view class="settings-footer">
			<button class="proto-primary-button settings-save" hover-class="none" :disabled="saving" @tap="save">
				{{ saving ? '保存中…' : '保存设置' }}
			</button>
		</view>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import { fetchMerchantPayoutAccount, fetchMerchantSettings, saveMerchantPayoutAccount, saveMerchantSettingsRemote } from '@/common/api.js'
	import { showToast } from '@/common/prototype.js'

	const trim = (value) => String(value || '').trim()
	const digitsOnly = (value) => String(value || '').replace(/\D/g, '')

	export default {
		components: { ProtoHeader },
		data() {
			return {
				form: {
					storeName: '',
					phone: ''
				},
				payoutAccount: { accountName: '', bankName: '', bankBranch: '', cardNumber: '' },
				focusKey: '',
				saving: false,
				loadedProfile: { storeName: '', phone: '' }
			}
		},
		async onShow() {
			try {
				const [settings, payoutAccount] = await Promise.all([fetchMerchantSettings(), fetchMerchantPayoutAccount()])
				if (settings) {
					this.form = {
						storeName: settings.storeName || '',
						phone: settings.phone || ''
					}
					this.loadedProfile = { ...this.form }
				}
				if (payoutAccount) this.payoutAccount = { ...this.payoutAccount, ...payoutAccount }
			} catch (error) {
				showToast(error?.message || '设置加载失败')
			}
		},
		methods: {
			async save() {
				if (this.saving) return

				const storeName = trim(this.form.storeName)
				const phone = trim(this.form.phone)
				if (!storeName) {
					showToast('请填写民宿名称')
					return
				}

				const account = {
					accountName: trim(this.payoutAccount.accountName),
					bankName: trim(this.payoutAccount.bankName),
					bankBranch: trim(this.payoutAccount.bankBranch),
					cardNumber: digitsOnly(this.payoutAccount.cardNumber)
				}
				// 四个字段要么全填、要么全空（后端按「完整填写」校验，本地先拦一次给出可读提示）。
				const filledCount = Object.values(account).filter(Boolean).length
				if (filledCount > 0 && filledCount < 4) {
					showToast('提现账户需要完整填写开户名、银行、支行和卡号')
					return
				}
				if (filledCount === 4 && (account.cardNumber.length < 12 || account.cardNumber.length > 25)) {
					showToast('银行卡号格式不正确，请检查后重试')
					return
				}

				const profileChanged = storeName !== trim(this.loadedProfile.storeName) || phone !== trim(this.loadedProfile.phone)

				this.saving = true
				try {
					const [settings, payoutAccount] = await Promise.all([
						saveMerchantSettingsRemote({ storeName, phone }),
						filledCount === 4
							? saveMerchantPayoutAccount(account)
							: Promise.resolve(null)
					])
					if (settings) {
						this.form = { storeName: settings.storeName || storeName, phone: settings.phone || phone }
						this.loadedProfile = { ...this.form }
					}
					if (payoutAccount) this.payoutAccount = { ...this.payoutAccount, ...payoutAccount }
					showToast(profileChanged ? '设置已保存，资料将重新审核' : '设置已保存')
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
	.merchant-settings-page {
		background: #f4fafb;
		padding-bottom: 200rpx;
		padding-bottom: calc(200rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(200rpx + env(safe-area-inset-bottom));
	}
	.merchant-settings-page .proto-header {
		background: #2aa9a9 !important;
		border-bottom-color: rgba(255, 255, 255, 0.18);
	}

	.settings-body { padding: 20rpx 24rpx 0; }

	.settings-section {
		margin-bottom: 20rpx;
		padding: 28rpx 26rpx 24rpx;
		background: var(--proto-surface, #ffffff);
		border: 1rpx solid rgba(197, 199, 202, 0.3);
		border-radius: 22rpx;
		box-shadow: 0 8rpx 24rpx rgba(42, 169, 169, 0.06);
	}
	.settings-section-title {
		display: block;
		color: var(--proto-text, #20252b);
		font-size: 29rpx;
		font-weight: 750;
		line-height: 1.3;
	}
	.settings-section-desc {
		display: block;
		margin-top: 6rpx;
		color: #93a0a4;
		font-size: 20rpx;
		line-height: 1.5;
	}

	.settings-field { margin-top: 24rpx; }
	.settings-label {
		display: block;
		margin-bottom: 10rpx;
		color: #5d6d72;
		font-size: 22rpx;
		font-weight: 600;
		line-height: 1.4;
	}

	.settings-input {
		box-sizing: border-box;
		width: 100%;
		height: 84rpx;
		padding: 0 22rpx;
		color: var(--proto-text, #20252b);
		background: #f4f8f9;
		border: 2rpx solid transparent;
		border-radius: 16rpx;
		font-size: 26rpx;
		font-weight: 500;
		line-height: 84rpx;
	}
	.settings-input.is-focus {
		background: #ffffff;
		border-color: var(--proto-primary, #2aa9a9);
	}
	.settings-input-number { font-size: 27rpx; letter-spacing: 1rpx; }
	.settings-placeholder {
		color: #a8b4b7;
		font-size: 25rpx;
		font-weight: 400;
		letter-spacing: 0;
	}

	.settings-tip {
		margin-top: 22rpx;
		padding: 16rpx 18rpx;
		color: #7c8b8f;
		background: #f5f9fa;
		border-radius: 12rpx;
		font-size: 20rpx;
		line-height: 1.55;
	}

	.settings-footer {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 20;
		padding: 16rpx 24rpx 18rpx;
		padding-bottom: calc(18rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(18rpx + env(safe-area-inset-bottom));
		background: #f7fbfc;
		border-top: 1rpx solid rgba(197, 199, 202, 0.28);
		box-shadow: 0 -8rpx 24rpx rgba(42, 169, 169, 0.06);
	}
	.settings-save {
		margin: 0;
		font-size: 29rpx;
	}
</style>
