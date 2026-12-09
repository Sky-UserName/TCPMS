<template>
	<view class="proto-page community-publish-page">
		<ProtoHeader title="发布动态" theme="green" back />

		<view class="publish-card">
			<view class="publish-section">
				<text class="publish-label">选择话题</text>
				<view class="publish-topics">
					<view
						v-for="topic in topics"
						:key="topic.id"
						class="publish-topic"
						:class="{ active: topicId === topic.id }"
						@tap="selectTopic(topic.id)"
					>{{ topic.name }}</view>
					<text v-if="!topics.length" class="publish-topic-empty">暂无话题，可直接发布</text>
				</view>
			</view>

			<view class="publish-section">
				<text class="publish-label">标题</text>
				<input
					v-model="title"
					class="publish-title-input"
					type="text"
					:maxlength="30"
					placeholder="一句话说清你想分享什么"
					placeholder-class="publish-placeholder"
				/>
				<text class="publish-counter">{{ title.length }}/30</text>
			</view>

			<view class="publish-section">
				<text class="publish-label">正文</text>
				<textarea
					v-model="content"
					class="publish-textarea"
					:maxlength="500"
					placeholder="分享你的住宿体验、城市见闻或民宿好物…"
					placeholder-class="publish-placeholder"
					:auto-height="false"
					:show-confirm-bar="false"
					:adjust-position="true"
				/>
				<text class="publish-counter">{{ content.length }}/500</text>
			</view>

			<view class="publish-section">
				<text class="publish-label">图片（最多 9 张）</text>
				<view class="publish-images">
					<view v-for="(image, index) in images" :key="image" class="publish-image">
						<image :src="asset(image)" mode="aspectFill" @tap="previewImage(index)" />
						<view class="publish-image-remove" @tap.stop="removeImage(index)"><ProtoIcon name="close" :size="22" tone="white" /></view>
					</view>
					<view v-if="images.length < 9" class="publish-image-add" @tap="chooseImages">
						<ProtoIcon name="plus" :size="40" />
						<text>{{ uploading ? '上传中' : '添加' }}</text>
					</view>
				</view>
			</view>
		</view>

		<view class="publish-tip">发布即表示同意社区规范，请勿发布广告、辱骂或违法内容；违规内容会被下架。</view>

		<view class="publish-bar">
			<button class="publish-button" :class="{ disabled: !canSubmit }" hover-class="none" @tap="submit">
				{{ submitting ? '发布中…' : '发布' }}
			</button>
		</view>
	</view>
</template>

<script>
	import ProtoHeader from '@/components/ProtoHeader.vue'
	import ProtoIcon from '@/components/ProtoIcon.vue'
	import { fetchCommunityTopics, getApiAssetUrl, publishCommunityPost, uploadCommunityImage } from '@/common/api.js'
	import { showToast } from '@/common/prototype.js'

	export default {
		components: { ProtoHeader, ProtoIcon },
		data() {
			return {
				topics: [],
				topicId: '',
				title: '',
				content: '',
				images: [],
				uploading: false,
				submitting: false
			}
		},
		computed: {
			canSubmit() {
				return !this.submitting && !this.uploading &&
					this.title.trim().length >= 2 && this.content.trim().length >= 2
			}
		},
		onLoad() {
			this.loadTopics()
		},
		methods: {
			asset(url) {
				return getApiAssetUrl(url)
			},
			async loadTopics() {
				try {
					this.topics = await fetchCommunityTopics()
				} catch (error) {
					this.topics = []
				}
			},
			selectTopic(id) {
				// 再点一次取消选择，话题不是必填项。
				this.topicId = this.topicId === id ? '' : id
			},
			chooseImages() {
				if (this.uploading) return
				uni.chooseImage({
					count: 9 - this.images.length,
					sizeType: ['compressed'],
					sourceType: ['album', 'camera'],
					success: async (res) => {
						const files = res.tempFilePaths || []
						if (!files.length) return
						this.uploading = true
						try {
							for (const filePath of files) {
								if (this.images.length >= 9) break
								const result = await uploadCommunityImage(filePath)
								const url = result?.url || ''
								if (url && !this.images.includes(url)) this.images.push(url)
							}
						} catch (error) {
							showToast(error?.message || '图片上传失败')
						} finally {
							this.uploading = false
						}
					}
				})
			},
			removeImage(index) {
				this.images.splice(index, 1)
			},
			previewImage(index) {
				const urls = this.images.map((item) => this.asset(item))
				uni.previewImage({ urls, current: urls[index] })
			},
			async submit() {
				if (!this.canSubmit) {
					if (this.title.trim().length < 2) showToast('标题至少 2 个字')
					else if (this.content.trim().length < 2) showToast('正文至少 2 个字')
					return
				}
				this.submitting = true
				try {
					const result = await publishCommunityPost({
						title: this.title.trim(),
						content: this.content.trim(),
						topicId: this.topicId || null,
						images: this.images
					})
					uni.$emit('community:published')
					const pending = result?.status && result.status !== 'Published'
					uni.showModal({
						title: pending ? '已提交审核' : '发布成功',
						content: pending
							? '内容正在审核中，通过后其他租客就能看到。'
							: '你的动态已经发布，去社区看看吧。',
						showCancel: false,
						confirmText: '知道了',
						success: () => uni.navigateBack({ delta: 1 })
					})
				} catch (error) {
					showToast(error?.message || '发布失败，请稍后重试')
				} finally {
					this.submitting = false
				}
			}
		}
	}
</script>

<style lang="scss" scoped>
	.community-publish-page {
		min-height: 100vh;
		padding-bottom: 180rpx;
		padding-bottom: calc(180rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(180rpx + env(safe-area-inset-bottom));
		background: #f4f7f8;
	}

	.community-publish-page .proto-header {
		background: #2aa9a9 !important;
		border-bottom-color: rgba(255, 255, 255, 0.18);
	}

	.publish-card {
		margin: 20rpx 24rpx 0;
		padding: 26rpx 24rpx;
		background: #ffffff;
		border-radius: 20rpx;
	}

	.publish-section {
		position: relative;
		padding-bottom: 26rpx;
		margin-bottom: 26rpx;
		border-bottom: 1rpx solid #f0f3f4;
	}

	.publish-section:last-child {
		padding-bottom: 0;
		margin-bottom: 0;
		border-bottom: none;
	}

	.publish-label {
		display: block;
		margin-bottom: 16rpx;
		color: #151f28;
		font-size: 26rpx;
		font-weight: 600;
	}

	.publish-topics {
		display: flex;
		flex-wrap: wrap;
		gap: 14rpx;
	}

	.publish-topic {
		padding: 10rpx 26rpx;
		color: #6f8085;
		background: #f2f6f7;
		border-radius: 999rpx;
		font-size: 24rpx;
	}

	.publish-topic.active {
		color: #ffffff;
		background: #006a6a;
		font-weight: 600;
	}

	.publish-topic-empty {
		color: #a8b3b8;
		font-size: 23rpx;
	}

	.publish-title-input {
		width: 100%;
		height: 76rpx;
		color: #151f28;
		font-size: 30rpx;
		font-weight: 600;
	}

	.publish-textarea {
		width: 100%;
		height: 300rpx;
		color: #3f4a51;
		font-size: 27rpx;
		line-height: 1.7;
	}

	.publish-placeholder {
		color: #b7c0c4;
		font-weight: 400;
	}

	.publish-counter {
		position: absolute;
		right: 0;
		bottom: 30rpx;
		color: #b7c0c4;
		font-size: 21rpx;
	}

	.publish-section:last-child .publish-counter {
		display: none;
	}

	.publish-images {
		display: flex;
		flex-wrap: wrap;
		gap: 12rpx;
	}

	.publish-image {
		position: relative;
		width: 200rpx;
		height: 200rpx;
	}

	.publish-image image {
		width: 100%;
		height: 100%;
		border-radius: 12rpx;
		background: #eef3f5;
	}

	.publish-image-remove {
		position: absolute;
		top: -10rpx;
		right: -10rpx;
		display: flex;
		align-items: center;
		justify-content: center;
		width: 40rpx;
		height: 40rpx;
		background: rgba(0, 0, 0, 0.55);
		border-radius: 50%;
	}

	.publish-image-add {
		display: flex;
		flex-direction: column;
		align-items: center;
		justify-content: center;
		width: 200rpx;
		height: 200rpx;
		gap: 6rpx;
		color: #8b969f;
		background: #f5f8f9;
		border: 1rpx dashed #d5dee1;
		border-radius: 12rpx;
		font-size: 21rpx;
	}

	.publish-tip {
		padding: 22rpx 32rpx;
		color: #a8b3b8;
		font-size: 21rpx;
		line-height: 1.6;
	}

	.publish-bar {
		position: fixed;
		right: 0;
		bottom: 0;
		left: 0;
		z-index: 50;
		padding: 18rpx 28rpx;
		padding-bottom: 18rpx;
		padding-bottom: calc(18rpx + constant(safe-area-inset-bottom));
		padding-bottom: calc(18rpx + env(safe-area-inset-bottom));
		background: #ffffff;
		border-top: 1rpx solid #eef2f3;
	}

	.publish-button {
		height: 84rpx;
		color: #ffffff;
		background: #006a6a;
		border-radius: 999rpx;
		font-size: 28rpx;
		font-weight: 600;
		line-height: 84rpx;
	}

	.publish-button.disabled {
		opacity: 0.5;
	}
</style>
