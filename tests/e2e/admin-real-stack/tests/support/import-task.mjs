import { expect } from '@playwright/test';

/** 目录可能同时包含企业申请，职位工作簿不能依赖服务端返回顺序。 */
export async function openPositionImport(page) {
  const create = page.getByTestId('import-export-task-create');
  await expect(create).toBeEnabled(); await create.click();
  const dialog = page.getByRole('dialog', { name: '提交导入', exact: true });
  await expect(dialog).toBeVisible();
  const schema = dialog.getByTestId('import-create-schema');
  await expect(dialog.getByTestId('import-create-template')).toBeEnabled();
  if (!(await schema.innerText()).includes('租户职位')) {
    await schema.click(); await page.getByRole('option', { name: '租户职位', exact: true }).click();
  }
  await expect(schema).toContainText('租户职位');
  await expect(dialog.getByTestId('import-create-file')).toBeEnabled();
  return dialog;
}
