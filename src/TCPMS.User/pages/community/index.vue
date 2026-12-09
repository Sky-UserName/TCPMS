<template>
	<view class="community-page">
		<!-- 顶部：标题 + 搜索，自绘导航栏，状态栏高度由 JS 补齐 -->
		<view class="community-hero" :style="{ paddingTop: statusBarHeightRpx + 'rpx' }">
			<view class="community-hero-row">
				<text class="community-hero-title">发现</text>
				<view class="community-search">
					<ProtoIcon name="search" :size="28" />
					<input
						v-model="keywordInput"
						class="community-search-input"
						type="text"
						confirm-type="search"
						placeholder="搜索话题、地点或关键词"
						placeholder-class="community-search-placeholder"
						@confirm="applySearch"
					/>
					<view v-if="keywordInput" class="community-search-clear" @tap="clearSearch">
						<ProtoIcon name="close" :size="24" />
					</view>
				</view>
				<view class="community-hero-action" @tap="reload">
					<ProtoIcon name="refresh" :size="34" />
				</view>
			</view>

			<!-- 排序：与截图一致的三项并排，仅保留有实际数据支撑的排序方式 -->
			<view class="community-sort">
				<view
					v-for="item in sortOptions"
					:key="item.key"
					class="community-sort-item"
					:class="{ active: sort === item.key }"
					@tap="changeSort(item.key)"
				>{{ item.label }}</view>
			</view>

			<!-- 话题：等价于截图的分类胶囊 -->
			<scroll-view scroll-x class="community-topics" :show-scrollbar="false">
				<view class="community-topic-chip" :class="{ active: !activeTopicId }" @tap="selectTopic('')">全部</view>
				<view
					v-for="topic in topics"
					:key="topic.id"
					class="community-topic-chip"
					:class="{ active: activeTopicId === topic.id }"
					@tap="selectTopic(topic.id)"
				>{{ topic.name }}</view>
			</scroll-view>
		</view>

		<view v-if="activeKeyword" class="community-search-tip">
			<text>搜索「{{ activeKeyword }}」</text>
			<text class="community-search-tip-clear" @tap="clearSearch">清除</text>
		</view>

		<view v-if="loading && !posts.length" class="community-hint">正在加载社区内容…</view>
		<view v-else-if="loadError && !posts.length" class="community-hint community-hint-error" @tap="reload">{{ loadError }}，点击重试</view>
		<view v-else-if="!posts.length" class="community-empty">
			<ProtoEmptyState :title="activeKeyword ? '没有找到相关内容，换个关键词试试' : '还没有人发帖，来做第一个分享的人吧'" />
			<button v-if="!activeKeyword" class="community-empty-button" hover-class="none" @tap="goPublish">去发布</button>
		</view>

		<!-- 双列瀑布流：图片按 widthFix 由原始比例撑高，两列自然错落 -->
		<view v-else class="community-waterfall">
			<view class="community-column">
				<view v-for="item in leftColumn" :key="item.id" class="community-card" @tap="goDetail(item)">
					<view v-if="item.coverImage" class="community-card-cover">
						<image class="community-card-image" :src="asset(item.coverImage)" mode="widthFix" />
						<text v-if="item.imageCount > 1" class="community-card-image-count">{{ item.imageCount }} 图</text>
						<text v-if="item.isPinned || item.isFeatured" class="community-badge">{{ item.isPinned ? '置顶' : '精选' }}</text>
					</view>
					<view class="community-card-body">
						<text class="community-card-title">{{ item.title }}</text>
						<view class="community-card-author">
							<image v-if="item.authorAvatar" class="community-avatar" :src="asset(item.authorAvatar)" mode="aspectFill" />
							<view v-else class="community-avatar community-avatar-empty"><ProtoIcon name="user" :size="22" /></view>
							<text class="community-author-name">{{ item.authorName }}</text>
							<view class="community-stat">
								<ProtoIcon name="heart" :size="24" />
								<text>{{ item.likeCount }}</text>
							</view>
						</view>
						<view class="community-card-foot">
							<view class="community-stat community-stat-muted">
								<ProtoIcon name="book" :size="22" />
								<text>{{ item.viewCount }}</text>
							</view>
							<view class="community-stat community-stat-muted">
								<ProtoIcon name="clock" :size="22" />
								<text>{{ formatTime(item.createdAt) }}</text>
							</view>
						</view>
					</view>
				</view>
			</view>

			<view class="community-column">
				<view v-for="item in rightColumn" :key="item.id" class="community-card" @tap="goDetail(item)">
					<view v-if="item.coverImage" class="community-card-cover">
						<image class="community-card-image" :src="asset(item.coverImage)" mode="widthFix" />
						<text v-if="item.imageCount > 1" class="community-card-image-count">{{ item.imageCount }} 图</text>
						<text v-if="item.isPinned || item.isFeatured" class="community-badge">{{ item.isPinned ? '置顶' : '精选' }}</text>
					</view>
					<view class="community-card-body">
						<text class="community-card-title">{{ item.title }}</text>
						<view class="community-card-author">
							<image v-if="item.authorAvatar" class="community-avatar" :src="asset(item.authorAvatar)" mode="aspectFill" />
							<view v-else class="community-avatar community-avatar-empty"><ProtoIcon name="user" :size="22" /></view>
							<text class="community-author-name">{{ item.authorName }}</text>
							<view class="community-stat">
								<ProtoIcon name="heart" :size="24" />
								<text>{{ item.likeCount }}</text>
							</view>
						</view>
						<view class="community-card-foot">
							<view class="community-stat community-stat-muted">
								<ProtoIcon name="book" :size="22" />
								<text>{{ item.viewCount }}</text>
							</view>
							<view class="community-stat community-stat-muted">
								<ProtoIcon name="clock" :size="22" />
								<text>{{ formatTime(item.createdAt) }}</text>
							</view>
						</view>
					</view>
				</view>
			</view>
		</view>

		<view v-if="posts.length" class="community-more">
			<text v-if="loadingMore">正在加载更多…</text>
			<text v-else-if="hasMore" @tap="loadMore">上拉加载更多</text>
			<text v-else>已经到底啦</text>
		</view>

		<view class="community-fab" @tap="goPublish">
			<ProtoIcon name="document" :size="40" tone="white" />
			<text class="community-fab-label">发布</text>
		</view>

		<ProtoBottomNav active="community" variant="root" />
	</view>
</template>

<script>
	import ProtoBottomNav from '@/components/ProtoBottomNav.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import ProtoEmptyState from '@/components/ProtoEmptyState.vue'
	import { fetchCommunityPosts, fetchCommunityTopics, getApiAssetUrl } from '@/common/api.js'
	import { goPage, showToast } from '@/common/prototype.js'
	import { runPullRefresh } from '@/common/pull-refresh.js'

	const PAGE_SIZE = 10

	export default {
		components: { ProtoBottomNav, ProtoIcon, ProtoEmptyState },
		data() {
			return {
				statusBarHeightRpx: 0,
				sortOptions: [
					{ key: 'default', label: '综合排序' },
					{ key: 'latest', label: '时间' },
					{ key: 'views', label: '阅读量' }
				],
				topics: [],
				posts: [],
				activeTopicId: '',
				activeKeyword: '',
				keywordInput: '',
				sort: 'default',
				page: 1,
				hasMore: true,
				loading: true,
				loadingMore: false,
				loadError: '',
				firstShownAt: 0
			}
		},
		computed: {
			// 双列瀑布流按奇偶分列：图片比例天然不同，两列高度自然错落，无需测量。
			leftColumn() {
				return this.posts.filter((item, index) => index % 2 === 0)
			},
			rightColumn() {
				return this.posts.filter((item, index) => index % 2 === 1)
			}
		},
		onLoad() {
			this.applyStatusBar()
			// 发布成功后回到列表要立刻看到自己的新帖，不能等 30 秒的静默刷新阈值。
			this.onPublished = () => {
				this.firstShownAt = Date.now()
				this.loadFirstPage()
			}
			uni.$on('community:published', this.onPublished)
			this.loadTopics()
			this.loadFirstPage()
		},
		onUnload() {
			if (this.onPublished) uni.$off('community:published', this.onPublished)
		},
		onShow() {
			// tab 页切回来时静默刷新第一页：社区内容更新快，但不要打断当前浏览位置。
			if (!this.firstShownAt) {
				this.firstShownAt = Date.now()
				return
			}
			if (Date.now() - this.firstShownAt < 30000) return
			this.firstShownAt = Date.now()
			this.refreshSilently()
		},
		onPullDownRefresh() {
			return runPullRefresh(this, () => Promise.all([this.loadTopics(), this.loadFirstPage()]))
		},
		onReachBottom() {
			this.loadMore()
		},
		methods: {
			applyStatusBar() {
				try {
					const info = uni.getSystemInfoSync()
					const rpx = Math.round((Number(info.statusBarHeight) || 0) * 750 / (Number(info.windowWidth) || 375))
					this.statusBarHeightRpx = rpx > 0 ? rpx + 12 : 24
				} catch (error) {
					this.statusBarHeightRpx = 24
				}
			},
			asset(url) {
				return getApiAssetUrl(url)
			},
			formatTime(value) {
				if (!value) return ''
				// 后端返回 ISO 时间，iOS 对带 '-' 的字符串解析不稳，统一换成 '/' 再解析。
				const time = new Date(String(value).replace(/-/g, '/').replace('T', ' ')).getTime()
				if (!time || Number.isNaN(time)) return ''
				const diff = Date.now() - time
				if (diff < 0) return '刚刚'
				const minute = 60 * 1000
				const hour = 60 * minute
				const day = 24 * hour
				if (diff < minute) return '刚刚'
				if (diff < hour) return `${Math.floor(diff / minute)}分钟前`
				if (diff < day) return `${Math.floor(diff / hour)}小时前`
				if (diff < 30 * day) return `${Math.floor(diff / day)}天前`
				if (diff < 365 * day) return `${Math.floor(diff / (30 * day))}月前`
				return `${Math.floor(diff / (365 * day))}年前`
			},
			async loadTopics() {
				try {
					this.topics = await fetchCommunityTopics()
				} catch (error) {
					// 话题失败不影响主列表，用户仍能看全部内容。
					this.topics = []
				}
			},
			buildQuery(page) {
				return {
					topicId: this.activeTopicId,
					sort: this.sort,
					keyword: this.activeKeyword,
					page,
					pageSize: PAGE_SIZE
				}
			},
			async loadFirstPage() {
				this.loading = true
				this.loadError = ''
				try {
					const data = await fetchCommunityPosts(this.buildQuery(1))
					this.posts = Array.isArray(data?.items) ? data.items : []
					this.page = 1
					this.hasMore = Boolean(data?.hasMore)
				} catch (error) {
					this.posts = []
					this.hasMore = false
					this.loadError = error?.message || '社区内容加载失败'
				} finally {
					this.loading = false
				}
			},
			async refreshSilently() {
				try {
					const data = await fetchCommunityPosts(this.buildQuery(1))
					this.posts = Array.isArray(data?.items) ? data.items : []
					this.page = 1
					this.hasMore = Boolean(data?.hasMore)
					this.loadError = ''
				} catch (error) {
					// 静默刷新失败保持现状，不弹提示。
				}
			},
			async loadMore() {
				if (this.loadingMore || !this.hasMore || this.loading) return
				this.loadingMore = true
				try {
					const next = this.page + 1
					const data = await fetchCommunityPosts(this.buildQuery(next))
					const items = Array.isArray(data?.items) ? data.items : []
					// 后端做了置顶排序，分页时可能出现重复 id，这里按 id 去重。
					const known = new Set(this.posts.map((item) => item.id))
					this.posts = this.posts.concat(items.filter((item) => !known.has(item.id)))
					this.page = next
					this.hasMore = Boolean(data?.hasMore)
				} catch (error) {
					showToast(error?.message || '加载更多失败')
				} finally {
					this.loadingMore = false
				}
			},
			reload() {
				this.loadFirstPage()
			},
			applySearch() {
				const keyword = String(this.keywordInput || '').trim()
				if (keyword === this.activeKeyword && this.page === 1) return
				this.activeKeyword = keyword
				this.loadFirstPage()
			},
			clearSearch() {
				this.keywordInput = ''
				if (!this.activeKeyword) return
				this.activeKeyword = ''
				this.loadFirstPage()
			},
			selectTopic(id) {
				if (this.activeTopicId === id) return
				this.activeTopicId = id
				this.loadFirstPage()
			},
			changeSort(sort) {
				if (this.sort === sort) return
				this.sort = sort
				this.loadFirstPage()
			},
			goDetail(item) {
				goPage(`/pages/community/detail?id=${item.id}`)
			},
			goPublish() {
				goPage('/pages/community/publish')
			}
		}
	}
</script>

<style lang="scss" scoped>
	.community-page {
		min-height: 100vh;
		padding-bottom: 200rpx;
		padding-bottom: calc(200rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(200rpx + env(safe-area-inset-bottom));
		background: var(--proto-page);
	}

	.community-hero {
		padding: 12rpx 24rpx 4rpx;
		background: #ffffff;
		border-radius: 0 0 26rpx 26rpx;
		box-shadow: 0 6rpx 22rpx rgba(32, 37, 43, 0.04);
	}

	.community-hero-row {
		display: flex;
		align-items: center;
		gap: 16rpx;
		height: 88rpx;
	}

	.community-hero-title {
		flex: 0 0 auto;
		color: var(--proto-text);
		font-size: 36rpx;
		font-weight: 800;
		letter-spacing: 1rpx;
	}

	.community-search {
		display: flex;
		flex: 1;
		align-items: center;
		gap: 10rpx;
		min-width: 0;
		height: 68rpx;
		padding: 0 22rpx;
		background: #f2f6f7;
		border-radius: 999rpx;
	}

	.community-search-input {
		flex: 1;
		min-width: 0;
		height: 68rpx;
		color: var(--proto-text);
		font-size: 26rpx;
		line-height: 68rpx;
	}

	.community-search-placeholder {
		color: #a2adb2;
		font-size: 25rpx;
	}

	.community-search-clear {
		display: flex;
		align-items: center;
		justify-content: center;
		width: 40rpx;
		height: 40rpx;
		color: #9aa6ab;
	}

	.community-hero-action {
		display: flex;
		flex: 0 0 auto;
		align-items: center;
		justify-content: center;
		width: 60rpx;
		height: 60rpx;
		color: var(--proto-primary-dark);
	}

	.community-sort {
		display: flex;
		align-items: center;
		gap: 40rpx;
		height: 74rpx;
		color: #8b969f;
		font-size: 26rpx;
	}

	.community-sort-item {
		position: relative;
		line-height: 74rpx;
	}

	.community-sort-item.active {
		color: var(--proto-primary-dark);
		font-size: 27rpx;
		font-weight: 700;
	}

	.community-sort-item.active::after {
		position: absolute;
		left: 50%;
		bottom: 8rpx;
		width: 34rpx;
		height: 5rpx;
		margin-left: -17rpx;
		background: var(--proto-primary);
		border-radius: 999rpx;
		content: '';
	}

	.community-topics {
		padding: 4rpx 0 18rpx;
		white-space: nowrap;
	}

	.community-topic-chip {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		height: 56rpx;
		margin-right: 14rpx;
		padding: 0 26rpx;
		color: var(--proto-muted);
		background: #f2f6f7;
		border-radius: 999rpx;
		font-size: 24rpx;
	}

	.community-topic-chip.active {
		color: #ffffff;
		background: var(--proto-primary-dark);
		font-weight: 600;
	}

	.community-search-tip {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin: 18rpx 24rpx 0;
		padding: 18rpx 24rpx;
		color: var(--proto-muted);
		background: var(--proto-surface-tint);
		border-radius: 16rpx;
		font-size: 24rpx;
	}

	.community-search-tip-clear {
		color: var(--proto-primary-dark);
		font-weight: 600;
	}

	.community-hint {
		padding: 120rpx 40rpx;
		color: var(--proto-muted);
		font-size: 25rpx;
		text-align: center;
	}

	.community-hint-error {
		color: #c05252;
	}

	.community-empty {
		display: flex;
		flex-direction: column;
		align-items: center;
		padding: 60rpx 0;
	}

	.community-empty-button {
		height: 72rpx;
		margin-top: 10rpx;
		padding: 0 48rpx;
		color: #ffffff;
		background: var(--proto-primary-dark);
		border-radius: 999rpx;
		font-size: 26rpx;
		line-height: 72rpx;
	}

	.community-waterfall {
		display: flex;
		align-items: flex-start;
		gap: 18rpx;
		padding: 20rpx 24rpx 0;
	}

	.community-column {
		display: flex;
		flex: 1;
		flex-direction: column;
		gap: 18rpx;
		min-width: 0;
	}

	.community-card {
		overflow: hidden;
		background: #ffffff;
		border-radius: 20rpx;
		box-shadow: 0 6rpx 20rpx rgba(32, 37, 43, 0.05);
	}

	.community-card-cover {
		position: relative;
		width: 100%;
		overflow: hidden;
		background: #eef3f5;
	}

	.community-card-image {
		display: block;
		width: 100%;
	}

	.community-card-image-count {
		position: absolute;
		right: 10rpx;
		bottom: 10rpx;
		padding: 2rpx 12rpx;
		color: #ffffff;
		background: rgba(0, 0, 0, 0.45);
		border-radius: 6rpx;
		font-size: 19rpx;
	}

	.community-badge {
		position: absolute;
		top: 10rpx;
		left: 10rpx;
		padding: 3rpx 12rpx;
		color: #ffffff;
		background: var(--proto-primary-deep);
		border-radius: 6rpx;
		font-size: 19rpx;
	}

	.community-card-body {
		padding: 18rpx 18rpx 20rpx;
	}

	.community-card-title {
		color: var(--proto-text);
		font-size: 27rpx;
		font-weight: 700;
		line-height: 1.45;
		overflow: hidden;
		display: -webkit-box;
		-webkit-line-clamp: 2;
		-webkit-box-orient: vertical;
		word-break: break-all;
	}

	.community-card-author {
		display: flex;
		align-items: center;
		gap: 8rpx;
		margin-top: 14rpx;
	}

	.community-avatar {
		width: 36rpx;
		height: 36rpx;
		border-radius: 50%;
		background: #eef3f5;
	}

	.community-avatar-empty {
		display: flex;
		align-items: center;
		justify-content: center;
		color: #9aa6ab;
	}

	.community-author-name {
		flex: 1;
		min-width: 0;
		overflow: hidden;
		color: var(--proto-muted);
		font-size: 21rpx;
		white-space: nowrap;
		text-overflow: ellipsis;
	}

	.community-stat {
		display: flex;
		flex: 0 0 auto;
		align-items: center;
		gap: 5rpx;
		color: var(--proto-muted);
		font-size: 20rpx;
	}

	.community-stat-muted {
		color: #a2adb2;
	}

	.community-card-foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 12rpx;
	}

	.community-more {
		padding: 26rpx 0 10rpx;
		color: #a8b3b8;
		font-size: 23rpx;
		text-align: center;
	}

	.community-fab {
		position: fixed;
		right: 30rpx;
		bottom: 180rpx;
		bottom: calc(180rpx + constant(safe-area-inset-bottom));
		bottom: calc(180rpx + env(safe-area-inset-bottom));
		z-index: 40;
		display: flex;
		flex-direction: column;
		align-items: center;
		justify-content: center;
		gap: 2rpx;
		width: 112rpx;
		height: 112rpx;
		background: linear-gradient(160deg, var(--proto-primary) 0%, var(--proto-primary-dark) 100%);
		border-radius: 50%;
		box-shadow: 0 12rpx 28rpx rgba(0, 106, 106, 0.32);
	}

	.community-fab-label {
		color: #ffffff;
		font-size: 20rpx;
		font-weight: 600;
		line-height: 1.1;
	}
</style>
