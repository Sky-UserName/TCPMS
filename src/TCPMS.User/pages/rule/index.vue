<template>
	<view class="rule-page">
		<ProtoHeader :title="headerTitle" theme="green" />

		<scroll-view
			v-if="page.tabs.length"
			class="rule-tabbar"
			scroll-x
			:show-scrollbar="false"
			:scroll-into-view="tabIntoView"
		>
			<view class="rule-tabbar-inner">
				<view
					v-for="item in page.tabs"
					:id="'rule-tab-' + item.key"
					:key="item.key"
					class="rule-tab"
					:class="{ active: activeTab === item.key }"
					@tap="selectTab(item.key)"
				>
					<text class="rule-tab-label">{{ item.label }}</text>
					<view class="rule-tab-line"></view>
				</view>
			</view>
		</scroll-view>

		<scroll-view scroll-y class="rule-scroll" :scroll-top="scrollTop">
			<view v-if="loadState !== 'ready'" class="rule-doc rule-state">
				<text class="rule-state-title">{{ loadState === 'error' ? '协议内容加载失败' : '正在加载协议内容' }}</text>
				<text class="rule-state-desc">{{ loadState === 'error' ? '请检查网络后点击下方按钮重试。' : '稍候即可查看完整的服务条款与隐私说明。' }}</text>
				<button v-if="loadState === 'error'" class="proto-primary-button rule-state-button" hover-class="none" @tap="loadPage"><text>重新加载</text></button>
			</view>
			<view v-else class="rule-doc">
				<view class="rule-doc-head">
					<text v-if="activeContent.kicker || page.kicker" class="rule-doc-kicker">{{ activeContent.kicker || page.kicker }}</text>
					<text class="rule-doc-title">{{ activeContent.title || page.subtitle }}</text>
					<text v-if="page.summary" class="rule-doc-summary">{{ page.summary }}</text>
					<text v-if="docMeta" class="rule-doc-meta">{{ docMeta }}</text>
				</view>
				<block v-for="(block, index) in activeContent.blocks" :key="index">
					<text v-if="block.type === 'heading'" class="rule-heading">{{ block.text }}</text>
					<view v-else-if="block.type === 'permissions'" class="rule-permissions">
						<view v-for="item in activeContent.permissions" :key="item.title" class="sdk-item">
							<view class="sdk-icon"><ProtoIcon :name="item.icon" :size="28" /></view>
							<view class="sdk-main">
								<text class="sdk-title">{{ item.title }}</text>
								<text class="sdk-desc">{{ item.desc }}</text>
							</view>
							<text class="proto-pill" :class="item.required ? 'warn' : 'info'">{{ item.required ? '必要' : '可选' }}</text>
						</view>
					</view>
					<text v-else-if="block.type === 'paragraph'" class="rule-paragraph">{{ block.text }}</text>
				</block>
			</view>
		</scroll-view>

		<view v-if="loadState === 'ready'" class="rule-footer">
			<button class="proto-primary-button rule-agree" hover-class="none" @tap="acceptAll"><text>我已全部阅读并同意</text></button>
		</view>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchPageContent } from '@/common/api.js'

	const EMPTY_PAGE = {
		key: 'rule',
		title: '',
		subtitle: '',
		kicker: '',
		summary: '',
		version: '',
		effectiveAt: '',
		tabs: []
	}

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				activeTab: '',
				loadState: 'loading',
				page: { ...EMPTY_PAGE },
				fromLogin: false,
				tabIntoView: '',
				scrollTop: 0
			}
		},
		computed: {
			// 从登录页带 tab 进来时，标题直接显示对应条款名称，避免用户以为跳错了页面。
			headerTitle() {
				const titles = { privacy: '用户隐私手册', membership: '会员注册条款' }
				return titles[this.activeTab] || '规则与政策'
			},
			activeContent() {
				const tabs = this.page.tabs || []
				return tabs.find((item) => item.key === this.activeTab) || tabs[0] || { blocks: [], permissions: [] }
			},
			// 页面信息里维护的日期合并成一行，比原来的大卡片更贴近条款阅读场景。
			docMeta() {
				const parts = []
				const updated = String(this.activeContent.updatedAt || '').trim()
				const version = String(this.page.version || '').trim()
				// 选项卡自带的更新日期优先，避免和页面级的版本日期重复展示。
				if (updated) parts.push(updated)
				else if (version) parts.push(`更新日期：${version}`)
				if (this.page.effectiveAt) parts.push(`${this.page.effectiveAt} 生效`)
				return parts.join('    ·    ')
			}
		},
		onLoad(options) {
			this.activeTab = options && options.tab ? options.tab : ''
			this.fromLogin = Boolean(options && options.from === 'login')
			this.loadPage()
		},
		methods: {
			async loadPage() {
				if (this.loadState !== 'loading') this.loadState = 'loading'
				try {
					const data = await fetchPageContent('rule')
					this.page = { ...EMPTY_PAGE, ...data, tabs: Array.isArray(data.tabs) ? data.tabs : [] }
					if (!this.activeTab || !this.page.tabs.some((item) => item.key === this.activeTab)) {
						this.activeTab = this.page.tabs.length ? this.page.tabs[0].key : ''
					}
					this.loadState = 'ready'
					// 从登录页直接落到靠后的选项卡时，把该选项卡滚动到可视区域。
					this.$nextTick(() => {
						this.tabIntoView = this.activeTab ? `rule-tab-${this.activeTab}` : ''
					})
				} catch (error) {
					// 文案接口异常时给出重试入口，不展示过期的硬编码条款。
					this.page = { ...EMPTY_PAGE }
					this.loadState = 'error'
				}
			},
			selectTab(key) {
				if (!key || key === this.activeTab) return
				this.activeTab = key
				// scroll-top 只有值变化才会生效，用 0/1 交替把正文拉回顶部。
				this.scrollTop = this.scrollTop === 0 ? 1 : 0
			},
			acceptAll() {
				if (this.loadState !== 'ready') return
				// 从登录页进来时，回到登录页自动勾选刚才阅读的协议，省掉一次手动点击。
				if (this.fromLogin && this.activeTab) {
					uni.$emit('agreement:accept', this.activeTab)
				}
				uni.navigateBack({
					delta: 1,
					fail: () => uni.reLaunch({ url: '/pages/index/index' })
				})
			}
		}
	}
</script>

<style lang="scss" scoped>
	.rule-page {
		display: flex;
		flex-direction: column;
		height: 100vh;
		overflow: hidden;
		background: var(--proto-page);
	}

	.rule-tabbar {
		flex: 0 0 auto;
		width: 100%;
		background: var(--proto-surface);
		border-bottom: 1rpx solid rgba(197, 199, 202, 0.26);
		white-space: nowrap;
	}

	.rule-tabbar-inner {
		display: inline-block;
		padding: 0 10rpx;
		vertical-align: top;
	}

	.rule-tab {
		position: relative;
		display: inline-flex;
		align-items: center;
		justify-content: center;
		height: 96rpx;
		padding: 0 22rpx 6rpx;
		color: #5d7076;
		font-size: 26rpx;
		vertical-align: top;
	}

	.rule-tab-label {
		color: inherit;
		font-size: inherit;
		line-height: 1;
	}

	.rule-tab.active {
		color: var(--proto-primary-dark);
		font-weight: 800;
	}

	.rule-tab-line {
		position: absolute;
		bottom: 10rpx;
		left: 50%;
		width: 46rpx;
		height: 6rpx;
		margin-left: -23rpx;
		background: transparent;
		border-radius: 6rpx;
	}

	.rule-tab.active .rule-tab-line {
		background: var(--proto-primary);
	}

	.rule-scroll {
		flex: 1;
		height: 0;
		min-height: 0;
		background: var(--proto-surface);
	}

	.rule-doc {
		padding: 32rpx 32rpx 64rpx;
	}

	.rule-doc-head {
		padding-bottom: 24rpx;
		border-bottom: 1rpx solid rgba(197, 199, 202, 0.22);
	}

	.rule-doc-kicker {
		display: block;
		color: var(--proto-primary-deep);
		font-size: 20rpx;
		font-weight: 700;
		letter-spacing: 2rpx;
	}

	.rule-doc-title {
		display: block;
		margin-top: 14rpx;
		color: var(--proto-text);
		font-size: 34rpx;
		font-weight: 850;
		line-height: 1.4;
	}

	.rule-doc-summary {
		display: block;
		margin-top: 10rpx;
		color: var(--proto-muted);
		font-size: 21rpx;
		line-height: 1.6;
	}

	.rule-doc-meta {
		display: block;
		margin-top: 14rpx;
		color: #90a2a6;
		font-size: 19rpx;
		line-height: 1.5;
	}

	.rule-state {
		display: flex;
		align-items: center;
		flex-direction: column;
		padding: 150rpx 56rpx 0;
		text-align: center;
	}

	.rule-state-title {
		color: var(--proto-text);
		font-size: 28rpx;
		font-weight: 800;
	}

	.rule-state-desc {
		margin: 12rpx 0 30rpx;
		color: var(--proto-muted);
		font-size: 21rpx;
		line-height: 1.6;
	}

	.rule-state-button {
		width: 320rpx;
		height: 76rpx;
		margin: 0;
		font-size: 26rpx;
	}

	.rule-heading {
		display: block;
		margin-top: 38rpx;
		color: var(--proto-text);
		font-size: 30rpx;
		font-weight: 800;
		line-height: 1.5;
	}

	.rule-paragraph {
		display: block;
		margin-top: 18rpx;
		color: var(--proto-text);
		font-size: 26rpx;
		line-height: 1.85;
		text-align: justify;
	}

	.rule-permissions {
		display: flex;
		flex-direction: column;
		gap: 4rpx;
		margin-top: 8rpx;
	}

	.sdk-item {
		display: flex;
		align-items: center;
		gap: 14rpx;
		margin-top: 14rpx;
		padding: 18rpx;
		background: var(--proto-surface);
		border: 1rpx solid #e0e9ea;
		border-radius: 18rpx;
	}

	.sdk-icon {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 54rpx;
		height: 54rpx;
		flex: 0 0 54rpx;
		color: var(--proto-primary-dark);
		background: var(--proto-surface-tint);
		border-radius: 16rpx;
	}

	.sdk-main {
		flex: 1;
		min-width: 0;
	}

	.sdk-title,
	.sdk-desc {
		display: block;
	}

	.sdk-title {
		color: var(--proto-text);
		font-size: 22rpx;
		font-weight: 750;
	}

	.sdk-desc {
		margin-top: 5rpx;
		color: var(--proto-muted);
		font-size: 18rpx;
		line-height: 1.45;
	}

	.sdk-item .proto-pill {
		min-height: 34rpx;
		padding: 0 10rpx;
		font-size: 17rpx;
	}

	.rule-footer {
		flex: 0 0 auto;
		padding: 14rpx 24rpx;
		padding-bottom: calc(14rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(14rpx + env(safe-area-inset-bottom));
		background: rgba(255, 255, 255, 0.98);
		border-top: 1rpx solid rgba(197, 199, 202, 0.4);
		box-shadow: 0 -8rpx 24rpx rgba(32, 37, 43, 0.06);
	}

	.rule-footer .proto-primary-button {
		height: 88rpx;
		margin: 0;
		border-radius: 44rpx;
		font-size: 28rpx;
	}
</style>
