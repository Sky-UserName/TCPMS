// 商城购物车：保存在本机（uni storage），下单时把 skuId + 数量交给服务端重新算价。
// 不落服务端是为了少一张表、少一次同步；换设备购物车不跟随，属于可接受的取舍。

const CART_KEY = 'tcpms.mallCart'
const MAX_QUANTITY = 99

const readRaw = () => {
	try {
		const value = uni.getStorageSync(CART_KEY)
		return Array.isArray(value) ? value : []
	} catch (error) {
		return []
	}
}

const normalize = (item) => ({
	skuId: String(item.skuId || ''),
	productId: String(item.productId || ''),
	productName: String(item.productName || ''),
	skuName: String(item.skuName || ''),
	price: Number(item.price) || 0,
	originalPrice: item.originalPrice == null ? null : Number(item.originalPrice),
	coverImage: String(item.coverImage || ''),
	stock: Math.max(0, Number(item.stock) || 0),
	quantity: Math.min(MAX_QUANTITY, Math.max(1, Number(item.quantity) || 1)),
	checked: item.checked !== false
})

export const getCart = () => readRaw()
	.map(normalize)
	.filter((item) => item.skuId)

export const saveCart = (list) => {
	const next = (Array.isArray(list) ? list : []).map(normalize).filter((item) => item.skuId)
	try {
		uni.setStorageSync(CART_KEY, next)
	} catch (error) {
		// 存储写失败不影响当前会话，页面里仍持有内存态。
	}
	return next
}

export const getCartCount = () => getCart().reduce((total, item) => total + item.quantity, 0)

export const addToCart = (sku, quantity = 1) => {
	if (!sku?.skuId) return getCart()
	const list = getCart()
	const existing = list.find((item) => item.skuId === sku.skuId)
	if (existing) {
		const limit = Math.min(MAX_QUANTITY, existing.stock || MAX_QUANTITY)
		existing.quantity = Math.min(limit, existing.quantity + Math.max(1, quantity))
		existing.checked = true
		return saveCart(list)
	}
	list.unshift(normalize({ ...sku, quantity, checked: true }))
	return saveCart(list)
}

export const updateCartQuantity = (skuId, quantity) => {
	const list = getCart()
	const target = list.find((item) => item.skuId === skuId)
	if (!target) return list
	const limit = Math.min(MAX_QUANTITY, target.stock || MAX_QUANTITY)
	target.quantity = Math.min(limit, Math.max(1, Number(quantity) || 1))
	return saveCart(list)
}

export const toggleCartChecked = (skuId, checked) => {
	const list = getCart()
	const target = list.find((item) => item.skuId === skuId)
	if (!target) return list
	target.checked = checked !== false
	return saveCart(list)
}

export const toggleCartAll = (checked) => {
	const list = getCart()
	list.forEach((item) => {
		item.checked = checked !== false
	})
	return saveCart(list)
}

export const removeFromCart = (skuId) => saveCart(getCart().filter((item) => item.skuId !== skuId))

export const clearCart = () => saveCart([])

export const formatYuan = (value) => {
	const amount = Number(value)
	if (!Number.isFinite(amount)) return '0.00'
	return amount.toFixed(2)
}
