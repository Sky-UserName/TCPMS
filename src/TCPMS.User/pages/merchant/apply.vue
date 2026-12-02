<template>
	<view class="apply-page">
		<view class="apply-hero">
			<image class="apply-hero-image" :src="heroImageSrc" mode="aspectFill" @error="useLocalHero" />
			<view class="apply-hero-mask"></view>
			<view class="apply-nav" :style="{ paddingTop: statusBarHeightRpx + 'rpx', height: 88 + statusBarHeightRpx + 'rpx' }">
				<button class="apply-nav-button" hover-class="none" aria-label="返回" @tap="goBack">
					<ProtoIcon name="back" tone="white" :size="38" />
				</button>
				<text class="apply-nav-title">{{ pageTitle }}</text>
				<view class="apply-nav-tools">
					<ProtoIcon name="more" tone="white" :size="32" />
				</view>
			</view>
		</view>

		<!-- 民宿列表：一个账号可以申请多家民宿，先看列表再进表单 -->
		<view v-if="viewMode === 'list'" class="apply-list">
			<view class="apply-list-heading">
				<text class="apply-list-title">我的民宿</text>
				<text class="apply-list-count">共 {{ stores.length }} 家</text>
			</view>

			<view v-if="storesLoading" class="apply-list-empty">正在加载民宿列表…</view>
			<view v-else-if="!stores.length" class="apply-list-empty">还没有民宿，点击下方「新建民宿」开始申请</view>

			<view v-for="store in stores" :key="store.id" class="store-card">
				<image v-if="store.coverImage" class="store-card-cover" :src="store.coverImage" mode="aspectFill" />
				<view v-else class="store-card-cover store-card-cover-empty"><ProtoIcon name="house" :size="42" /></view>
				<view class="store-card-body">
					<view class="store-card-title-row">
						<text class="store-card-name">{{ store.name || '未命名民宿' }}</text>
						<text v-if="store.ownerName" class="store-card-owner">{{ store.ownerName }}</text>
					</view>
					<text class="store-card-city">{{ store.city || '未填写城市' }}</text>
					<text class="store-card-status" :class="`status-${store.status}`">{{ store.statusLabel }}</text>
					<view class="store-card-foot">
						<text class="store-card-time">申请时间：{{ formatStoreDate(store.createdAt) }}</text>
						<button class="store-card-edit" hover-class="none" @tap.stop="editStore(store)">编辑</button>
					</view>
				</view>
			</view>
		</view>

		<view v-else :key="formRenderKey" class="apply-card">
			<view v-if="statusNotice" class="apply-status" :class="`status-${applicationStatus}`">
				<view class="status-dot"></view>
				<text>{{ statusNotice }}</text>
			</view>

			<view class="apply-field">
				<text class="field-label">民宿名称</text>
				<input v-model.trim="form.name" class="field-input" maxlength="80" placeholder="请输入店铺名称" placeholder-class="field-placeholder" />
			</view>
			<view class="apply-field">
				<text class="field-label">房东姓名</text>
				<input v-model.trim="form.ownerName" class="field-input" maxlength="40" placeholder="请输入联系人姓名" placeholder-class="field-placeholder" />
			</view>
			<view class="apply-field">
				<text class="field-label">房东电话</text>
				<input v-model.trim="form.ownerPhone" class="field-input" type="number" maxlength="11" placeholder="请输入联系电话" placeholder-class="field-placeholder" />
			</view>
			<view class="apply-field apply-field-clickable" @tap="openLocationPicker">
				<text class="field-label">民宿位置</text>
				<view class="field-value-wrap">
					<text class="field-value" :class="{ empty: !locationLabel }">{{ locationLabel || '点击地图选点' }}</text>
					<ProtoIcon name="chevron-right" :size="24" />
				</view>
			</view>
			<text v-if="!locationLabel" class="field-hint">选点后自动填入省市区，详细地址同步带到下方</text>
			<view class="apply-textarea-field">
				<text class="field-label">民宿详细地址</text>
				<textarea v-model.trim="form.address" class="field-textarea" maxlength="160" placeholder="请输入详细地址" placeholder-class="field-placeholder" />
			</view>
			<view class="apply-field apply-field-clickable" @tap="chooseBusinessArea">
				<text class="field-label">选择商圈</text>
				<view class="field-value-wrap">
					<text class="field-value" :class="{ empty: !form.district }">{{ form.district || '请选择商圈' }}</text>
					<ProtoIcon name="chevron-right" :size="24" />
				</view>
			</view>

			<view class="apply-upload-section">
				<text class="upload-section-title">身份证正反面</text>
				<view class="upload-grid">
					<view v-for="item in identityUploads" :key="item.key" class="upload-box" @tap="pickImage(item.key)">
						<image v-if="form[item.key]" class="upload-preview" :src="form[item.key]" mode="aspectFill" />
						<view v-else class="upload-empty">
							<view class="upload-plus"><ProtoIcon name="plus" tone="white" :size="24" /></view>
							<text>{{ item.label }}</text>
						</view>
					</view>
				</view>
			</view>

			<view v-for="item in documentUploads" :key="item.key" class="apply-upload-section">
				<text class="upload-section-title">{{ item.label }}</text>
				<view class="upload-box" @tap="pickImage(item.key)">
					<image v-if="form[item.key]" class="upload-preview" :src="form[item.key]" mode="aspectFill" />
					<view v-else class="upload-empty">
						<view class="upload-plus"><ProtoIcon name="plus" tone="white" :size="24" /></view>
						<text>上传图片</text>
					</view>
				</view>
			</view>

			<view class="apply-upload-section room-upload-section">
				<view class="upload-title-row">
					<text class="upload-section-title">房间照片</text>
					<text class="upload-count">{{ form.roomImageUrls.length }}/9</text>
				</view>
				<view class="room-upload-grid">
					<view v-for="(image, index) in form.roomImageUrls" :key="`${image}-${index}`" class="upload-box room-upload-box">
						<image class="upload-preview" :src="image" mode="aspectFill" />
						<button class="image-remove" hover-class="none" aria-label="删除图片" @tap.stop="removeRoomImage(index)">
							<ProtoIcon name="close" tone="white" :size="20" />
						</button>
					</view>
					<view v-if="form.roomImageUrls.length < 9" class="upload-box room-upload-box" @tap="pickImage('roomImageUrls', true)">
						<view class="upload-empty">
							<view class="upload-plus"><ProtoIcon name="plus" tone="white" :size="24" /></view>
							<text>上传图片</text>
						</view>
					</view>
				</view>
			</view>

			<text class="apply-tip">图片仅用于入驻审核，请确保内容清晰、真实有效</text>
		</view>

		<view class="apply-submit-bar">
			<button v-if="viewMode === 'list'" class="apply-submit" hover-class="none" @tap="startCreate">新建民宿</button>
			<button v-else class="apply-submit" :disabled="submitting || uploadingKey" hover-class="none" @tap="submitApplication">
				{{ submitting ? '提交中...' : (isEditing ? '保存并提交审核' : '确定申请') }}
			</button>
		</view>
	</view>
</template>

<script>
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchMerchantApplication, fetchMerchantStores, submitMerchantApplication, uploadMerchantApplicationImage } from '@/common/api.js'
	import { showToast } from '@/common/prototype.js'
	import { brandImages, brandImageFallbacks } from '@/common/brand-assets.js'

	// 省市区重名（直辖市）只保留一次，拼成「河南省郑州市金水区」这样的位置文案。
	const composeRegion = (province, city, district) => {
		const parts = []
		;[province, city, district].forEach((raw) => {
			const value = String(raw || '').trim()
			if (!value || parts.includes(value)) return
			parts.push(value)
		})
		return parts.join('')
	}

	const emptyForm = () => ({
		name: '',
		ownerName: '',
		ownerPhone: '',
		province: '',
		city: '',
		district: '',
		address: '',
		standardAddress: '',
		longitude: null,
		latitude: null,
		description: '',
		idCardFrontUrl: '',
		idCardBackUrl: '',
		propertyCertificateUrl: '',
		businessLicenseUrl: '',
		doorImageUrl: '',
		roomImageUrls: []
	})

	export default {
		components: { ProtoIcon },
		data() {
			let statusBarHeightRpx = 0
			try {
				const info = uni.getSystemInfoSync()
				statusBarHeightRpx = Math.round((Number(info.statusBarHeight) || 0) * 750 / (Number(info.windowWidth) || 375))
			} catch (error) {
				statusBarHeightRpx = 0
			}
			return {
				statusBarHeightRpx,
				heroImageSrc: brandImages.hero,
				form: emptyForm(),
				// list：民宿列表；form：新建或编辑单家民宿
				viewMode: 'list',
				stores: [],
				storesLoading: false,
				// 正在编辑的门店 id，为空表示新建
				editingStoreId: '',
				// 每次进入表单自增，用于强制重建表单 DOM，避免输入框保留上一次的原生值
				formRenderKey: 0,
				// 表单资料的加载序号，切换门店/重复点新建时用来丢弃过期的异步回填
				formLoadToken: 0,
				// 从列表进入表单时，返回按钮先回列表而不是直接退出页面
				formEnteredFromList: false,
				applicationStatus: 'unapplied',
				submitting: false,
				uploadingKey: '',
				identityUploads: [
					{ key: 'idCardFrontUrl', label: '身份证正面' },
					{ key: 'idCardBackUrl', label: '身份证反面' }
				],
				documentUploads: [
					{ key: 'propertyCertificateUrl', label: '房产证/承包协议' },
					{ key: 'businessLicenseUrl', label: '营业执照' },
					{ key: 'doorImageUrl', label: '门头照片' }
				]
			}
		},
		computed: {
			pageTitle() {
				if (this.viewMode === 'list') return '民宿管理'
				return this.isEditing ? '编辑民宿资料' : '新建民宿'
			},
			isEditing() {
				return Boolean(this.editingStoreId)
			},
			locationLabel() {
				// 「民宿位置」只展示省市区，详细门牌放到下面的输入框。
				return composeRegion(this.form.province, this.form.city, this.form.district)
					|| this.form.standardAddress
					|| this.form.address
					|| ''
			},
			statusNotice() {
				if (this.applicationStatus === 'pending') return '资料审核中，审核期间门店所有房间暂不展示'
				if (this.applicationStatus === 'rejected') return '上次申请未通过，请修改资料后重新提交'
				if (this.isEditing) return '修改资料并提交后，门店会重新进入审核，审核期间房源不展示'
				return ''
			}
		},
		onLoad(options = {}) {
			// 选点页拿不到 eventChannel 时会走全局事件，这里两路都接上，回填逻辑本身是幂等的。
			uni.$on('merchant:location-selected', this.applyLocationSelection)
			const storeId = String(options.storeId || '').trim()
			if (storeId) {
				// 从「编辑资料」带门店进来，直接打开该门店的表单。
				this.openStoreForm(storeId)
				return
			}
			this.loadStores()
		},
		onUnload() {
			uni.$off('merchant:location-selected', this.applyLocationSelection)
		},
		methods: {
			// 后端托管图不可用时退回包内图片。
			useLocalHero() {
				this.heroImageSrc = brandImageFallbacks.hero
			},
			async loadStores() {
				this.storesLoading = true
				try {
					const { stores } = await fetchMerchantStores()
					this.stores = stores
					// 一家都没有时直接进表单，省掉「列表为空再点新建」这一步。
					if (!stores.length) await this.startCreate()
				} catch (error) {
					showToast(error?.message || '民宿列表加载失败')
				} finally {
					this.storesLoading = false
				}
			},
			// storeId 为空表示新建，否则载入该门店的资料。
			async openStoreForm(storeId = '') {
				const targetStoreId = String(storeId || '').trim()
				this.viewMode = 'form'
				this.editingStoreId = targetStoreId
				this.applicationStatus = 'unapplied'
				// 进表单先回到空白状态：新建必须是一张干净的表单，编辑再由接口数据覆盖。
				this.form = emptyForm()
				this.formRenderKey += 1
				// 作废上一次还没返回的加载，防止旧门店数据回填到这次的表单里。
				const loadToken = (this.formLoadToken += 1)

				// 新建时**不能**再请求 /merchant/application：
				// 该接口不带 storeId 时会返回「当前门店」的资料，会把上一家的内容填进新表单。
				if (!targetStoreId) return

				try {
					const application = await fetchMerchantApplication(targetStoreId)
					if (loadToken !== this.formLoadToken) return
					this.applicationStatus = application?.status || 'unapplied'
					if (application?.exists) {
						this.form = {
							...emptyForm(),
							...application,
							roomImageUrls: Array.isArray(application.roomImageUrls) ? application.roomImageUrls : []
						}
					}
				} catch (error) {
					if (loadToken !== this.formLoadToken) return
					showToast(error?.message || '申请资料加载失败')
					this.resetToList()
				}
			},
			startCreate() {
				this.formEnteredFromList = true
				return this.openStoreForm('')
			},
			editStore(store) {
				if (!store?.id) return
				this.formEnteredFromList = true
				this.openStoreForm(store.id)
			},
			formatStoreDate(value) {
				if (!value) return '—'
				const date = new Date(value)
				if (Number.isNaN(date.getTime())) return '—'
				const pad = (input) => String(input).padStart(2, '0')
				return `${date.getFullYear()}.${pad(date.getMonth() + 1)}.${pad(date.getDate())}`
			},
			resetToList() {
				this.viewMode = 'list'
				this.editingStoreId = ''
				this.form = emptyForm()
				// 回列表即作废在途的表单加载，避免返回列表后又被旧数据改写。
				this.formLoadToken += 1
				this.applicationStatus = 'unapplied'
				this.loadStores()
			},
			goBack() {
				// 从列表点进来的表单，返回先回列表，不直接退出页面。
				// 一家门店都没有时列表是空页，回列表会被自动弹回表单，这里直接退出页面。
				if (this.viewMode === 'form' && this.formEnteredFromList && this.stores.length) {
					this.resetToList()
					return
				}
				uni.navigateBack({
					delta: 1,
					fail: () => uni.reLaunch({ url: '/pages/me/index' })
				})
			},
			openLocationPicker() {
				const latitude = Number(this.form.latitude)
				const longitude = Number(this.form.longitude)
				const query = []
				if (Number.isFinite(latitude) && Number.isFinite(longitude) && latitude && longitude) {
					query.push(`latitude=${latitude}`, `longitude=${longitude}`)
				}
				// 带上已经填过的详细地址和行政区，逆地理编码失败时选点页也能原样回填。
				if (this.form.address) query.push(`address=${encodeURIComponent(this.form.address)}`)
				if (this.form.province) query.push(`province=${encodeURIComponent(this.form.province)}`)
				if (this.form.city) query.push(`city=${encodeURIComponent(this.form.city)}`)

				uni.navigateTo({
					url: `/pages/merchant/location${query.length ? `?${query.join('&')}` : ''}`,
					events: {
						locationSelected: (result) => this.applyLocationSelection(result)
					},
					// 页面栈满等极端情况下打不开选点页，退回微信原生的选点界面。
					fail: () => this.pickLocationNatively()
				})
			},
			applyLocationSelection(result) {
				if (!result) return
				const province = String(result.province || '').trim()
				const city = String(result.city || '').trim()
				const district = String(result.district || '').trim()
				const regionLabel = String(result.region || '').trim() || composeRegion(province, city, district)
				const detail = String(result.detail || '').trim()
				const address = String(result.address || '').trim()
				const name = String(result.name || '').trim()
				if (!regionLabel && !detail && !address && !name) return

				if (province) this.form.province = province
				if (city) this.form.city = city
				// 重新选点后行政区要跟着更新，否则「民宿位置」会停留在上一次的区县。
				if (district) this.form.district = district

				// 详细地址回填街道门牌（可继续补充门牌号），标准地址存完整地址给门店列表展示。
				const fullAddress = !regionLabel
					? detail
					: (detail.startsWith(regionLabel) ? detail : `${regionLabel}${detail}`)
				this.form.standardAddress = fullAddress || name || address
				this.form.address = detail || address || name

				const latitude = Number(result.latitude)
				const longitude = Number(result.longitude)
				if (Number.isFinite(latitude) && Number.isFinite(longitude)) {
					this.form.latitude = latitude
					this.form.longitude = longitude
				}
			},
			pickLocationNatively() {
				if (typeof uni.chooseLocation !== 'function') {
					showToast('当前环境暂不支持地图选点，请填写详细地址')
					return
				}
				uni.chooseLocation({
					success: (result) => {
						const latitude = Number(result.latitude)
						const longitude = Number(result.longitude)
						this.applyLocationSelection({
							name: result.name || '',
							address: result.address || result.name || '',
							city: result.city || '',
							district: result.district || '',
							latitude: Number.isFinite(latitude) ? latitude : null,
							longitude: Number.isFinite(longitude) ? longitude : null
						})
					}
				})
			},
			// 门店列表展示的是 standardAddress，提交时按最新的省市区 + 详细地址重新拼一次。
			composeStandardAddress() {
				const region = composeRegion(this.form.province, this.form.city, this.form.district)
				const detail = String(this.form.address || '').trim()
				if (!region) return this.form.standardAddress || detail
				return detail.startsWith(region) ? detail : `${region}${detail}`
			},
			chooseBusinessArea() {
				uni.showModal({
					title: '填写商圈',
					editable: true,
					placeholderText: '请输入商圈名称',
					content: this.form.district || '',
					success: (result) => {
						if (result.confirm && result.content) this.form.district = result.content.trim()
					}
				})
			},
			async pickImage(key, multiple = false) {
				if (this.uploadingKey) return
				uni.chooseImage({
					count: multiple ? Math.min(9 - this.form.roomImageUrls.length, 9) : 1,
					sizeType: ['compressed'],
					sourceType: ['album', 'camera'],
					success: async ({ tempFilePaths = [] }) => {
						if (!tempFilePaths.length) return
						this.uploadingKey = key
						uni.showLoading({ title: '上传中...', mask: true })
						try {
							const urls = []
							for (const filePath of tempFilePaths) {
								const result = await uploadMerchantApplicationImage(filePath)
								if (result?.url) urls.push(result.url)
							}
							if (multiple) this.form.roomImageUrls = [...this.form.roomImageUrls, ...urls].slice(0, 9)
							else if (urls[0]) this.form[key] = urls[0]
						} catch (error) {
							showToast(error?.message || '图片上传失败')
						} finally {
							this.uploadingKey = ''
							uni.hideLoading()
						}
					}
				})
			},
			removeRoomImage(index) {
				this.form.roomImageUrls.splice(index, 1)
			},
			validate() {
				const checks = [
					[this.form.name, '请输入民宿名称'],
					[this.form.ownerName, '请输入房东姓名'],
					[/^1[3-9]\d{9}$/.test(this.form.ownerPhone), '请输入正确的房东电话'],
					[this.form.address, '请选择民宿位置并填写详细地址'],
					[this.form.idCardFrontUrl, '请上传身份证正面'],
					[this.form.idCardBackUrl, '请上传身份证反面'],
					[this.form.propertyCertificateUrl, '请上传房产证或承包协议'],
					[this.form.businessLicenseUrl, '请上传营业执照'],
					[this.form.doorImageUrl, '请上传门头照片'],
					[this.form.roomImageUrls.length, '请至少上传一张房间照片']
				]
				const invalid = checks.find((item) => !item[0])
				if (invalid) {
					showToast(invalid[1])
					return false
				}
				return true
			},
			async submitApplication() {
				if (this.submitting || this.uploadingKey || !this.validate()) return
				if (!this.isEditing) {
					await this.performSubmit()
					return
				}
				uni.showModal({
					title: '确认提交审核',
					content: '修改资料后门店会进入审核，审核期间门店和所有房间在小程序不可见，审核通过后恢复。',
					confirmText: '提交审核',
					cancelText: '再想想',
					success: async (result) => {
						if (result.confirm) await this.performSubmit()
					}
				})
			},
			async performSubmit() {
				if (this.submitting) return
				this.submitting = true
				try {
					const result = await submitMerchantApplication({
						...this.form,
						// 带上门店 id 才是编辑；为空且 createNew 为真时后端会新建一家。
						storeId: this.editingStoreId || null,
						createNew: !this.editingStoreId,
						standardAddress: this.composeStandardAddress(),
						roomImageUrlsJson: JSON.stringify(this.form.roomImageUrls)
					})
					this.applicationStatus = result?.status || 'pending'
					uni.showModal({
						title: '提交成功',
						content: '资料已提交审核，审核期间门店和所有房间暂不展示。',
						showCancel: false,
						confirmText: '知道了',
						success: () => {
							if (this.formEnteredFromList) this.resetToList()
							else this.goBack()
						}
					})
				} catch (error) {
					showToast(error?.message || '提交失败，请稍后重试')
				} finally {
					this.submitting = false
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.apply-page {
		min-height: 100vh;
		padding-bottom: 150rpx;
		padding-bottom: calc(150rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(150rpx + env(safe-area-inset-bottom));
		background: #f4f7f8;
	}

	.apply-hero {
		position: relative;
		height: 300rpx;
		overflow: hidden;
		background: #2e4b58;
	}

	.apply-hero-image,
	.apply-hero-mask {
		position: absolute;
		top: 0;
		right: 0;
		bottom: 0;
		left: 0;
		width: 100%;
		height: 100%;
	}

	.apply-hero-mask {
		background: linear-gradient(180deg, rgba(16, 46, 66, 0.72) 0%, rgba(31, 71, 82, 0.34) 48%, rgba(38, 67, 72, 0.66) 100%);
	}

	.apply-nav {
		position: relative;
		z-index: 2;
		display: flex;
		align-items: center;
		justify-content: space-between;
		padding-right: 22rpx;
		padding-left: 22rpx;
	}

	.apply-nav-button,
	.apply-nav-tools {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 64rpx;
		height: 64rpx;
		padding: 0;
	}

	.apply-nav-title {
		color: #ffffff;
		font-size: 32rpx;
		font-weight: 700;
		text-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.2);
	}

	.apply-card {
		position: relative;
		z-index: 3;
		margin: -126rpx 16rpx 30rpx;
		padding: 22rpx 16rpx 42rpx;
		background: #ffffff;
		border-radius: 24rpx;
		box-shadow: 0 8rpx 30rpx rgba(31, 61, 74, 0.1);
	}

	.apply-status {
		display: flex;
		align-items: center;
		gap: 12rpx;
		margin: 0 0 16rpx;
		padding: 16rpx 20rpx;
		color: #1b6e6e;
		background: #edfafa;
		border-radius: 14rpx;
		font-size: 22rpx;
		line-height: 1.45;
	}

	.apply-status.status-rejected {
		color: #9a5513;
		background: #fff6e9;
	}

	.status-dot {
		width: 12rpx;
		height: 12rpx;
		flex: 0 0 12rpx;
		background: currentColor;
		border-radius: 50%;
	}

	.apply-field,
	.apply-textarea-field,
	.apply-upload-section {
		background: #f4f6f8;
		border-radius: 18rpx;
	}

	.apply-field {
		display: flex;
		align-items: center;
		min-height: 88rpx;
		margin-bottom: 16rpx;
		padding: 0 24rpx;
	}

	.apply-field-clickable:active,
	.upload-box:active {
		opacity: 0.78;
	}

	.field-label {
		flex: 0 0 190rpx;
		color: #35434f;
		font-size: 24rpx;
		line-height: 1.4;
	}

	.field-input,
	.field-value-wrap {
		flex: 1;
		min-width: 0;
	}

	.field-input {
		height: 76rpx;
		padding: 0;
		color: #1e252b;
		font-size: 23rpx;
		text-align: right;
	}

	.field-placeholder,
	.field-value.empty {
		color: #8f969d;
	}

	.field-value-wrap {
		display: flex;
		align-items: center;
		justify-content: flex-end;
		gap: 2rpx;
		min-height: 76rpx;
	}

	.field-value {
		max-width: 390rpx;
		overflow: hidden;
		color: #232a30;
		font-size: 23rpx;
		text-align: right;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.field-hint {
		display: block;
		margin: -6rpx 12rpx 16rpx;
		color: #98a1a8;
		font-size: 20rpx;
		line-height: 1.5;
	}

	.apply-textarea-field {
		margin-bottom: 16rpx;
		padding: 22rpx 24rpx 18rpx;
	}

	.apply-textarea-field .field-label {
		display: block;
		margin-bottom: 12rpx;
	}

	.field-textarea {
		display: block;
		width: 100%;
		height: 130rpx;
		padding: 0;
		color: #232a30;
		font-size: 23rpx;
		line-height: 1.55;
	}

	.apply-upload-section {
		margin-bottom: 16rpx;
		padding: 22rpx 24rpx 24rpx;
	}

	.upload-section-title {
		display: block;
		margin-bottom: 18rpx;
		color: #35434f;
		font-size: 24rpx;
		line-height: 1.4;
	}

	.upload-title-row {
		display: flex;
		align-items: center;
		justify-content: space-between;
	}

	.upload-title-row .upload-section-title {
		margin-bottom: 18rpx;
	}

	.upload-count {
		margin-bottom: 18rpx;
		color: #909aa1;
		font-size: 20rpx;
	}

	.upload-grid,
	.room-upload-grid {
		display: flex;
		flex-wrap: wrap;
		gap: 18rpx;
	}

	.upload-box {
		position: relative;
		display: flex;
		align-items: center;
		justify-content: center;
		width: 176rpx;
		height: 176rpx;
		overflow: hidden;
		background: #ffffff;
		border-radius: 12rpx;
	}

	.upload-preview {
		width: 100%;
		height: 100%;
	}

	.upload-empty {
		display: flex;
		align-items: center;
		flex-direction: column;
		justify-content: center;
		color: #8d979e;
		font-size: 20rpx;
	}

	.upload-plus {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 38rpx;
		height: 38rpx;
		margin-bottom: 12rpx;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 50%;
	}

	.room-upload-box {
		width: 150rpx;
		height: 150rpx;
	}

	.image-remove {
		position: absolute;
		top: 8rpx;
		right: 8rpx;
		display: flex;
		align-items: center;
		justify-content: center;
		width: 34rpx;
		height: 34rpx;
		padding: 0;
		background: rgba(0, 0, 0, 0.48);
		border-radius: 50%;
	}

	.apply-tip {
		display: block;
		padding: 4rpx 8rpx 0;
		color: #9aa4aa;
		font-size: 19rpx;
		line-height: 1.5;
		text-align: center;
	}

	.apply-submit-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 20;
		padding: 12rpx 16rpx;
		padding-bottom: calc(12rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(12rpx + env(safe-area-inset-bottom));
		background: rgba(255, 255, 255, 0.98);
		border-top: 1rpx solid #e7eaed;
		box-shadow: 0 -8rpx 22rpx rgba(31, 61, 74, 0.08);
	}

	.apply-submit {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 100%;
		height: 86rpx;
		padding: 0;
		color: #ffffff;
		background: var(--proto-primary-dark, #006a6a);
		border-radius: 43rpx;
		font-size: 29rpx;
		font-weight: 750;
	}

	.apply-submit[disabled] {
		opacity: 0.58;
	}

	/* 民宿列表 */
	.apply-list {
		position: relative;
		z-index: 3;
		margin: -126rpx 16rpx 30rpx;
	}

	.apply-list-heading {
		display: flex;
		align-items: baseline;
		justify-content: space-between;
		padding: 0 10rpx 18rpx;
	}

	.apply-list-title {
		color: #ffffff;
		font-size: 30rpx;
		font-weight: 750;
		text-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.28);
	}

	.apply-list-count {
		color: rgba(255, 255, 255, 0.86);
		font-size: 20rpx;
		text-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.28);
	}

	.apply-list-empty {
		padding: 64rpx 24rpx;
		color: #7c8b93;
		background: #ffffff;
		border-radius: 20rpx;
		font-size: 22rpx;
		line-height: 1.6;
		text-align: center;
	}

	.store-card {
		display: flex;
		gap: 18rpx;
		margin-bottom: 18rpx;
		padding: 18rpx;
		background: #ffffff;
		border-radius: 20rpx;
		box-shadow: 0 6rpx 20rpx rgba(31, 61, 74, 0.08);
	}

	.store-card-cover {
		flex: 0 0 150rpx;
		width: 150rpx;
		height: 150rpx;
		background: #e8eef1;
		border-radius: 14rpx;
	}

	.store-card-cover-empty {
		display: flex;
		align-items: center;
		justify-content: center;
		color: #9fb1b6;
	}

	.store-card-body {
		display: flex;
		flex: 1;
		flex-direction: column;
		min-width: 0;
	}

	.store-card-title-row {
		display: flex;
		align-items: center;
		gap: 10rpx;
	}

	.store-card-name {
		max-width: 300rpx;
		overflow: hidden;
		color: #1e252b;
		font-size: 26rpx;
		font-weight: 750;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.store-card-owner {
		flex: 0 0 auto;
		padding: 2rpx 10rpx;
		color: #6b8389;
		background: #f0f4f6;
		border-radius: 8rpx;
		font-size: 18rpx;
	}

	.store-card-city {
		margin-top: 8rpx;
		color: #8b969f;
		font-size: 20rpx;
	}

	.store-card-status {
		margin-top: 8rpx;
		color: #2aa9a9;
		font-size: 20rpx;
		font-weight: 700;
	}

	.store-card-status.status-pending {
		color: #c07a1e;
	}

	.store-card-status.status-rejected {
		color: #c04a4a;
	}

	.store-card-foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 14rpx;
	}

	.store-card-time {
		color: #9aa4aa;
		font-size: 18rpx;
	}

	.store-card-edit {
		height: 48rpx;
		margin: 0;
		padding: 0 26rpx;
		color: #ffffff;
		background: var(--proto-primary, #2aa9a9);
		border-radius: 24rpx;
		font-size: 20rpx;
		font-weight: 650;
		line-height: 48rpx;
	}

	.store-card-edit::after {
		display: none;
	}
</style>
