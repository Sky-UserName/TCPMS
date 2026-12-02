<template>
  <div class="rich-editor" :class="{ 'is-focus': focused, 'is-disabled': disabled }">
    <div class="rich-toolbar">
      <div class="tool-group">
        <button
          v-for="block in blockOptions"
          :key="block.tag"
          type="button"
          class="tool-btn tool-block"
          :class="{ active: activeBlock === block.tag }"
          :disabled="disabled"
          @mousedown.prevent
          @click="applyBlock(block.tag)"
        >{{ block.label }}</button>
      </div>

      <span class="tool-divider"></span>

      <div class="tool-group">
        <button type="button" class="tool-btn" :class="{ active: marks.bold }" :disabled="disabled" title="加粗" @mousedown.prevent @click="exec('bold')"><strong>B</strong></button>
        <button type="button" class="tool-btn" :class="{ active: marks.italic }" :disabled="disabled" title="斜体" @mousedown.prevent @click="exec('italic')"><em>I</em></button>
        <button type="button" class="tool-btn" :class="{ active: marks.underline }" :disabled="disabled" title="下划线" @mousedown.prevent @click="exec('underline')"><span style="text-decoration: underline">U</span></button>
        <button type="button" class="tool-btn" :class="{ active: marks.strike }" :disabled="disabled" title="删除线" @mousedown.prevent @click="exec('strikeThrough')"><span style="text-decoration: line-through">S</span></button>
      </div>

      <span class="tool-divider"></span>

      <div class="tool-group">
        <button
          v-for="size in sizeOptions"
          :key="size.value"
          type="button"
          class="tool-btn tool-block"
          :disabled="disabled"
          @mousedown.prevent
          @click="applyFontSize(size.value)"
        >{{ size.label }}</button>
      </div>

      <div class="tool-group">
        <button
          v-for="color in colorOptions"
          :key="color.value"
          type="button"
          class="tool-color"
          :class="{ 'is-default': !color.value }"
          :style="color.value ? { color: color.value } : null"
          :title="`文字颜色：${color.label}`"
          :disabled="disabled"
          @mousedown.prevent
          @click="applyColor(color.value)"
        >A</button>
      </div>

      <span class="tool-divider"></span>

      <div class="tool-group">
        <el-upload
          :show-file-list="false"
          :http-request="insertImage"
          accept="image/*"
          :disabled="disabled || uploading"
          class="tool-upload"
        >
          <button type="button" class="tool-btn tool-wide" :disabled="disabled || uploading" @mousedown="captureSelection">
            {{ uploading ? '上传中…' : '插入图片' }}
          </button>
        </el-upload>
        <button type="button" class="tool-btn tool-wide" :disabled="disabled" @mousedown.prevent @click="clearFormat">清除格式</button>
        <button type="button" class="tool-btn tool-wide" @mousedown.prevent @click="openPreview">预览</button>
      </div>

      <span class="tool-spacer"></span>
      <span class="tool-counter">{{ textLength }} 字{{ imageCount ? ` · ${imageCount} 图` : '' }}</span>
    </div>

    <div
      ref="editorRef"
      class="rich-body"
      :class="{ 'is-empty': isEmpty }"
      :style="{ minHeight: `${minHeight}px` }"
      contenteditable="true"
      :data-placeholder="placeholder"
      spellcheck="false"
      @input="handleInput"
      @focus="handleFocus"
      @blur="handleBlur"
      @paste.prevent="handlePaste"
      @drop.prevent="handleDrop"
      @keydown="handleKeydown"
    ></div>

    <div class="rich-tip">
      <span>支持粘贴纯文本、插入本地图片；图片会跟随商品保存，无需另外上传图床。</span>
    </div>

    <el-dialog v-model="preview.visible" title="详情预览（模拟小程序展示）" width="420px" append-to-body>
      <div class="preview-shell">
        <div class="preview-screen">
          <div v-if="preview.html" class="preview-content" v-html="preview.html"></div>
          <p v-else class="preview-empty">还没有填写详情内容</p>
        </div>
      </div>
      <template #footer>
        <el-button @click="preview.visible = false">关闭</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { uploadFile } from '../api'
import {
  IMAGE_STYLE,
  absolutizeRichHtml,
  isRichTextEmpty,
  normalizeRichHtml,
  richTextToPlain,
  toRelativeAssetUrl
} from '../utils/rich-text'

const props = defineProps({
  modelValue: { type: String, default: '' },
  placeholder: { type: String, default: '在这里填写商品图文详情，可插入图片' },
  minHeight: { type: Number, default: 220 },
  disabled: { type: Boolean, default: false }
})

const emit = defineEmits(['update:modelValue', 'change'])

const editorRef = ref()
const focused = ref(false)
const uploading = ref(false)
const marks = reactive({ bold: false, italic: false, underline: false, strike: false })
const activeBlock = ref('p')
const preview = reactive({ visible: false, html: '' })

const blockOptions = [
  { tag: 'p', label: '正文' },
  { tag: 'h3', label: '标题' },
  { tag: 'blockquote', label: '引用' }
]

const sizeOptions = [
  { value: 'small', label: '小字' },
  { value: 'normal', label: '标准' },
  { value: 'large', label: '大字' }
]

const colorOptions = [
  { value: '', label: '默认' },
  { value: '#006a6a', label: '品牌绿' },
  { value: '#c07a1e', label: '提醒橙' },
  { value: '#8b969f', label: '次要灰' }
]

const SIZE_MAP = { small: '13px', normal: '15px', large: '19px' }

const isEmpty = computed(() => isRichTextEmpty(props.modelValue))
const textLength = computed(() => richTextToPlain(props.modelValue).replace(/\s/g, '').length)
const imageCount = computed(() => (String(props.modelValue || '').match(/<img\b/gi) || []).length)

let savedRange = null
let internalUpdate = false

function syncValue() {
  const html = editorRef.value?.innerHTML || ''
  const normalized = isRichTextEmpty(html) ? '' : html
  internalUpdate = true
  emit('update:modelValue', normalized)
  emit('change', normalized)
  // 等 watch 跑完再放开，避免自己触发的外部回写覆盖光标。
  Promise.resolve().then(() => {
    internalUpdate = false
  })
}

function handleInput() {
  syncValue()
}

function handleFocus() {
  focused.value = true
}

function handleBlur() {
  focused.value = false
  // 失焦时把内容规范化一次，用户看到的效果与提交后一致。
  const normalized = normalizeRichHtml(editorRef.value?.innerHTML || '')
  if (normalized !== editorRef.value?.innerHTML) {
    editorRef.value.innerHTML = normalized
  }
  syncValue()
}

/** 记录选区，供上传图片等会打断焦点的操作恢复光标。 */
function captureSelection() {
  const selection = window.getSelection()
  if (!selection || !selection.rangeCount || !editorRef.value) return
  const range = selection.getRangeAt(0)
  if (editorRef.value.contains(range.commonAncestorContainer)) {
    savedRange = range.cloneRange()
  }
}

function restoreSelection() {
  if (!editorRef.value) return
  editorRef.value.focus()
  const selection = window.getSelection()
  if (!selection) return
  // 保存的选区可能因为失焦时的内容规范化而失效，这时退回到末尾插入，至少不会丢内容。
  if (!savedRange || !editorRef.value.contains(savedRange.commonAncestorContainer)) {
    const fallback = document.createRange()
    fallback.selectNodeContents(editorRef.value)
    fallback.collapse(false)
    savedRange = fallback
  }
  selection.removeAllRanges()
  selection.addRange(savedRange)
}

function exec(command, value) {
  if (props.disabled) return
  restoreSelection()
  // 不强制 styleWithCSS：让斜体/加粗等生成 <b>、<i> 这类原生标签，
  // 小程序 rich-text 对这些标签的支持比内联 style 更稳。
  document.execCommand(command, false, value)
  captureSelection()
  updateMarks()
  syncValue()
}

function currentBlockElement() {
  let node = window.getSelection()?.anchorNode
  while (node && node !== editorRef.value) {
    if (node.nodeType === 1 && /^(P|DIV|H[1-4]|LI|BLOCKQUOTE)$/.test(node.tagName)) return node
    node = node.parentNode
  }
  return null
}

function applyBlock(tag) {
  if (props.disabled) return
  restoreSelection()
  document.execCommand('formatBlock', false, `<${tag}>`)
  activeBlock.value = tag
  captureSelection()
  syncValue()
}

function applyInlineStyle(styleText) {
  const selection = window.getSelection()
  if (!selection || !selection.rangeCount) return
  const range = selection.getRangeAt(0)
  if (range.collapsed) return
  const span = document.createElement('span')
  span.setAttribute('style', styleText)
  try {
    range.surroundContents(span)
  } catch {
    span.appendChild(range.extractContents())
    range.insertNode(span)
  }
  selection.removeAllRanges()
  const next = document.createRange()
  next.selectNodeContents(span)
  selection.addRange(next)
  savedRange = next.cloneRange()
}

function applyFontSize(value) {
  if (props.disabled) return
  restoreSelection()
  const size = SIZE_MAP[value]
  const block = currentBlockElement()
  if (block && size) {
    block.style.fontSize = size
  } else if (size) {
    applyInlineStyle(`font-size:${size}`)
  } else {
    // 「标准」= 清掉自定义字号，回到页面默认。
    if (block) block.style.fontSize = ''
    document.execCommand('removeFormat')
  }
  syncValue()
}

function applyColor(color) {
  if (props.disabled) return
  restoreSelection()
  const selection = window.getSelection()
  if (!selection || selection.isCollapsed) {
    const block = currentBlockElement()
    if (block) block.style.color = color || ''
    syncValue()
    return
  }
  applyInlineStyle(`color:${color || (document.queryCommandValue('color') || '#4a565d')}`)
  syncValue()
}

function clearFormat() {
  if (props.disabled) return
  restoreSelection()
  document.execCommand('removeFormat')
  const block = currentBlockElement()
  if (block) {
    block.removeAttribute('style')
    block.style.fontSize = ''
    block.style.color = ''
  }
  updateMarks()
  syncValue()
}

function insertHtmlAtCursor(html) {
  restoreSelection()
  const ok = document.execCommand('insertHTML', false, html)
  if (!ok && editorRef.value) {
    editorRef.value.insertAdjacentHTML('beforeend', html)
  }
  captureSelection()
  syncValue()
}

async function insertImage(options) {
  const file = options?.file
  if (!file) return
  if (file.size > 10 * 1024 * 1024) {
    ElMessage.error('图片不能超过 10MB')
    return
  }
  uploading.value = true
  try {
    const result = await uploadFile('/admin/uploads/carousel', file)
    const url = toRelativeAssetUrl(result?.url || '')
    if (!url) throw new Error('上传未返回图片地址')
    insertHtmlAtCursor(`<img src="${url}" alt="" style="${IMAGE_STYLE}" />`)
    ElMessage.success('图片已插入，可继续输入文字')
  } catch (error) {
    ElMessage.error(error?.message || '图片上传失败')
  } finally {
    uploading.value = false
  }
}

function handlePaste(event) {
  // 只接收纯文本：从网页/Word 复制过来的标签、样式一律不要，避免污染 rich-text。
  const text = event.clipboardData?.getData('text/plain') || ''
  if (!text) {
    const hasImage = Array.from(event.clipboardData?.items || []).some((item) => item.type.startsWith('image/'))
    if (hasImage) ElMessage.warning('粘贴图片请改用「插入图片」上传')
    return
  }
  const html = text
    .split(/\r?\n/)
    .map((line) => (line.trim() ? `<p>${escapeHtml(line)}</p>` : '<p><br></p>'))
    .join('')
  document.execCommand('insertHTML', false, html)
  syncValue()
}

function handleDrop(event) {
  // 拖入文件不处理，避免把图片塞成 base64；提示用户走「插入图片」。
  const files = Array.from(event.dataTransfer?.files || [])
  if (files.length) {
    ElMessage.warning('请点击「插入图片」上传图片')
    return
  }
  const text = event.dataTransfer?.getData('text/plain') || ''
  if (text) {
    document.execCommand('insertHTML', false, text.split(/\r?\n/).map((line) => `<p>${escapeHtml(line)}</p>`).join(''))
    syncValue()
  }
}

function handleKeydown(event) {
  // Ctrl/Cmd + B/I/U 交给浏览器原生行为即可，这里只处理 Tab 缩进逃逸。
  if (event.key === 'Tab') {
    event.preventDefault()
    document.execCommand('insertText', false, '    ')
  }
}

function escapeHtml(text) {
  return String(text)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
}

function updateMarks() {
  try {
    marks.bold = document.queryCommandState('bold')
    marks.italic = document.queryCommandState('italic')
    marks.underline = document.queryCommandState('underline')
    marks.strike = document.queryCommandState('strikeThrough')
  } catch {
    // queryCommandState 在部分场景会抛错，忽略即可。
  }
  const block = currentBlockElement()
  if (block && /^(H[1-4]|BLOCKQUOTE|P)$/.test(block.tagName)) {
    activeBlock.value = block.tagName.toLowerCase()
  }
}

function handleSelectionChange() {
  const selection = window.getSelection()
  if (!selection || !selection.rangeCount || !editorRef.value) return
  const range = selection.getRangeAt(0)
  if (!editorRef.value.contains(range.commonAncestorContainer)) return
  savedRange = range.cloneRange()
  updateMarks()
}

function openPreview() {
  preview.html = absolutizeRichHtml(normalizeRichHtml(props.modelValue || editorRef.value?.innerHTML || ''))
  preview.visible = true
}

watch(
  () => props.modelValue,
  (next) => {
    if (!editorRef.value || internalUpdate) return
    const incoming = String(next || '')
    const current = editorRef.value.innerHTML
    if (incoming === current) return
    if (isRichTextEmpty(incoming) && isRichTextEmpty(current)) return
    // 正在输入时不要回写，否则光标会跳、中文输入法会被打断。
    if (document.activeElement === editorRef.value) return
    editorRef.value.innerHTML = incoming
    updateMarks()
  }
)

onMounted(() => {
  if (editorRef.value) editorRef.value.innerHTML = normalizeRichHtml(props.modelValue || '')
  document.addEventListener('selectionchange', handleSelectionChange)
})

onBeforeUnmount(() => {
  document.removeEventListener('selectionchange', handleSelectionChange)
})
</script>

<style scoped>
.rich-editor {
  width: 100%;
  border: 1px solid #dcdfe6;
  border-radius: 8px;
  background: #fff;
  transition: border-color .2s;
}
.rich-editor.is-focus { border-color: var(--el-color-primary, #2aa9a9); }
.rich-editor.is-disabled { background: #f5f7fa; opacity: .85; }

.rich-toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  padding: 6px 8px;
  border-bottom: 1px solid #ebeef5;
  background: #fafbfc;
  border-radius: 8px 8px 0 0;
}
.tool-group { display: flex; align-items: center; gap: 4px; }
.tool-divider { width: 1px; height: 18px; background: #e4e7ed; margin: 0 2px; }
.tool-spacer { flex: 1; }
.tool-counter { color: #a8b3b8; font-size: 12px; }

.tool-btn {
  height: 26px;
  min-width: 26px;
  padding: 0 8px;
  border: 1px solid transparent;
  border-radius: 5px;
  background: transparent;
  color: #4a565d;
  font-size: 13px;
  line-height: 24px;
  cursor: pointer;
  transition: background .15s, color .15s, border-color .15s;
}
.tool-btn:hover:not(:disabled) { background: #eef4f4; color: var(--el-color-primary, #006a6a); }
.tool-btn.active { background: #e3f2f2; color: var(--el-color-primary, #006a6a); border-color: #bfe3e3; }
.tool-btn:disabled { color: #c0c4cc; cursor: not-allowed; }
.tool-block { font-weight: 500; }
.tool-wide { font-size: 12px; }

.tool-color {
  width: 24px;
  height: 24px;
  border: 1px solid #dcdfe6;
  border-radius: 5px;
  background: #fff;
  font-size: 13px;
  font-weight: 700;
  line-height: 1;
  cursor: pointer;
}
.tool-color.is-default { color: #4a565d; }
.tool-color:hover { border-color: var(--el-color-primary, #2aa9a9); }

.tool-upload { display: inline-flex; }
.rich-toolbar :deep(.el-upload) { display: inline-flex; }

.rich-body {
  padding: 12px 14px;
  outline: none;
  font-size: 14px;
  line-height: 1.7;
  color: #303133;
  overflow-y: auto;
  max-height: 460px;
  word-break: break-word;
}
.rich-body.is-empty::before {
  content: attr(data-placeholder);
  color: #c0c4cc;
  pointer-events: none;
}
.rich-body :deep(p) { margin: 0 0 10px; }
.rich-body :deep(p:last-child) { margin-bottom: 0; }
.rich-body :deep(h3) { margin: 14px 0 8px; font-size: 17px; font-weight: 700; color: #151f28; }
.rich-body :deep(blockquote) {
  margin: 10px 0;
  padding: 8px 12px;
  border-left: 3px solid #cfe5e5;
  background: #f6fafa;
  color: #5b6a72;
}
.rich-body :deep(img) {
  max-width: 100%;
  height: auto;
  display: block;
  margin: 10px 0;
  border-radius: 6px;
}
.rich-body :deep(ul),
.rich-body :deep(ol) { padding-left: 22px; margin: 8px 0; }

.rich-tip {
  padding: 6px 12px;
  border-top: 1px dashed #ebeef5;
  color: #a8b3b8;
  font-size: 12px;
}

.preview-shell { display: flex; justify-content: center; background: #f2f5f7; padding: 16px; border-radius: 10px; }
.preview-screen { width: 320px; background: #fff; border-radius: 12px; padding: 14px; }
.preview-content { font-size: 14px; line-height: 1.7; color: #4a565d; }
.preview-content :deep(img) { max-width: 100%; height: auto; display: block; margin: 10px 0; border-radius: 6px; }
.preview-content :deep(p) { margin: 0 0 10px; }
.preview-content :deep(h3) { margin: 12px 0 8px; font-size: 16px; color: #151f28; }
.preview-empty { color: #a8b3b8; font-size: 13px; text-align: center; margin: 24px 0; }
</style>
