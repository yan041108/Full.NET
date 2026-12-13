/** 遮罩和对话框分别执行入场动画。对比度应在两者都显示完整后测量。 */
export async function waitForDialogAppearance(dialog) {
  await dialog.evaluate(async element => {
    const container = element.closest('.el-overlay') ?? element;
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    const animations = container.getAnimations({ subtree: true }).filter(animation =>
      animation.playState === 'running' && animation.effect?.getComputedTiming().iterations !== Infinity);
    await Promise.allSettled(animations.map(animation => animation.finished));
  });
}
