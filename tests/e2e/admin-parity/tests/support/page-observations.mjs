// 浏览器只写入时长和位移分数，不保存事件目标、页面内容、账号或请求参数。
export async function observePageExperience(page) {
  await page.addInitScript(() => {
    const samples = { lcp: null, cls: null, interactions: {}, supported: [] };
    let start = 0, last = 0, score = 0;
    const observers = [];
    function observe(type, consume) {
      if (!PerformanceObserver.supportedEntryTypes.includes(type)) return;
      samples.supported.push(type);
      const monitor = new PerformanceObserver(list => list.getEntries().forEach(consume));
      monitor.observe({ type, buffered: true, ...(type === 'event' ? { durationThreshold: 16 } : {}) });
      observers.push({ monitor, consume });
    }
    observe('largest-contentful-paint', entry => { samples.lcp = entry.startTime; });
    observe('layout-shift', entry => {
      if (entry.hadRecentInput) return;
      if (!score || entry.startTime - last >= 1000 || entry.startTime - start >= 5000) {
        start = entry.startTime;
        score = 0;
      }
      last = entry.startTime;
      score += entry.value;
      samples.cls = Math.max(samples.cls ?? 0, score);
    });
    if (samples.supported.includes('layout-shift')) samples.cls = 0;
    observe('event', entry => {
      if (!entry.interactionId) return;
      const id = entry.interactionId;
      samples.interactions[id] = Math.max(samples.interactions[id] ?? 0, entry.duration);
    });
    window.readPageObservation = () => {
      for (const { monitor, consume } of observers) monitor.takeRecords().forEach(consume);
      const durations = Object.values(samples.interactions).sort((a, b) => b - a);
      const count = performance.interactionCount ?? null;
      const index = Math.floor((count ?? durations.length) / 50);
      return { lcpMs: samples.lcp, cls: samples.cls, inpCandidateMs: durations[index] ?? null,
        interactionCount: count, observedInteractions: durations.length, supported: samples.supported };
    };
  });
}

export async function recordPageExperience(page, testInfo, width, journey = 'inbox') {
  const values = await page.evaluate(async () => {
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    return window.readPageObservation();
  });
  // 单次合成旅程仅作为定位依据，采样不到的交互不能报告为 0 毫秒或生产分位数。
  const result = { page: journey, width, source: 'synthetic', ...values };
  await testInfo.attach(`${journey}-page-experience`, { body: JSON.stringify(result), contentType: 'application/json' });
  console.log(JSON.stringify(result));
  return result;
}
