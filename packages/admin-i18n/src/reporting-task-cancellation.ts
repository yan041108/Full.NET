export const reportCancellationZh = {
  'reportingExportTasks.cancel': '取消待执行导出',
  'reportingExportTasks.cancelConfirm': '取消后该排队导出任务不会继续执行，也不会删除已有文件。是否取消？',
  'reportingExportTasks.cancelConfirmAction': '确定取消',
  'reportingExportTasks.cancelSuccess': '报表导出任务已取消。',
  'reportingExportTasks.cancelReload': '取消结果或任务版本未确认，请先刷新详情再操作。',
  'reportingExportTasks.cancelDone': '任务已取消，不会继续调度，也没有可下载结果。',
  'reportingExportTasks.cancelProcessing': '文件正在生成，暂不能取消。请等待当前生成结束后刷新。',
  'reportingExportTasks.status.canceled': '已取消'
} as const;
export const reportCancellationEn: Record<keyof typeof reportCancellationZh, string> = {
  'reportingExportTasks.cancel': 'Cancel pending export',
  'reportingExportTasks.cancelConfirm': 'Cancellation prevents this queued export from running and retains any existing file. Cancel this task?',
  'reportingExportTasks.cancelConfirmAction': 'Confirm cancellation',
  'reportingExportTasks.cancelSuccess': 'The export task was canceled.',
  'reportingExportTasks.cancelReload': 'The cancellation result or task version is unconfirmed. Refresh details before acting.',
  'reportingExportTasks.cancelDone': 'This task is canceled and will not be scheduled again. No result is available for download.',
  'reportingExportTasks.cancelProcessing': 'A file is being generated and cannot be canceled. Refresh after generation finishes.',
  'reportingExportTasks.status.canceled': 'Canceled'
};
