<template>
	<view class="proto-page merchant-withdraw-page">
		<ProtoHeader title="申请提现" theme="green" />
		<view class="withdraw-main">
			<view class="withdraw-balance">
				<text class="withdraw-label">可提现余额</text>
				<view class="withdraw-balance-value"><text>¥</text>{{ availableYuan }}</view>
			</view>

			<view class="withdraw-amount-block">
				<text class="withdraw-section-label">提现金额</text>
				<view class="withdraw-amount-entry">
					<text class="withdraw-currency">¥</text>
					<input
						:value="amount"
						class="withdraw-amount-input"
						type="digit"
						placeholder="请输入提现金额"
						placeholder-class="withdraw-placeholder"
						@input="onAmountInput"
					/>
					<text class="withdraw-all" @tap="withdrawAll">全部提现</text>
				</view>
				<text v-if="amountError" class="withdraw-error">{{ amountError }}</text>
			</view>

			<view class="withdraw-account" @tap="editPayoutAccount">
				<view class="withdraw-account-heading"><text>到账账户</text><text>{{ accountReady ? '修改' : '前往设置' }} <ProtoIcon name="chevron-right" :size="18" /></text></view>
				<view v-if="accountReady" class="withdraw-account-detail">
					<text class="withdraw-account-name">{{ payoutAccount.accountName }}</text>
					<text>{{ payoutAccount.bankName }} · {{ payoutAccount.bankBranch }}</text>
					<text>尾号 {{ cardLastFour }}</text>
				</view>
				<text v-else class="withdraw-account-empty">还未设置提现账号，前往设置</text>
			</view>
			<text class="withdraw-note">提交后进入后台审核；审核通过后，平台人工打款并上传凭证。凭证确认后才会显示已到账。</text>
		</view>

		<view class="withdraw-footer">
			<button class="proto-primary-button withdraw-submit" hover-class="none" :disabled="submitting" @tap="submitWithdrawal">
				{{ submitting ? '提交中…' : '确定提现' }}
			</button>
		</view>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { createMerchantWithdrawal, fetchMerchantFinance, fetchMerchantPayoutAccount } from '@/common/api.js'
	import { showToast } from '@/common/prototype.js'

	const WITHDRAWAL_DRAFT_KEY = 'tcpms.merchant.withdrawal.draft'
	const yuan = (cents) => (Number(cents || 0) / 100).toFixed(2)

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				availableCents: 0,
				payoutAccount: { accountName: '', bankName: '', bankBranch: '', cardNumber: '' },
				amount: '',
				idempotencyKey: '',
				idempotencyAmountCents: 0,
				submitting: false
			}
		},
		computed: {
			availableYuan() {
				return yuan(this.availableCents)
			},
			amountCents() {
				const value = Number(this.amount)
				return Number.isFinite(value) ? Math.round(value * 100) : 0
			},
			amountError() {
				if (!this.amount) return ''
				if (this.amountCents <= 0) return '提现金额必须大于 0'
				if (this.amountCents > this.availableCents) return '提现金额不能超过可提现余额'
				return ''
			},
			accountReady() {
				const account = this.payoutAccount
				return Boolean(account.accountName && account.bankName && account.bankBranch && account.cardNumber)
			},
			cardLastFour() {
				return String(this.payoutAccount.cardNumber || '').slice(-4)
			}
		},
		onLoad() {
			this.restoreDraft()
		},
		async onShow() {
			try {
				const [finance, payoutAccount] = await Promise.all([fetchMerchantFinance(), fetchMerchantPayoutAccount()])
				this.availableCents = Number(finance?.wallet?.availableCents || 0)
				if (payoutAccount) this.payoutAccount = { ...this.payoutAccount, ...payoutAccount }
			} catch (error) {
				showToast(error?.message || '提现信息加载失败')
			}
		},
		methods: {
			restoreDraft() {
				try {
					const draft = uni.getStorageSync(WITHDRAWAL_DRAFT_KEY)
					if (draft && Number(draft.amountCents) > 0) {
						const idempotencyKey = String(draft.idempotencyKey || '')
						this.idempotencyKey = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(idempotencyKey)
							? idempotencyKey
							: ''
						this.idempotencyAmountCents = Number(draft.amountCents)
						this.amount = (this.idempotencyAmountCents / 100).toFixed(2)
						if (!this.idempotencyKey) this.saveDraft()
					}
				} catch (error) {
					this.idempotencyKey = ''
				}
			},
			newIdempotencyKey() {
				if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') return crypto.randomUUID()
				return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (character) => {
					const value = Math.floor(Math.random() * 16)
					return (character === 'x' ? value : (value & 0x3) | 0x8).toString(16)
				})
			},
			onAmountInput(event) {
				let value = String(event?.detail?.value || '').replace(/[^\d.]/g, '')
				const decimalAt = value.indexOf('.')
				if (decimalAt >= 0) value = `${value.slice(0, decimalAt + 1)}${value.slice(decimalAt + 1).replace(/\./g, '').slice(0, 2)}`
				this.amount = value
				const amountCents = Math.round(Number(value || 0) * 100)
				if (amountCents !== this.idempotencyAmountCents) {
					this.idempotencyAmountCents = amountCents
					this.idempotencyKey = amountCents > 0 ? this.newIdempotencyKey() : ''
					this.saveDraft()
				}
			},
			withdrawAll() {
				const amountCents = this.availableCents
				this.amount = this.availableYuan
				if (amountCents !== this.idempotencyAmountCents) {
					this.idempotencyAmountCents = amountCents
					this.idempotencyKey = amountCents > 0 ? this.newIdempotencyKey() : ''
					this.saveDraft()
				}
			},
			saveDraft() {
				if (!this.idempotencyKey) {
					uni.removeStorageSync(WITHDRAWAL_DRAFT_KEY)
					return
				}
				uni.setStorageSync(WITHDRAWAL_DRAFT_KEY, {
					idempotencyKey: this.idempotencyKey,
					amountCents: this.idempotencyAmountCents
				})
			},
			editPayoutAccount() {
				uni.navigateTo({ url: '/pages/merchant/settings' })
			},
			async submitWithdrawal() {
				if (this.submitting) return
				if (!this.accountReady) {
					showToast('请先设置提现账户')
					this.editPayoutAccount()
					return
				}
				if (!this.amountCents || this.amountError) {
					showToast(this.amountError || '请输入提现金额')
					return
				}
				if (!this.idempotencyKey || this.idempotencyAmountCents !== this.amountCents) {
					this.idempotencyAmountCents = this.amountCents
					this.idempotencyKey = this.newIdempotencyKey()
					this.saveDraft()
				}

				this.submitting = true
				try {
					await createMerchantWithdrawal(this.amountCents, this.idempotencyKey)
					uni.removeStorageSync(WITHDRAWAL_DRAFT_KEY)
					showToast('提现申请已提交，等待审核')
					setTimeout(() => uni.navigateBack({ delta: 1 }), 450)
				} catch (error) {
					showToast(error?.message || '提现申请失败')
				} finally {
					this.submitting = false
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.merchant-withdraw-page {
		min-height: 100vh;
		padding-bottom: calc(150rpx + env(safe-area-inset-bottom));
		background: #ffffff;
	}

	.merchant-withdraw-page .proto-header {
		background: #2aa9a9 !important;
		border-bottom-color: rgba(255, 255, 255, 0.18);
	}

	.withdraw-main { padding: 26rpx 32rpx 36rpx; }
	.withdraw-balance { display: flex; align-items: center; flex-direction: column; padding: 30rpx 0 78rpx; }
	.withdraw-label { color: var(--proto-muted, #7d898c); font-size: 24rpx; }
	.withdraw-balance-value { margin-top: 10rpx; color: var(--proto-error, #e45b61); font-size: 50rpx; font-weight: 750; }
	.withdraw-balance-value text { margin-right: 5rpx; color: var(--proto-muted, #7d898c); font-size: 31rpx; font-weight: 600; }
	.withdraw-amount-block { padding: 0 4rpx; }
	.withdraw-section-label { color: var(--proto-text, #20252b); font-size: 23rpx; font-weight: 700; }
	.withdraw-amount-entry { display: flex; align-items: center; gap: 16rpx; margin-top: 16rpx; padding: 14rpx 0 17rpx; border-bottom: 1rpx solid #dfe5e6; }
	.withdraw-currency { color: var(--proto-text, #20252b); font-size: 42rpx; font-weight: 650; }
	.withdraw-amount-input { flex: 1; min-width: 0; height: 58rpx; color: var(--proto-text, #20252b); font-size: 34rpx; }
	.withdraw-placeholder { color: #929da0; font-size: 28rpx; }
	.withdraw-all { flex: 0 0 auto; color: var(--proto-primary-dark, #006a6a); font-size: 22rpx; font-weight: 700; }
	.withdraw-error { display: block; margin-top: 12rpx; color: var(--proto-error, #d9363e); font-size: 19rpx; }
	.withdraw-account { margin-top: 42rpx; padding: 22rpx 20rpx; background: #f4f8f8; border-radius: 14rpx; }
	.withdraw-account-heading { display: flex; align-items: center; justify-content: space-between; color: var(--proto-text, #20252b); font-size: 22rpx; font-weight: 750; }
	.withdraw-account-heading > text:last-child { display: flex; align-items: center; color: var(--proto-primary-dark, #006a6a); font-size: 19rpx; font-weight: 600; }
	.withdraw-account-detail { display: flex; flex-direction: column; gap: 9rpx; margin-top: 17rpx; color: var(--proto-muted, #6f8085); font-size: 19rpx; line-height: 1.4; }
	.withdraw-account-name { color: var(--proto-text, #20252b); font-size: 23rpx; font-weight: 700; }
	.withdraw-account-empty { display: block; margin-top: 18rpx; color: #cf7b2a; font-size: 22rpx; font-weight: 650; }
	.withdraw-note { display: block; margin: 22rpx 4rpx 0; color: var(--proto-muted, #6f8085); font-size: 18rpx; line-height: 1.55; }
	.withdraw-footer { position: fixed; right: 0; bottom: 0; left: 0; padding: 18rpx 30rpx calc(18rpx + env(safe-area-inset-bottom)); background: rgba(255, 255, 255, 0.98); border-top: 1rpx solid #edf1f2; }
	.withdraw-submit { display: flex; align-items: center; justify-content: center; width: 100%; height: 82rpx; margin: 0; color: #ffffff; background: #2aa9a9; border: 0; border-radius: 42rpx; font-size: 27rpx; font-weight: 800; line-height: 1; }
	.withdraw-submit[disabled] { color: rgba(255, 255, 255, 0.88); background: #91cece; }
</style>
