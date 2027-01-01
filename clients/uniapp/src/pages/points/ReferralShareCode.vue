<script setup lang="ts">
import { getCurrentInstance, nextTick, onBeforeUnmount, onMounted } from 'vue';
import { encode } from 'uqr';

const props = defineProps<{ value: string; label: string }>();
const emit = defineEmits<{ failed: [] }>();
const instance = getCurrentInstance();
const size = 240;
const canvasId = 'referral-share-code';
let active = true;
onBeforeUnmount(() => { active = false; });

onMounted(async () => {
  await nextTick();
  if (!active) return;
  try {
    const matrix = encode(props.value, { ecc: 'M', border: 4 }).data;
    const cell = Math.floor(size / matrix.length);
    const inset = Math.floor((size - cell * matrix.length) / 2);
    const canvas = uni.createCanvasContext(canvasId, instance?.proxy);
    canvas.setFillStyle('#ffffff');
    canvas.fillRect(0, 0, size, size);
    canvas.setFillStyle('#000000');
    // 每个模块使用整数像素，避免缩放模糊影响扫码。
    matrix.forEach((row, y) => row.forEach((dark, x) => {
      if (dark) canvas.fillRect(inset + x * cell, inset + y * cell, cell, cell);
    }));
    canvas.draw();
  } catch {
    emit('failed');
  }
});
</script>

<template>
  <canvas :id="canvasId" :canvas-id="canvasId" class="referral-qr-canvas"
    :style="{ width: size + 'px', height: size + 'px' }" role="img" :aria-label="label" />
</template>

<style scoped>
.referral-qr-canvas { display: block; margin-top: 12rpx; }
</style>
