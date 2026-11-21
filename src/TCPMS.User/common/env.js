// 构建环境判断。
// 不同编译方式（HBuilderX / vite）对 import.meta.env 的注入不完全一致，
// 这里依次退让：PROD -> MODE -> NODE_ENV，全都认不出来时按开发环境处理，保证本地联调可用。
const buildEnv = import.meta.env || {}

const detectProductionBuild = () => {
	if (typeof buildEnv.PROD === 'boolean') return buildEnv.PROD
	if (typeof buildEnv.MODE === 'string') return buildEnv.MODE === 'production'
	if (typeof process !== 'undefined' && process.env && process.env.NODE_ENV) {
		return process.env.NODE_ENV === 'production'
	}
	return false
}

export const IS_DEV_BUILD = !detectProductionBuild()

// 接口地址覆盖：发行包用 .env.production 或 VITE_API_BASE_URL 指定线上域名。
export const API_BASE_URL_OVERRIDE = buildEnv.VITE_API_BASE_URL || ''

// 接口地址默认值：开发连本机后端，发行包连部署服务器（真机访问不到 localhost）。
// 仅当 VITE_API_BASE_URL 缺失时兜底，正常构建以 .env.development / .env.production 为准。
export const DEFAULT_API_BASE_URL = IS_DEV_BUILD
	? 'http://localhost:5180/api/v1'
	: 'https://zejuminsu.cn/api/v1'

// 实际生效的接口地址（含 .env 覆盖）。
export const EFFECTIVE_API_BASE_URL = API_BASE_URL_OVERRIDE || DEFAULT_API_BASE_URL

// 是否指向本机或局域网后端。
// 开发态的三项兜底能力（演示数据、模拟支付、固定账号登录）只在本地联调时才有意义；
// 一旦接口指到线上域名，它们必须自动关闭，否则会在生产库里造出假支付结果、假用户。
const LOCAL_API_PATTERN = /^https?:\/\/(localhost|127\.0\.0\.1|0\.0\.0\.0|\[::1\]|10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.)/i
export const IS_LOCAL_API = LOCAL_API_PATTERN.test(EFFECTIVE_API_BASE_URL)

const readFlag = (value, fallback) => {
	if (value === undefined || value === null || value === '') return fallback
	return String(value).toLowerCase() === 'true'
}

// 演示数据开关：本地联调默认允许 demo 兜底，连线上默认关闭。
export const ALLOW_DEMO_DATA = readFlag(buildEnv.VITE_ALLOW_DEMO, IS_DEV_BUILD && IS_LOCAL_API)

// 模拟支付开关：只在本机联调时把订单标记为已支付，连线上恒为关闭。
export const ALLOW_MOCK_PAY = readFlag(buildEnv.VITE_ALLOW_MOCK_PAY, IS_DEV_BUILD && IS_LOCAL_API)

// 开发态登录兜底：本机联调时用固定测试账号登录；
// 线上环境后端只接受微信 code，发 DevOpenId 会被 400 拒绝，所以连线上时必须关闭。
export const ALLOW_DEV_LOGIN = readFlag(buildEnv.VITE_ALLOW_DEV_LOGIN, IS_DEV_BUILD && IS_LOCAL_API)
