<script>
	import { syncApiBaseSwitch } from './common/app-store.js'
	import { EFFECTIVE_API_BASE_URL } from './common/env.js'

	export default {
		onLaunch: function() {
			// 接口地址在本地后端与线上服务器之间切换过的话，先清掉旧后端的 token 与订单缓存，
			// 否则会出现「一进小程序就 401 跳登录」「订单列表里混着本地演示单」这类假故障。
			if (syncApiBaseSwitch(EFFECTIVE_API_BASE_URL)) {
				console.log('[tcpms] 接口地址已切换，已清理旧后端缓存：', EFFECTIVE_API_BASE_URL)
			}
			console.log('择居青旅 user app launch', EFFECTIVE_API_BASE_URL)
			uni.hideTabBar({ animation: false, fail: () => {} })
		},
		onShow: function() {
			console.log('择居青旅 user app show')
			uni.hideTabBar({ animation: false, fail: () => {} })
		},
		onHide: function() {
			console.log('择居青旅 user app hide')
		}
	}
</script>

<style lang="scss">
	@import "./common/prototype.scss";

	page {
		background: var(--proto-page);
		color: var(--proto-text);
		font-family: "PingFang SC", "Microsoft YaHei", Arial, sans-serif;
	}
</style>
