import { expect } from '@playwright/test';
import { clickMainNavLink } from './real-stack-auth.mjs';

export async function expectNotificationProviderReceipt(page, providerType, receiptLabel) {
  const catalog = page.waitForResponse(response =>
    response.request().method() === 'GET' &&
    new URL(response.url()).pathname === '/api/v1/notifications/provider-types');
  await clickMainNavLink(page, /渠道配置/, '通知');
  const response = await catalog;
  expect(response.status()).toBe(200);
  const types = await response.json();
  const view = page.locator('.notification-profiles-view');
  await expect(view).toHaveAttribute('aria-busy', 'false');
  await expect(view.getByRole('alert')).toHaveCount(0);
  const create = view.getByTestId('notification-profiles-reset');
  if (types.length === 0) {
    await expect(view.getByTestId('notification-profiles-empty-catalog')).toBeVisible();
    await expect(create).toBeDisabled();
    return types;
  }

  await create.click();
  await view.getByTestId('notification-profiles-type').click();
  const option = page.getByRole('option', { name: providerType, exact: true });
  if (!types.some(type => type.providerTypeKey === providerType)) {
    await expect(option).toHaveCount(0);
    await page.keyboard.press('Escape');
    return types;
  }

  await option.click();
  await expect(view.getByTestId('notification-profiles-receipt-mode')).toHaveText(receiptLabel);
  return types;
}
