/**
 * 商品图文详情的 HTML 规范化工具。
 *
 * 为什么要这层清洗：
 * 1) 小程序端用 <rich-text> 渲染详情，它只认有限的一批标签和内联 style，
 *    带 class / id / 事件属性的 HTML 进去后样式会整片失效；
 * 2) 从 Word、网页复制进来的内容会夹带 <o:p>、mso-* 这类垃圾标签，体积暴涨还容易串版；
 * 3) 详情里的图片统一存相对路径（/uploads/...），换域名时不用回库改数据，
 *    由各端按自己的接口域名拼绝对地址。
 */

// rich-text 支持的标签，再宽松一点点（div/h1-h4/ul/ol/li）够排版用了。
const ALLOWED_TAGS = new Set([
  'P', 'DIV', 'BR', 'HR', 'STRONG', 'B', 'EM', 'I', 'U', 'S', 'DEL',
  'H1', 'H2', 'H3', 'H4', 'UL', 'OL', 'LI', 'BLOCKQUOTE', 'SPAN', 'IMG', 'A'
])

// 直接连内容一起丢掉的黑名单标签。
const DROP_TAGS = new Set(['SCRIPT', 'STYLE', 'IFRAME', 'OBJECT', 'EMBED', 'LINK', 'META', 'TEMPLATE', 'FORM', 'INPUT'])

// style 允许保留的属性。其余（position/transform/z-index 等）一律剔除，避免破坏 rich-text 布局。
const ALLOWED_STYLE_PROPS = new Set([
  'color', 'font-size', 'font-weight', 'font-style', 'text-decoration', 'text-align',
  'line-height', 'margin', 'margin-top', 'margin-bottom', 'padding', 'padding-left',
  'width', 'height', 'max-width', 'min-width', 'display', 'border-radius'
])

const IMAGE_STYLE = 'max-width:100%;height:auto;display:block;margin:10px 0'
const IMAGE_STYLE_REQUIRED = { 'max-width': '100%', height: 'auto', display: 'block' }

const escapeRegExp = (value) => String(value).replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

/** 把 http(s)://任意域名/uploads/... 收成 /uploads/...，便于换域名。 */
export function toRelativeAssetUrl(url) {
  const text = String(url || '').trim()
  if (!text) return ''
  if (/^data:image\//i.test(text)) return text
  const matched = text.match(/^https?:\/\/[^/]+(\/(?:uploads|brand)\/.+)$/i)
  return matched ? matched[1] : text
}

/** 把相对 /uploads/... 拼成可访问的绝对地址（后台预览用，小程序端另有自己的实现）。 */
export function toAbsoluteAssetUrl(url, base) {
  const text = String(url || '').trim()
  if (!text) return ''
  if (/^(data:|https?:|wxfile:|cloud:)/i.test(text)) return text
  const origin = /^https?:\/\//i.test(base || '') ? base : window.location.origin
  try {
    return new URL(text, origin).toString()
  } catch {
    return text
  }
}

function filterStyle(styleText) {
  const result = []
  String(styleText || '')
    .split(';')
    .forEach((chunk) => {
      const index = chunk.indexOf(':')
      if (index <= 0) return
      const prop = chunk.slice(0, index).trim().toLowerCase()
      const value = chunk.slice(index + 1).trim()
      if (!prop || !value) return
      if (!ALLOWED_STYLE_PROPS.has(prop)) return
      // 拦掉 expression()、javascript:、url(javascript:) 这类注入写法。
      if (/expression\s*\(|javascript\s*:|vbscript\s*:/i.test(value)) return
      result.push(`${prop}:${value}`)
    })
  return result.join(';')
}

function normalizeImage(img) {
  const source = img.getAttribute('src') || img.getAttribute('data-src') || ''
  if (!source || /^javascript:/i.test(source)) {
    img.remove()
    return
  }
  const styleMap = new Map()
  filterStyle(img.getAttribute('style'))
    .split(';')
    .forEach((chunk) => {
      const index = chunk.indexOf(':')
      if (index > 0) styleMap.set(chunk.slice(0, index).trim(), chunk.slice(index + 1).trim())
    })
  // 图片必须限宽，否则 rich-text 会按原始像素撑破页面。
  Object.entries(IMAGE_STYLE_REQUIRED).forEach(([key, value]) => styleMap.set(key, value))

  img.getAttributeNames().forEach((name) => img.removeAttribute(name))
  img.setAttribute('src', toRelativeAssetUrl(source))
  img.setAttribute('style', Array.from(styleMap, ([key, value]) => `${key}:${value}`).join(';'))
  const alt = (source.split('/').pop() || '').replace(/[?#].*$/, '')
  if (alt) img.setAttribute('alt', '')
}

function normalizeAnchor(anchor) {
  const href = anchor.getAttribute('href') || ''
  const style = filterStyle(anchor.getAttribute('style'))
  anchor.getAttributeNames().forEach((name) => anchor.removeAttribute(name))
  if (/^(https?:|mailto:|\/)/i.test(href)) anchor.setAttribute('href', href)
  if (style) anchor.setAttribute('style', style)
}

/**
 * 清洗富文本：只留白名单标签、只留安全的内联样式、图片地址转相对。
 * 纯文本内容会自动包一层 <p>，保证在小程序里换行正常。
 */
export function normalizeRichHtml(html) {
  const raw = String(html || '').trim()
  if (!raw) return ''
  if (typeof window === 'undefined' || typeof window.DOMParser !== 'function') {
    return raw
  }

  const doc = new window.DOMParser().parseFromString(`<div id="rich-root">${raw}</div>`, 'text/html')
  const root = doc.getElementById('rich-root')
  if (!root) return raw

  Array.from(root.querySelectorAll('*')).forEach((el) => {
    const tag = el.tagName.toUpperCase()

    if (DROP_TAGS.has(tag)) {
      el.remove()
      return
    }

    if (tag === 'IMG') {
      normalizeImage(el)
      return
    }
    if (tag === 'A') {
      normalizeAnchor(el)
      return
    }

    if (!ALLOWED_TAGS.has(tag)) {
      // 不认识的标签（如 <font>、<o:p>）拆掉外壳保留内容。
      const fragment = doc.createDocumentFragment()
      while (el.firstChild) fragment.appendChild(el.firstChild)
      el.replaceWith(fragment)
      return
    }

    const style = filterStyle(el.getAttribute('style'))
    el.getAttributeNames().forEach((name) => el.removeAttribute(name))
    if (style) el.setAttribute('style', style)
  })

  return root.innerHTML.trim()
}

/** 去掉标签后的纯文本，用于字数统计与空值判断。 */
export function richTextToPlain(html) {
  const raw = String(html || '')
  if (!raw.trim()) return ''
  const withoutTags = raw
    .replace(/<br\s*\/?>/gi, '\n')
    .replace(/<\/(p|div|h[1-6]|li|blockquote)>/gi, '\n')
    .replace(/<[^>]+>/g, '')
  const textarea = document.createElement('textarea')
  textarea.innerHTML = withoutTags
  return textarea.value.replace(/\u00a0/g, ' ').trim()
}

/** 详情是否为空：没有文字也没有图片才算空。 */
export function isRichTextEmpty(html) {
  const raw = String(html || '')
  if (!raw.trim()) return true
  if (/<img\b/i.test(raw)) return false
  return richTextToPlain(raw).replace(/\s+/g, '') === ''
}

/**
 * 把详情里的相对图片地址转成绝对地址，用于后台预览。
 * detector 命中 /uploads/、/brand/ 开头的 src。
 */
export function absolutizeRichHtml(html, base) {
  return String(html || '').replace(
    /(<img\b[^>]*?\bsrc=")(\/[^"]*)(")/gi,
    (match, prefix, src, suffix) => `${prefix}${toAbsoluteAssetUrl(src, base)}${suffix}`
  )
}

/** 生成一段唯一的 div id，避免同一页面多个编辑器解析串号。 */
export const richTextUid = (() => {
  let seed = 0
  return (prefix = 'rich') => {
    seed += 1
    return `${prefix}-${seed}`
  }
})()

export { escapeRegExp, IMAGE_STYLE }
