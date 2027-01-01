import {
  isOrganizationAssignableUserPage,
  isOrganizationUserPosition,
  isOrganizationUserPositionPage,
  organizationCreateTenantUserPosition,
  organizationDisableTenantUserPosition,
  organizationListAssignableTenantUserPositionUsers,
  organizationListTenantUserPositions,
  organizationUpdateTenantUserPosition,
  type OrganizationAssignableUserPage,
  type OrganizationUserPosition,
  type OrganizationListTenantUserPositionsParameters,
  type OrganizationUserPositionPage
} from '@fullnet/client-contracts';
import { http } from './http';

/** 查询可分配岗位关系的用户列表，供岗位成员分配弹窗复用。 */
export async function listAssignableOrganizationUserPositionUsers(
  page = 1,
  pageSize = 100,
  signal?: AbortSignal
): Promise<OrganizationAssignableUserPage> {
  const value = await organizationListAssignableTenantUserPositionUsers(
    http,
    { page, pageSize },
    signal
  );
  if (!isOrganizationAssignableUserPage(value)) {
    throw new Error('client.invalid_organization_assignable_user_page');
  }

  return value;
}

/** 分页查询用户岗位关系列表，并对响应页做失败关闭校验。 */
export async function listOrganizationUserPositions(
  query: OrganizationListTenantUserPositionsParameters = {},
  signal?: AbortSignal
): Promise<OrganizationUserPositionPage> {
  const value = await organizationListTenantUserPositions(
    http,
    { ...query, page: query.page ?? 1, pageSize: query.pageSize ?? 20 },
    signal
  );
  if (!isOrganizationUserPositionPage(value)) {
    throw new Error('client.invalid_organization_user_position_page');
  }

  return value;
}

/** 创建用户岗位关系，并可指定是否为主岗位。 */
export async function createOrganizationUserPosition(
  userId: string,
  positionId: string,
  isPrimary = false,
  signal?: AbortSignal,
  professionalTitle?: string,
  personnelTags?: string[]
): Promise<OrganizationUserPosition> {
  const value = await organizationCreateTenantUserPosition(
    http,
    { body: { userId, positionId, isPrimary, ...(personnelTags?.length ? { personnelTags } : {}), ...(professionalTitle ? { professionalTitle } : {}) } },
    signal
  );
  if (!isOrganizationUserPosition(value)) {
    throw new Error('client.invalid_organization_user_position');
  }

  return value;
}

/** 更新主岗位标记及职称。省略职称保持原值，传入空字符串清除。 */
export async function updateOrganizationUserPosition(
  id: string,
  isPrimary: boolean,
  version: number,
  signal?: AbortSignal,
  professionalTitle?: string,
  personnelTags?: string[]
): Promise<OrganizationUserPosition> {
  const value = await organizationUpdateTenantUserPosition(
    http,
    { assignmentId: id, body: { isPrimary, version, ...(personnelTags === undefined ? {} : { personnelTags }), ...(professionalTitle === undefined ? {} : { professionalTitle }) } },
    signal
  );
  if (!isOrganizationUserPosition(value)) {
    throw new Error('client.invalid_organization_user_position');
  }

  return value;
}

/** 禁用用户岗位关系。 */
export async function disableOrganizationUserPosition(
  id: string,
  signal?: AbortSignal
): Promise<OrganizationUserPosition> {
  const value = await organizationDisableTenantUserPosition(
    http,
    { assignmentId: id },
    signal
  );
  if (!isOrganizationUserPosition(value)) {
    throw new Error('client.invalid_organization_user_position');
  }

  return value;
}

/** 导出可分配用户页、用户岗位隶属详情与分页模型，供成员分配弹窗、列表页与主岗位切换流程共享同一契约。 */
export type {
  OrganizationAssignableUserPage,
  OrganizationUserPosition,
  OrganizationUserPositionPage
};
