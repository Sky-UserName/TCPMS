<template>
  <el-pagination
    class="admin-pager"
    :current-page="currentPage"
    :page-size="pageSize"
    :page-sizes="pageSizes"
    :layout="layout"
    :total="normalizedTotal"
    background
    @update:current-page="emit('update:currentPage', $event)"
    @update:page-size="emit('update:pageSize', $event)"
  />
</template>

<script setup>
import { computed, watch } from 'vue'

// 统一分页条：各列表页只关心 page / pageSize / total，
// 筛选或删除导致数据变少时，自动把页码拉回最后一页，避免停在空白页。
const props = defineProps({
  currentPage: { type: Number, default: 1 },
  pageSize: { type: Number, default: 10 },
  total: { type: Number, default: 0 },
  pageSizes: { type: Array, default: () => [10, 20, 50] },
  layout: { type: String, default: 'sizes, prev, pager, next, jumper' }
})
const emit = defineEmits(['update:currentPage', 'update:pageSize'])

const normalizedTotal = computed(() => Math.max(0, Number(props.total) || 0))
const maxPage = computed(() => Math.max(1, Math.ceil(normalizedTotal.value / Math.max(1, Number(props.pageSize) || 1))))

watch(
  () => [normalizedTotal.value, props.pageSize, props.currentPage],
  () => {
    if (props.currentPage > maxPage.value) emit('update:currentPage', maxPage.value)
  },
  { immediate: true }
)
</script>
