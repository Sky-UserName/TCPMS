<template>
	<view class="proto-page me-page">
		<view class="me-profile-hero" :style="{ paddingTop: statusBarHeightRpx + 12 + 'rpx' }">
			<text class="me-profile-page-title">我的</text>
			<view class="me-profile-row">
				<view class="me-avatar-wrap">
					<image v-if="loggedIn" :src="avatar" mode="aspectFill" class="me-avatar"></image>
					<view v-else class="me-avatar guest"><ProtoIcon name="user" tone="white" :size="72" /></view>
					<view class="avatar-edit"><ProtoIcon name="edit" tone="white" :size="19" /></view>
				</view>
				<view class="me-profile-copy" @tap="goLogin">
					<text class="me-profile-name">{{ loggedIn ? profile.name : '去登录' }}</text>
					<view class="me-profile-sub"><ProtoIcon name="phone" tone="white" :size="20" /><text>{{ loggedIn ? (profile.phone || '完善手机号') : '登录后享受更多服务' }}</text></view>
				</view>
				<button class="me-home-button" hover-class="none" @tap="loggedIn ? showSettings() : goLogin()">我的主页</button>
			</view>
			<view class="me-profile-fade" aria-hidden="true"></view>
		</view>

		<view class="me-panel order-panel">
			<view class="me-panel-heading"><view class="me-heading-title"><text>酒店订单</text><text class="me-heading-caption">{{ !loggedIn ? '登录后同步' : (ordersSyncError ? '同步失败' : '实时同步') }}</text></view><view @tap="goOrders('all')"><text>查看更多</text><ProtoIcon name="chevron-right" :size="22" /></view></view>
			<view class="me-order-summary"><view><text class="me-order-total">{{ orders.length }}</text><text>笔订单</text></view><text>{{ !loggedIn ? '登录后查看你的预订与入住记录' : (ordersSyncError ? '当前显示本机缓存' : '状态实时更新，入住更安心') }}</text></view>
			<view class="me-order-grid">
				<view v-for="item in orderShortcuts" :key="item.key" class="me-order-entry" @tap="goOrders(item.key)">
					<view class="me-order-icon"><ProtoIcon :name="item.icon" :size="36" /></view>
					<text>{{ item.label }}</text>
				</view>
			</view>
		</view>

		<!-- 商城订单：与酒店订单并列的另一套订单体系，状态和页面完全独立 -->
		<view class="me-panel order-panel mall-order-panel">
			<view class="me-panel-heading"><view class="me-heading-title"><text>商城订单</text><text class="me-heading-caption">{{ loggedIn ? '民宿好物' : '登录后同步' }}</text></view><view @tap="goMallOrders('all')"><text>查看更多</text><ProtoIcon name="chevron-right" :size="22" /></view></view>
			<view class="me-order-grid">
				<view v-for="item in mallOrderShortcuts" :key="item.key" class="me-order-entry" @tap="goMallOrders(item.key)">
					<view class="me-order-icon"><ProtoIcon :name="item.icon" :size="36" /></view>
					<text>{{ item.label }}</text>
				</view>
			</view>
		</view>

		<view v-if="merchantPanelVisible" class="me-panel merchant-panel">
			<view class="me-panel-heading merchant-panel-heading">
				<view class="me-heading-title"><text>民宿管理</text><text class="me-heading-caption">共 {{ merchantStoreCount }} 家</text></view>
				<view class="merchant-store-switch" @tap="handleMerchantStore"><text>{{ merchant.role || '店主' }}</text><ProtoIcon name="chevron-down" :size="22" /></view>
			</view>
			<view class="merchant-summary">
				<view class="merchant-summary-copy">
					<view class="merchant-summary-title-row" @tap="openStorePicker">
						<text class="merchant-summary-title">{{ merchant.storeName || '选择民宿' }}</text>
						<ProtoIcon name="chevron-down" :size="24" />
					</view>
					<text class="merchant-summary-desc">{{ merchantSummaryText }}</text>
				</view>
				<view class="merchant-summary-status" :class="merchant.status"><ProtoIcon :name="merchantStatusIcon" :size="26" /><text>{{ merchantStatusLabel }}</text></view>
			</view>
			<view class="merchant-grid">
				<view v-for="item in merchantEntries" :key="item.key" class="merchant-entry" :class="{ disabled: item.disabled }" @tap="handleMerchantEntry(item)">
					<view class="merchant-entry-icon"><image v-if="item.iconUrl" :src="item.iconUrl" mode="aspectFit" /><ProtoIcon v-else :name="item.icon" :size="38" /></view>
					<text class="merchant-entry-title">{{ item.title }}</text>
					<text v-if="item.disabled" class="merchant-entry-status">待开放</text>
				</view>
			</view>
			<view v-if="merchantMenuError" class="merchant-menu-error" @tap="loadMerchantEntries">管理入口同步失败，点击重试</view>
		</view>

		<view class="me-panel function-panel">
			<view class="me-panel-heading"><text>我的功能</text></view>
			<view class="me-function-grid">
				<view v-for="item in visibleFeatureEntries" :key="item.title" class="me-function-entry" @tap="handleFeature(item)">
					<view class="me-function-icon">
						<ProtoIcon :name="item.icon" :size="38" />
						<view v-if="item.badge === 'unreadCount' && unreadMessageCount" class="me-function-badge">{{ unreadMessageCount > 99 ? '99+' : unreadMessageCount }}</view>
					</view>
					<text>{{ item.title }}</text>
				</view>
			</view>
		</view>

		<!-- 门店切换：一个账号可以有多家审核通过的民宿 -->
		<view v-if="storePickerVisible" class="store-picker-mask" @tap="closeStorePicker">
			<view class="store-picker" @tap.stop>
				<view class="store-picker-head">
					<text class="store-picker-title">切换民宿</text>
					<text class="store-picker-close" @tap="closeStorePicker">关闭</text>
				</view>
				<scroll-view scroll-y class="store-picker-list">
					<view
						v-for="store in switchableStores"
						:key="store.id"
						class="store-picker-item"
						:class="{ active: store.isCurrent }"
						@tap="chooseStore(store)"
					>
						<view class="store-picker-copy">
							<text class="store-picker-name">{{ store.name }}</text>
							<text class="store-picker-desc">{{ store.city || '未填写城市' }} · {{ store.statusLabel }}</text>
						</view>
						<ProtoIcon v-if="store.isCurrent" name="check" :size="30" />
					</view>
					<view v-if="!switchableStores.length" class="store-picker-empty">还没有审核通过的民宿，先去「入驻申请」提交资料</view>
				</scroll-view>
				<view class="store-picker-manage" @tap="manageStores">管理我的民宿</view>
			</view>
		</view>

		<ProtoBottomNav active="me" variant="root" />
	</view>
</template>

<script>
	import ProtoBottomNav from '@/components/ProtoBottomNav.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { goPage, goTab, prototypeImages, showToast } from '@/common/prototype.js'
	import { getApiToken, getGuests, getMerchantProfile, getOrders, getProfile, isLoggedIn, logout, saveMerchantProfile, setLoggedIn } from '@/common/app-store.js'
	import { IS_DEV_BUILD } from '@/common/env.js'
	import { fetchMerchantPermissionMenus, fetchMerchantProfile, fetchMerchantStores, fetchMiniappProfile, fetchMyMessages, fetchMySummary, fetchRemoteOrders, getApiAssetUrl, setActiveMerchantStore } from '@/common/api.js'
	import { scanAndVerifyOrder } from '@/common/verify.js'

	// 个人中心「民宿管理」不展示的入口：发布房源、订阅消息。
	const HIDDEN_MERCHANT_MENU_KEYS = ['publish', 'subscriptions']
	const HIDDEN_MERCHANT_MENU_ROUTES = ['/pages/merchant/publish', '/pages/merchant/messages']
	// 订单列表是 tabBar 页，switchTab 不支持带参数，用一次性缓存把要看的分类传过去。
	const ORDER_TAB_STORAGE_KEY = 'tcpms.orderListTab'

	export default {
		components: { ProtoBottomNav, ProtoIcon },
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
				loggedIn: false,
				profile: {
					name: '微信用户',
					uid: '',
					phone: '',
					avatar: prototypeImages.avatar
				},
				avatar: prototypeImages.avatar,
				orders: [],
				ordersSyncError: false,
				merchant: getMerchantProfile(),
				guests: [],
				orderShortcuts: [
					{ key: 'all', label: '全部', icon: 'wallet', badge: '' },
					{ key: 'pay', label: '待支付', icon: 'clock', badge: '' },
					{ key: 'stay', label: '可使用', icon: 'receipt', badge: '' },
					{ key: 'done', label: '已使用', icon: 'check-circle', badge: '' },
					{ key: 'refund', label: '取消/退款', icon: 'refresh', badge: '' }
				],
				// 商城订单走自己的状态页签，和上面酒店订单不是同一套状态机。
				mallOrderShortcuts: [
					{ key: 'all', label: '全部', icon: 'receipt' },
					{ key: 'pendingPayment', label: '待付款', icon: 'clock' },
					{ key: 'pendingShipment', label: '待发货', icon: 'store' },
					{ key: 'pendingReceipt', label: '待收货', icon: 'location' },
					{ key: 'afterSale', label: '售后', icon: 'help' }
				],
				featureEntries: [
					// 消息已从底部栏让位给社区，入口收到这里，未读数用角标提示。
					{ title: '消息中心', icon: 'document', route: '/pages/message/list', badge: 'unreadCount' },
					{ title: '入驻申请', icon: 'store', action: 'apply' },
					{ title: '在线客服', icon: 'support', route: '/pages/service/contact' },
					...(IS_DEV_BUILD ? [{ title: '清除本地缓存', icon: 'refresh', action: 'clearLocal' }] : []),
					{ title: '退出登录', icon: 'refresh', action: 'logout' }
				],
				merchantEntries: [],
				merchantMenuError: false,
				unreadMessageCount: 0,
				// 账号名下的民宿列表与切换弹层
				merchantStores: [],
				storePickerVisible: false,
				switchingStore: false,
				travelEntries: [
					{ title: '常用入住人', desc: '添加常用入住人，预订时免重复输入', icon: 'group', route: '/pages/me/guests' }
				],
				serviceEntries: [
					{ title: '官方微信客服', desc: '在线解答预订变更、房费退还与入住咨询', icon: 'support', route: '/pages/service/contact' },
					{ title: '联系直营门店', desc: '快速呼叫前台管家、停车指引与房卡取用', icon: 'store', route: '/pages/service/contact' },
					{ title: '出行攻略与旅宿公告', desc: '探索本地私房指南与时令特惠活动', icon: 'book', route: '/pages/content/detail' }
				],
				policyEntries: [
					{ title: '用户服务协议', desc: '', icon: 'document', route: '/pages/rule/index' },
					{ title: '用户隐私手册', desc: '', icon: 'shield', route: '/pages/rule/index?tab=privacy' },
					{ title: '关于择居青旅', desc: '', icon: 'info', version: 'v2.4.1', message: '择居青旅住宿预订小程序' }
				]
			}
		},
		computed: {
			merchantPanelVisible() {
				return Boolean(this.loggedIn && this.merchant.enabled && this.merchant.status === 'approved')
			},
			merchantStoreCount() {
				if (this.merchantStores.length) return this.merchantStores.length
				return Number(this.merchant.storeCount || (this.merchant.storeId ? 1 : 0))
			},
			// 只把审核通过的门店放进切换列表，审核中的门店无法切换管理。
			switchableStores() {
				return this.merchantStores.filter((store) => store.status === 'approved')
			},
			merchantSummaryText() {
				if (this.merchant.status === 'pending') return '资料审核中 · 审核期间门店和所有房间暂不展示'
				if (this.merchant.status === 'rejected') return '资料未通过 · 请修改资料后重新提交'
				return `已审核 · ${this.merchant.roomCount || 0} 间房源在管理`
			},
			merchantStatusLabel() {
				if (this.merchant.status === 'pending') return '审核中'
				if (this.merchant.status === 'rejected') return '未通过'
				return '经营中'
			},
			merchantStatusIcon() {
				if (this.merchant.status === 'pending') return 'clock'
				if (this.merchant.status === 'rejected') return 'info'
				return 'verified'
			},
			visibleFeatureEntries() {
				const merchantApproved = this.loggedIn && this.merchant.enabled && this.merchant.status === 'approved'
				return merchantApproved ? this.featureEntries.filter((item) => item.action !== 'apply') : this.featureEntries
			},
			todayOrder() {
				return this.orders.find((order) => order.statusKey === 'stay' || order.statusKey === 'pay')
			},
			todayOrderText() {
				return this.todayOrder ? `当前预订：${this.todayOrder.room}` : '暂无进行中的预订'
			}
		},
		async onShow() {
			uni.hideTabBar({ animation: false, fail: () => {} })
			this.refreshData()
			await this.refreshMiniappProfile()
			await this.refreshAccount()
			this.loadMerchantEntries()
			this.loadMerchantStores()
			this.refreshRemoteOrders()
			this.loadUnreadMessageCount()
		},
		methods: {
			async loadUnreadMessageCount() {
				// 消息不在底栏了，这里用角标兜住「漏看消息」的风险；失败只影响角标，不打扰用户。
				if (!getApiToken()) {
					this.unreadMessageCount = 0
					return
				}
				try {
					const messages = await fetchMyMessages()
					const list = Array.isArray(messages) ? messages : []
					this.unreadMessageCount = list.filter((item) => item && item.unread).length
				} catch (error) {
					this.unreadMessageCount = 0
				}
			},
			async refreshAccount() {
				if (!getApiToken()) return
				try {
					const [profile, summary] = await Promise.all([fetchMerchantProfile(), fetchMySummary()])
					if (profile) {
						this.merchant = {
							...this.merchant,
							enabled: Boolean(profile.enabled),
							status: profile.status || 'unapplied',
							storeId: profile.storeId || '',
							storeName: profile.storeName || '',
							role: profile.role || '',
							roomCount: Number(profile.roomCount || 0),
							storeCount: Number(profile.storeCount || 0),
							pendingOrderCount: Number(profile.pendingOrderCount || 0)
						}
						saveMerchantProfile(this.merchant)
					}
					if (summary) {
						const guestCount = Number(summary.guestCount || 0)
						const guestEntry = this.travelEntries.find((item) => item.title === '常用入住人')
						if (guestEntry) {
							guestEntry.desc = guestCount
								? `已登记${guestCount}位常入住人，预订时免重复输入`
								: '添加常用入住人，预订时免重复输入'
						}
					}
				} catch (error) {
					// 接口异常时保留上一次缓存，不阻塞个人中心其他数据。
				}
			},
			async refreshMiniappProfile() {
				if (!getApiToken()) return
				try {
					const remoteProfile = await fetchMiniappProfile()
					if (!remoteProfile?.id) return
					setLoggedIn({
						uid: remoteProfile.id,
						name: remoteProfile.nickname || this.profile.name || '微信用户',
						phone: remoteProfile.phoneNumber || this.profile.phone || '',
						// 后端头像存的是 /uploads/avatars/...，小程序不转绝对地址会显示空白。
						avatar: getApiAssetUrl(remoteProfile.avatarUrl) || this.profile.avatar || prototypeImages.avatar
					})
					this.refreshData()
				} catch (error) {
					// apiRequest handles expired tokens and redirects to the login page.
				}
			},
			async refreshRemoteOrders() {
				if (!this.loggedIn) return
				try {
					this.refreshData(await fetchRemoteOrders())
					this.ordersSyncError = false
				} catch (error) {
					this.ordersSyncError = true
				}
			},
			async loadMerchantEntries() {
				this.merchantMenuError = false
				try {
					const items = await fetchMerchantPermissionMenus()
					const entries = items
						.filter((item) => item.key && item.title && /^\/pages\/[A-Za-z0-9/_-]+$/.test(item.route || ''))
						.filter((item) => !HIDDEN_MERCHANT_MENU_KEYS.includes(item.key) && !HIDDEN_MERCHANT_MENU_ROUTES.includes(item.route))
						.map((item) => ({
							...item,
							icon: item.iconKey || 'store',
							iconUrl: item.iconUrl || '',
							route: item.key === 'property' || item.route === '/pages/merchant/index' ? '/pages/merchant/apply' : item.route
						}))
					if (!entries.some((item) => item.key === 'notice' || item.route === '/pages/merchant/notice')) {
						const settingsIndex = entries.findIndex((item) => item.key === 'settings')
						const noticeEntry = { key: 'notice', title: '预定须知', icon: 'document', iconUrl: '', route: '/pages/merchant/notice' }
						entries.splice(settingsIndex >= 0 ? settingsIndex + 1 : entries.length, 0, noticeEntry)
					}
					this.merchantEntries = entries
				} catch (error) {
					this.merchantEntries = []
					this.merchantMenuError = true
				}
			},
			refreshData(remoteOrders = null) {
				this.profile = getProfile()
				this.loggedIn = isLoggedIn()
				this.avatar = this.profile.avatar || prototypeImages.avatar
				// 与订单列表页保持一致：未登录不展示任何订单。
				// 本机可能残留上一个账号的订单缓存，直接读出来会变成「没登录却有 4 笔订单」。
				this.orders = this.loggedIn
					? (Array.isArray(remoteOrders) ? remoteOrders : getOrders())
					: []
				if (!this.loggedIn) this.ordersSyncError = false
				this.merchant = getMerchantProfile()
				this.guests = getGuests()
				this.orderShortcuts = [
					{ key: 'all', label: '全部', icon: 'wallet', badge: String(this.orders.length) },
					{ key: 'pay', label: '待支付', icon: 'clock', badge: String(this.orders.filter((order) => order.statusKey === 'pay').length) },
					{ key: 'stay', label: '可使用', icon: 'receipt', badge: String(this.orders.filter((order) => order.statusKey === 'stay').length) },
					{ key: 'done', label: '已使用', icon: 'check-circle', badge: String(this.orders.filter((order) => order.statusKey === 'done').length) },
					{ key: 'refund', label: '取消/退款', icon: 'refresh', badge: String(this.orders.filter((order) => ['refund', 'cancel'].includes(order.statusKey)).length) }
				]
			},
			handleFeature(item) {
				if (item.route) {
					goPage(item.route)
					return
				}
				if (item.action === 'logout') {
					if (!this.loggedIn) {
						showToast('当前未登录')
						return
					}
					uni.showModal({
						title: '退出登录',
						content: '退出后需要重新进行微信授权登录',
						confirmText: '退出',
						success: (result) => {
							if (!result.confirm) return
							logout()
							uni.reLaunch({ url: '/pages/auth/login' })
						}
					})
					return
				}
				if (item.action === 'apply') {
					this.applyMerchant()
					return
				}
				if (item.action === 'clearLocal') {
					uni.showModal({
						title: '清除本地缓存',
						content: '会清空本地订单、收藏、常用入住人和登录状态，服务端数据不受影响。',
						confirmText: '清除',
						success: (result) => {
							if (!result.confirm) return
							try {
								uni.clearStorageSync()
							} catch (error) {
								// 清缓存失败时保持页面不变，避免误导用户。
							}
							uni.reLaunch({ url: '/pages/index/index' })
						}
					})
					return
				}
				showToast('功能即将开放')
			},
			applyMerchant() {
				if (!this.loggedIn) {
					this.goLogin()
					return
				}
				goPage('/pages/merchant/apply')
			},
			handleMerchantEntry(item) {
				if (item.disabled) {
					showToast('该功能将在商家服务完善后开放')
					return
				}
				// 扫码核销已改为直接唤起微信扫码，不再进入单独的核销页。
				if (item.key === 'verify' || item.route === '/pages/merchant/verify') {
					scanAndVerifyOrder()
					return
				}
				if (item.route) {
					goPage(item.route)
				}
			},
			async loadMerchantStores() {
				if (!this.loggedIn || !getApiToken()) {
					this.merchantStores = []
					return
				}
				try {
					const { stores } = await fetchMerchantStores()
					this.merchantStores = Array.isArray(stores) ? stores : []
				} catch (error) {
					// 民宿列表拉取失败时保留旧数据，不影响订单等主流程。
				}
			},
			async openStorePicker() {
				if (!this.loggedIn) {
					this.goLogin()
					return
				}
				// 打开前刷新一次，避免刚审核通过的门店不在列表里。
				await this.loadMerchantStores()
				this.storePickerVisible = true
			},
			closeStorePicker() {
				this.storePickerVisible = false
			},
			async chooseStore(store) {
				if (!store?.id || this.switchingStore) return
				if (store.isCurrent) {
					this.closeStorePicker()
					return
				}
				this.switchingStore = true
				try {
					await setActiveMerchantStore(store.id)
					this.storePickerVisible = false
					// 切换后所有商家接口都会按新门店取数，这里把首页数据整体刷一遍。
					await this.refreshAccount()
					await this.loadMerchantStores()
					this.loadMerchantEntries()
					this.refreshRemoteOrders()
					showToast(`已切换到「${store.name}」`)
				} catch (error) {
					showToast(error?.message || '切换民宿失败，请稍后重试')
				} finally {
					this.switchingStore = false
				}
			},
			manageStores() {
				this.closeStorePicker()
				goPage('/pages/merchant/apply')
			},
			handleMerchantStore() {
				this.openStorePicker()
			},
			handleEntry(item) {
				if (!this.loggedIn && item.route) {
					this.goLogin()
					return
				}
				if (item.route) {
					goPage(item.route)
					return
				}
				showToast(item.message || '暂无可用信息')
			},
			// 点哪个分类（待支付/可使用…）就带着它进订单页，而不是永远打开「全部」。
			goOrders(tab = 'all') {
				try {
					uni.setStorageSync(ORDER_TAB_STORAGE_KEY, String(tab || 'all'))
				} catch (error) {
					// 缓存写失败不影响跳转，订单页会退回「全部」。
				}
				// 订单页已从 tabBar 让位给商城，只能用 navigateTo。
				uni.navigateTo({ url: '/pages/order/list', fail: () => uni.reLaunch({ url: '/pages/order/list' }) })
			},
			goMallOrders(tab = 'all') {
				goPage(`/pages/mall/order/list?status=${encodeURIComponent(tab || 'all')}`)
			},
			goTodayOrder() {
				if (this.todayOrder) {
					goPage(`/pages/order/detail?id=${this.todayOrder.id}`)
					return
				}
				goTab('/pages/store/list')
			},
			goLogin() {
				goPage('/pages/auth/login')
			},
			copyProfileCode() {
				uni.setClipboardData({
					data: `择居青旅会员 UID ${this.profile.uid || '未登录'}`,
					success: () => showToast('会员信息已复制')
				})
			},
			showSettings() {
				uni.showModal({
					title: '个人设置',
					content: '当前账号资料由微信授权提供，如需修改请联系官方客服。',
					showCancel: false
				})
			}
		}
	}
</script>

<style lang="scss" scoped>
	.me-page {
		padding-bottom: 136rpx;
		padding-bottom: calc(136rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(136rpx + env(safe-area-inset-bottom));
	}


</style>

<style lang="scss" scoped>
	.me-page {
		padding-bottom: 150rpx;
		background: #ffffff;
	}

	.me-profile-hero {
		position: relative;
		overflow: hidden;
		padding-right: 24rpx;
		padding-left: 24rpx;
		background: #28a0a0;
	}

	.me-profile-fade {
		height: 68rpx;
		margin: 0 -24rpx;
		background: linear-gradient(180deg, #28a0a0 0%, #ffffff 100%);
	}

	.me-profile-page-title {
		display: flex;
		align-items: center;
		justify-content: center;
		height: 72rpx;
		margin-bottom: 12rpx;
		color: #ffffff;
		font-size: 34rpx;
		font-weight: 750;
		line-height: 1;
		text-shadow: 0 2rpx 8rpx rgba(0, 61, 80, 0.18);
	}

	.me-profile-row {
		display: flex;
		align-items: center;
		gap: 18rpx;
		min-height: 146rpx;
	}

	.me-avatar-wrap {
		position: relative;
		flex: 0 0 auto;
		width: 116rpx;
		height: 116rpx;
	}

	.me-avatar {
		width: 116rpx;
		height: 116rpx;
		border: 6rpx solid rgba(255, 255, 255, 0.76);
		border-radius: 50%;
		box-shadow: 0 8rpx 24rpx rgba(0, 57, 88, 0.18);
	}

	.me-avatar.guest {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 116rpx;
		height: 116rpx;
		color: rgba(255, 255, 255, 0.92);
		background: rgba(4, 58, 89, 0.24);
		border: 6rpx solid rgba(255, 255, 255, 0.76);
		border-radius: 50%;
		box-shadow: 0 8rpx 24rpx rgba(0, 57, 88, 0.18);
	}

	.avatar-edit {
		position: absolute;
		right: -4rpx;
		bottom: -2rpx;
		display: flex;
		align-items: center;
		justify-content: center;
		width: 36rpx;
		height: 36rpx;
		color: #ffffff;
		background: #168f9c;
		border: 3rpx solid rgba(255, 255, 255, 0.9);
		border-radius: 50%;
		box-shadow: 0 4rpx 12rpx rgba(0, 57, 88, 0.2);
	}

	.me-profile-copy {
		flex: 1;
		min-width: 0;
		padding-top: 2rpx;
	}

	.me-profile-name {
		display: block;
		overflow: hidden;
		color: #ffffff;
		font-size: 36rpx;
		font-weight: 850;
		line-height: 1.2;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.me-profile-sub {
		display: flex;
		align-items: center;
		margin-top: 14rpx;
		overflow: hidden;
		color: rgba(255, 255, 255, 0.82);
		font-size: 20rpx;
		line-height: 1.35;
	}

	.me-profile-sub .proto-icon {
		flex: 0 0 auto;
		margin-right: 7rpx;
	}

	.me-profile-sub > text {
		flex: 1;
		min-width: 0;
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.me-home-button {
		flex: 0 0 auto;
		width: 132rpx;
		height: 58rpx;
		margin: 0;
		padding: 0 10rpx;
		color: #087c87;
		background: rgba(255, 255, 255, 0.94);
		border: 1rpx solid rgba(255, 255, 255, 0.98);
		border-radius: 29rpx;
		font-size: 21rpx;
		font-weight: 750;
		line-height: 56rpx;
		box-shadow: 0 6rpx 14rpx rgba(0, 57, 88, 0.12);
	}

	.me-home-button::after {
		display: none;
	}

	.me-panel {
		margin: 18rpx 24rpx 0;
		padding: 22rpx 26rpx 24rpx;
		background: #ffffff;
		border: 1rpx solid #e0e7ed;
		border-radius: 20rpx;
		box-shadow: 0 6rpx 18rpx rgba(21, 73, 112, 0.05);
	}

	.order-panel {
		margin-top: 0;
	}

	.me-panel-heading {
		display: flex;
		align-items: center;
		justify-content: space-between;
		color: #151f28;
		font-size: 31rpx;
		font-weight: 850;
	}

	.me-heading-title {
		display: flex;
		align-items: baseline;
		gap: 10rpx;
	}

	.me-heading-caption {
		color: var(--proto-primary-dark);
		font-size: 17rpx;
		font-weight: 500;
	}

	.me-panel-heading > text::before {
		display: inline-block;
		width: 8rpx;
		height: 31rpx;
		margin-right: 12rpx;
		background: var(--proto-primary);
		border-radius: 6rpx;
		content: '';
		vertical-align: -5rpx;
	}

	.me-panel-heading > .me-heading-title {
		color: #151f28;
		font-size: 31rpx;
		font-weight: 850;
	}

	.me-panel-heading > .me-heading-title > text:first-child::before {
		display: inline-block;
		width: 8rpx;
		height: 31rpx;
		margin-right: 12rpx;
		background: var(--proto-primary);
		border-radius: 6rpx;
		content: '';
		vertical-align: -5rpx;
	}

	.me-panel-heading > view {
		display: flex;
		align-items: center;
		color: #8b969f;
		font-size: 22rpx;
		font-weight: 400;
	}

	.me-panel-heading > .me-heading-title > .me-heading-caption {
		color: var(--proto-primary-dark);
		font-size: 17rpx;
		font-weight: 500;
	}

	.me-order-grid {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		margin-top: 28rpx;
	}

	.me-order-summary {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 16rpx;
		padding: 14rpx 16rpx;
		color: #75828c;
		background: #eef9fb;
		border-radius: 14rpx;
		font-size: 18rpx;
	}

	.me-order-summary > view {
		display: flex;
		align-items: baseline;
		gap: 6rpx;
		color: #70808b;
	}

	.me-order-total {
		color: var(--proto-primary-dark);
		font-size: 29rpx;
		font-weight: 850;
	}

	.me-order-entry,
	.me-function-entry {
		display: flex;
		align-items: center;
		flex-direction: column;
		min-width: 0;
		color: #5d6873;
		font-size: 22rpx;
		text-align: center;
	}

	.me-order-entry {
		width: 20%;
	}

	.me-order-icon,
	.me-function-icon {
		position: relative;
		display: flex;
		align-items: center;
		justify-content: center;
		width: 62rpx;
		height: 62rpx;
		margin-bottom: 12rpx;
		color: var(--proto-primary-dark);
		background: #eef9fb;
		border-radius: 18rpx;
	}

	.me-function-badge {
		position: absolute;
		top: -10rpx;
		right: -14rpx;
		min-width: 30rpx;
		height: 30rpx;
		padding: 0 8rpx;
		color: #ffffff;
		background: #e05252;
		border-radius: 999rpx;
		font-size: 19rpx;
		line-height: 30rpx;
		text-align: center;
	}

	.me-order-entry > text,
	.me-function-entry > text {
		max-width: 126rpx;
		line-height: 1.25;
	}

	.function-panel {
		padding-bottom: 30rpx;
	}

	.merchant-panel {
		padding-bottom: 28rpx;
		background: #fafdfe;
		border-color: #cfe7ea;
	}

	.merchant-panel-heading {
		padding-bottom: 2rpx;
	}

	.merchant-store-switch {
		display: flex;
		align-items: center;
		gap: 4rpx;
		max-width: 220rpx;
		padding: 10rpx 12rpx 10rpx 16rpx;
		color: var(--proto-primary-dark);
		background: #eaf8f8;
		border-radius: 14rpx;
		font-size: 19rpx;
		font-weight: 650;
	}

	.merchant-store-switch > text {
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.merchant-summary {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 18rpx;
		padding: 18rpx 18rpx;
		background: #eaf8f8;
		border-radius: 16rpx;
	}

	.merchant-summary-copy {
		display: flex;
		flex-direction: column;
		min-width: 0;
	}

	.merchant-summary-title {
		overflow: hidden;
		color: #193338;
		font-size: 24rpx;
		font-weight: 750;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.merchant-summary-desc {
		margin-top: 7rpx;
		color: #6b8389;
		font-size: 18rpx;
	}

	.merchant-summary-status {
		display: flex;
		align-items: center;
		gap: 5rpx;
		flex: 0 0 auto;
		padding: 8rpx 12rpx;
		color: var(--proto-primary-dark);
		background: #ffffff;
		border-radius: 20rpx;
		font-size: 18rpx;
		font-weight: 700;
	}

	.merchant-summary-status.pending {
		color: #8a5a12;
		background: #fff7e8;
	}

	.merchant-summary-status.rejected {
		color: #a13f3f;
		background: #fff0f0;
	}

	.merchant-grid {
		display: flex;
		flex-wrap: wrap;
		margin-top: 24rpx;
		row-gap: 26rpx;
	}

	.merchant-entry {
		display: flex;
		align-items: center;
		flex-direction: column;
		width: 25%;
		min-height: 126rpx;
		color: #536c73;
		font-size: 19rpx;
		text-align: center;
	}

	.merchant-entry-icon {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 68rpx;
		height: 68rpx;
		margin-bottom: 10rpx;
		color: var(--proto-primary-dark);
		background: #e9f7f7;
		border: 1rpx solid #d3eeee;
		border-radius: 20rpx;
	}

	.merchant-entry-icon image {
		width: 42rpx;
		height: 42rpx;
	}

	.merchant-menu-error {
		margin-top: 14rpx;
		color: #8a4b13;
		font-size: 18rpx;
		text-align: center;
	}

	.merchant-entry-title {
		max-width: 138rpx;
		line-height: 1.3;
	}

	.merchant-entry-status {
		margin-top: 4rpx;
		color: #91a2a7;
		font-size: 16rpx;
	}

	.merchant-entry.disabled {
		opacity: 0.68;
	}

	.me-function-grid {
		display: flex;
		flex-wrap: wrap;
		margin-top: 28rpx;
		row-gap: 30rpx;
	}

	.me-function-entry {
		width: 33.3333%;
	}

	.me-function-entry:last-child {
		margin-top: 2rpx;
	}

	/* 门店名称下拉 */
	.merchant-summary-title-row {
		display: flex;
		align-items: center;
		gap: 6rpx;
		min-width: 0;
		color: var(--proto-primary-dark);
	}

	.merchant-summary-title-row .merchant-summary-title {
		max-width: 300rpx;
	}

	.store-picker-mask {
		position: fixed;
		top: 0;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 60;
		display: flex;
		align-items: flex-end;
		background: rgba(15, 34, 40, 0.45);
	}

	.store-picker {
		width: 100%;
		// 注意：内边距不要写成 padding: 26rpx 26rpx calc(...constant(...)) 这种简写。
		// WXSS 解析不了 constant(safe-area-inset-bottom) 时会把整条 padding 声明判为非法并丢弃，
		// 四个方向的内边距会一起变成 0——标题和「关闭」就会直接贴到圆角上沿、被裁掉半行字。
		padding: 26rpx;
		padding-bottom: 26rpx;
		padding-bottom: calc(26rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(26rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		border-radius: 28rpx 28rpx 0 0;
	}

	.store-picker-head {
		display: flex;
		align-items: center;
		justify-content: space-between;
		// 给标题行一个确定的高度和行高，文字在容器内垂直居中，不会顶到圆角弧线上。
		min-height: 52rpx;
		line-height: 1.2;
	}

	.store-picker-title {
		color: #151f28;
		font-size: 30rpx;
		font-weight: 800;
		line-height: 42rpx;
	}

	.store-picker-close {
		flex: 0 0 auto;
		padding: 6rpx 0 6rpx 20rpx;
		color: #8b969f;
		font-size: 22rpx;
		line-height: 32rpx;
	}

	.store-picker-list {
		max-height: 520rpx;
		margin-top: 18rpx;
	}

	.store-picker-item {
		display: flex;
		align-items: center;
		justify-content: space-between;
		gap: 16rpx;
		margin-bottom: 14rpx;
		padding: 20rpx 22rpx;
		color: #7c8b93;
		background: #f5f8fa;
		border: 1rpx solid transparent;
		border-radius: 16rpx;
	}

	.store-picker-item.active {
		color: var(--proto-primary-dark);
		background: #eaf8f8;
		border-color: #cfe7ea;
	}

	.store-picker-copy {
		display: flex;
		flex-direction: column;
		min-width: 0;
	}

	.store-picker-name {
		overflow: hidden;
		color: #1e252b;
		font-size: 24rpx;
		font-weight: 700;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.store-picker-desc {
		margin-top: 6rpx;
		color: #8b969f;
		font-size: 19rpx;
	}

	.store-picker-empty {
		padding: 40rpx 10rpx;
		color: #8b969f;
		font-size: 21rpx;
		line-height: 1.6;
		text-align: center;
	}

	.store-picker-manage {
		margin-top: 6rpx;
		padding: 22rpx;
		color: var(--proto-primary-dark);
		font-size: 24rpx;
		font-weight: 700;
		text-align: center;
	}
</style>
