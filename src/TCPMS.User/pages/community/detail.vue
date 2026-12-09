<template>
	<view class="proto-page community-detail-page">
		<ProtoHeader title="帖子详情" theme="green" back />

		<view v-if="loading" class="community-detail-hint">正在加载…</view>
		<view v-else-if="loadError" class="community-detail-hint community-detail-error" @tap="loadPost">{{ loadError }}，点击重试</view>

		<block v-else-if="post">
			<view v-if="post.status !== 'Published'" class="community-status-tip" :class="`status-${post.status}`">
				<text>{{ statusTip }}</text>
			</view>

			<view class="community-article">
				<view class="community-article-head">
					<image v-if="post.authorAvatar" class="community-article-avatar" :src="asset(post.authorAvatar)" mode="aspectFill" />
					<view v-else class="community-article-avatar community-article-avatar-empty"><ProtoIcon name="group" :size="30" /></view>
					<view class="community-article-author">
						<text class="community-article-name">{{ post.authorName }}</text>
						<text class="community-article-time">{{ formatTime(post.createdAt) }} · {{ post.viewCount }} 次浏览</text>
					</view>
					<text v-if="post.topicName" class="community-article-topic">#{{ post.topicName }}</text>
				</view>

				<text class="community-article-title">{{ post.title }}</text>
				<text class="community-article-content">{{ post.content }}</text>

				<view v-if="post.images && post.images.length" class="community-article-images" :class="`count-${Math.min(post.images.length, 3)}`">
					<image
						v-for="(image, index) in post.images"
						:key="`${image}-${index}`"
						class="community-article-image"
						:src="asset(image)"
						mode="aspectFill"
						@tap="previewImage(index)"
					/>
				</view>

				<view class="community-article-foot">
					<text>{{ formatTime(post.createdAt) }}</text>
					<text v-if="post.isAuthor" class="community-article-delete" @tap="removePost">删除帖子</text>
				</view>
			</view>

			<view class="community-comments">
				<view class="community-comments-head">
					<text class="community-comments-title">评论</text>
					<text class="community-comments-count">{{ post.commentCount || 0 }}</text>
				</view>

				<view v-if="commentsLoading" class="community-comments-hint">正在加载评论…</view>
				<view v-else-if="!comments.length" class="community-comments-hint">还没有评论，来说两句</view>
				<view v-else class="community-comment-list">
					<view v-for="item in comments" :key="item.id" class="community-comment">
						<image v-if="item.authorAvatar" class="community-comment-avatar" :src="asset(item.authorAvatar)" mode="aspectFill" />
						<view v-else class="community-comment-avatar community-article-avatar-empty"><ProtoIcon name="group" :size="24" /></view>
						<view class="community-comment-body">
							<view class="community-comment-head">
								<text class="community-comment-name">{{ item.authorName }}</text>
								<text class="community-comment-time">{{ formatTime(item.createdAt) }}</text>
							</view>
							<text class="community-comment-text">{{ item.content }}</text>
						</view>
					</view>
				</view>
			</view>

			<view class="community-detail-space"></view>

			<view class="community-action-bar">
				<view class="community-like" :class="{ active: post.liked }" @tap="toggleLike">
					<ProtoIcon :name="post.liked ? 'heart-filled' : 'heart'" :size="42" />
					<text>{{ post.likeCount || 0 }}</text>
				</view>
				<view class="community-comment-input">
					<input
						v-model="commentText"
						class="community-comment-field"
						type="text"
						:maxlength="200"
						confirm-type="send"
						placeholder="说点什么…"
						placeholder-class="community-comment-placeholder"
						@confirm="submitComment"
					/>
				</view>
				<button class="community-comment-send" :class="{ disabled: !commentText.trim() || submitting }" hover-class="none" @tap="submitComment">
					{{ submitting ? '发送中' : '发送' }}
				</button>
			</view>
		</block>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import {
		createCommunityComment,
		fetchCommunityComments,
		fetchCommunityPost,
		getApiAssetUrl,
		removeCommunityPost,
		toggleCommunityLike
	} from '@/common/api.js'
	import { goPage, showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				postId: '',
				post: null,
				comments: [],
				loading: true,
				commentsLoading: true,
				loadError: '',
				commentText: '',
				submitting: false
			}
		},
		computed: {
			statusTip() {
				if (!this.post) return ''
				if (this.post.status === 'Pending') {
					return `帖子正在审核中${this.post.moderationNote ? `：${this.post.moderationNote}` : '，通过后其他租客才能看到'}`
				}
				if (this.post.status === 'Rejected') {
					return `审核未通过：${this.post.moderationNote || '内容不符合社区规范'}`
				}
				if (this.post.status === 'Removed') {
					return '该帖子已下架，仅你自己可见'
				}
				return ''
			}
		},
		onLoad(options = {}) {
			this.postId = String(options.id || '')
			this.loadPost()
		},
		onPullDownRefresh() {
			this.loadPost().finally(() => uni.stopPullDownRefresh())
		},
		methods: {
			asset(url) {
				return getApiAssetUrl(url)
			},
			formatTime(value) {
				if (!value) return ''
				const date = new Date(value)
				if (Number.isNaN(date.getTime())) return ''
				const now = new Date()
				const sameDay = date.getFullYear() === now.getFullYear() &&
					date.getMonth() === now.getMonth() &&
					date.getDate() === now.getDate()
				const pad = (num) => String(num).padStart(2, '0')
				if (sameDay) return `今天 ${pad(date.getHours())}:${pad(date.getMinutes())}`
				return `${date.getMonth() + 1}月${date.getDate()}日 ${pad(date.getHours())}:${pad(date.getMinutes())}`
			},
			previewImage(index) {
				const urls = (this.post?.images || []).map((item) => this.asset(item))
				if (!urls.length) return
				uni.previewImage({ urls, current: urls[index] })
			},
			async loadPost() {
				if (!this.postId) {
					this.loading = false
					this.loadError = '缺少帖子参数'
					return
				}
				this.loading = true
				this.loadError = ''
				try {
					this.post = await fetchCommunityPost(this.postId)
					this.loadComments()
				} catch (error) {
					this.post = null
					this.loadError = error?.message || '帖子加载失败'
				} finally {
					this.loading = false
				}
			},
			async loadComments() {
				this.commentsLoading = true
				try {
					const data = await fetchCommunityComments(this.postId, { page: 1, pageSize: 30 })
					this.comments = Array.isArray(data?.items) ? data.items : []
				} catch (error) {
					this.comments = []
				} finally {
					this.commentsLoading = false
				}
			},
			async toggleLike() {
				if (!this.post) return
				// 先本地翻转，请求失败再回滚，点赞这种高频操作用乐观更新体验更好。
				const previous = { liked: this.post.liked, likeCount: this.post.likeCount }
				this.post.liked = !this.post.liked
				this.post.likeCount = Math.max(0, (this.post.likeCount || 0) + (this.post.liked ? 1 : -1))
				try {
					const result = await toggleCommunityLike(this.postId)
					this.post.liked = Boolean(result?.liked)
					this.post.likeCount = Number(result?.likeCount || 0)
				} catch (error) {
					this.post.liked = previous.liked
					this.post.likeCount = previous.likeCount
					showToast(error?.message || '操作失败，请稍后重试')
				}
			},
			async submitComment() {
				const content = this.commentText.trim()
				if (!content || this.submitting) return
				this.submitting = true
				try {
					const result = await createCommunityComment(this.postId, { content })
					this.comments = [result, ...this.comments]
					this.post.commentCount = Number(result?.commentCount || (this.post.commentCount || 0) + 1)
					this.commentText = ''
					showToast('评论已发布')
				} catch (error) {
					showToast(error?.message || '评论失败')
				} finally {
					this.submitting = false
				}
			},
			removePost() {
				uni.showModal({
					title: '删除帖子',
					content: '删除后不可恢复，确定删除吗？',
					success: async (res) => {
						if (!res.confirm) return
						try {
							await removeCommunityPost(this.postId)
							showToast('帖子已删除')
							setTimeout(() => uni.navigateBack({ delta: 1 }), 500)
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
	.community-detail-page {
		min-height: 100vh;
		padding-bottom: 160rpx;
		padding-bottom: calc(160rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(160rpx + env(safe-area-inset-bottom));
		background: #f4f7f8;
	}

	.community-detail-page .proto-header {
		background: #2aa9a9 !important;
		border-bottom-color: rgba(255, 255, 255, 0.18);
	}

	.community-detail-hint {
		padding: 140rpx 40rpx;
		color: #8b969f;
		font-size: 25rpx;
		text-align: center;
	}

	.community-detail-error {
		color: #c05252;
	}

	.community-status-tip {
		margin: 18rpx 24rpx 0;
		padding: 18rpx 22rpx;
		color: #a8651a;
		background: #fdf4e8;
		border-radius: 14rpx;
		font-size: 23rpx;
		line-height: 1.5;
	}

	.community-status-tip.status-Rejected {
		color: #b84848;
		background: #fdeeee;
	}

	.community-status-tip.status-Removed {
		color: #6f8085;
		background: #eff2f3;
	}

	.community-article {
		margin: 18rpx 24rpx 0;
		padding: 26rpx 24rpx 20rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.community-article-head {
		display: flex;
		align-items: center;
		gap: 14rpx;
	}

	.community-article-avatar {
		width: 72rpx;
		height: 72rpx;
		border-radius: 50%;
		background: #eef3f5;
	}

	.community-article-avatar-empty {
		display: flex;
		align-items: center;
		justify-content: center;
	}

	.community-article-author {
		display: flex;
		flex: 1;
		flex-direction: column;
		min-width: 0;
	}

	.community-article-name {
		color: #151f28;
		font-size: 26rpx;
		font-weight: 600;
	}

	.community-article-time {
		margin-top: 4rpx;
		color: #a8b3b8;
		font-size: 21rpx;
	}

	.community-article-topic {
		flex: 0 0 auto;
		padding: 4rpx 14rpx;
		color: #006a6a;
		background: #e9f5f5;
		border-radius: 8rpx;
		font-size: 21rpx;
	}

	.community-article-title {
		display: block;
		margin-top: 22rpx;
		color: #151f28;
		font-size: 34rpx;
		font-weight: 700;
		line-height: 1.45;
	}

	.community-article-content {
		display: block;
		margin-top: 14rpx;
		color: #3f4a51;
		font-size: 27rpx;
		line-height: 1.75;
		white-space: pre-wrap;
	}

	.community-article-images {
		display: flex;
		flex-wrap: wrap;
		gap: 10rpx;
		margin-top: 20rpx;
	}

	.community-article-image {
		width: 210rpx;
		height: 210rpx;
		border-radius: 12rpx;
		background: #eef3f5;
	}

	.community-article-images.count-1 .community-article-image {
		width: 460rpx;
		height: 340rpx;
	}

	.community-article-images.count-2 .community-article-image {
		width: 320rpx;
		height: 240rpx;
	}

	.community-article-foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		margin-top: 24rpx;
		padding-top: 18rpx;
		color: #a8b3b8;
		border-top: 1rpx solid #f0f3f4;
		font-size: 21rpx;
	}

	.community-article-delete {
		color: #c05252;
	}

	.community-comments {
		margin: 18rpx 24rpx 0;
		padding: 24rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.community-comments-head {
		display: flex;
		align-items: baseline;
		gap: 10rpx;
	}

	.community-comments-title {
		color: #151f28;
		font-size: 28rpx;
		font-weight: 700;
	}

	.community-comments-count {
		color: #a8b3b8;
		font-size: 22rpx;
	}

	.community-comments-hint {
		padding: 40rpx 0;
		color: #a8b3b8;
		font-size: 23rpx;
		text-align: center;
	}

	.community-comment-list {
		display: flex;
		flex-direction: column;
		gap: 24rpx;
		margin-top: 22rpx;
	}

	.community-comment {
		display: flex;
		gap: 12rpx;
	}

	.community-comment-avatar {
		flex: 0 0 56rpx;
		width: 56rpx;
		height: 56rpx;
		border-radius: 50%;
		background: #eef3f5;
	}

	.community-comment-body {
		flex: 1;
		min-width: 0;
	}

	.community-comment-head {
		display: flex;
		align-items: baseline;
		justify-content: space-between;
	}

	.community-comment-name {
		color: #3f4a51;
		font-size: 23rpx;
		font-weight: 600;
	}

	.community-comment-time {
		color: #b7c0c4;
		font-size: 20rpx;
	}

	.community-comment-text {
		display: block;
		margin-top: 6rpx;
		color: #4a565d;
		font-size: 25rpx;
		line-height: 1.6;
	}

	.community-detail-space {
		height: 40rpx;
	}

	.community-action-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 50;
		display: flex;
		align-items: center;
		gap: 16rpx;
		padding: 16rpx 24rpx;
		padding-bottom: 16rpx;
		padding-bottom: calc(16rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(16rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		border-top: 1rpx solid #eef2f3;
	}

	.community-like {
		display: flex;
		flex: 0 0 auto;
		align-items: center;
		gap: 6rpx;
		color: #8b969f;
		font-size: 22rpx;
	}

	.community-like.active {
		color: #e05252;
	}

	.community-comment-input {
		flex: 1;
		min-width: 0;
		height: 72rpx;
		padding: 0 24rpx;
		background: #f3f6f7;
		border-radius: 999rpx;
	}

	.community-comment-field {
		width: 100%;
		height: 72rpx;
		color: #3f4a51;
		font-size: 25rpx;
	}

	.community-comment-placeholder {
		color: #b7c0c4;
	}

	.community-comment-send {
		flex: 0 0 auto;
		height: 72rpx;
		padding: 0 32rpx;
		color: #ffffff;
		background: #006a6a;
		border-radius: 999rpx;
		font-size: 25rpx;
		line-height: 72rpx;
	}

	.community-comment-send.disabled {
		opacity: 0.5;
	}
</style>
