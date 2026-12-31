import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http } from './http';
import {
  getDocumentPermissionsByDocument,
  getDocumentPermissionSnapshot,
  setDocumentPermissions
} from './document-permissions';

vi.mock('./http', () => ({
  http: {
    request: vi.fn(),
    requestBlob: vi.fn()
  }
}));
const requestMock = vi.mocked(http.request);

const documentId = '01912345-6789-7abc-8def-0123456789ab';
const userId = '01912345-6789-7abc-8def-0123456789ac';
const permission = {
  id: '01912345-6789-7abc-8def-0123456789ad',
  documentId,
  userId,
  actions: ['read' as const],
  createdAtUtc: '2026-08-02T00:00:00Z'
};

describe('document-permissions api', () => {
  beforeEach(() => requestMock.mockReset());

  it('lists permissions by document', async () => {
    requestMock.mockResolvedValueOnce([permission]);

    const permissions = await getDocumentPermissionsByDocument(documentId);
    expect(permissions).toHaveLength(1);
    expect(requestMock).toHaveBeenCalledWith(
      `/api/v1/document/host/permissions/by-document/${documentId}`,
      { method: 'GET' },
      undefined
    );
  });

  it('sets document permissions with request validation', async () => {
    requestMock.mockResolvedValueOnce([permission]);
    const req = {
      documentId,
      visibilityMode: 'restricted' as const,
      version: 1,
      permissions: [{ userId, actions: ['read' as const] }]
    };

    const permissions = await setDocumentPermissions(req);
    expect(permissions).toHaveLength(1);
    expect(requestMock).toHaveBeenCalledWith(
      '/api/v1/document/host/permissions',
      expect.objectContaining({
        method: 'POST'
      }),
      undefined
    );
    expect(JSON.parse(requestMock.mock.calls[0]![1]!.body as string)).toEqual(req);
  });

  it('rejects an unversioned full replacement before sending it', async () => {
    await expect(setDocumentPermissions({ documentId, permissions: [] } as never))
      .rejects.toThrow('client.invalid_set_document_permissions_request');
    expect(requestMock).not.toHaveBeenCalled();
  });

  it('reads an empty snapshot with its revision', async () => {
    const snapshot = { documentId, version: 7, visibilityMode: 'restricted', permissions: [] };
    requestMock.mockResolvedValueOnce(snapshot);
    await expect(getDocumentPermissionSnapshot(documentId)).resolves.toEqual(snapshot);
    expect(requestMock).toHaveBeenCalledWith(`/api/v1/document/host/permissions/snapshot/${documentId}`, { method: 'GET' }, undefined);
  });

  it.each([
    { documentId: userId, version: 7, permissions: [] },
    { documentId, version: 7, permissions: [{ ...permission, documentId: userId }] },
    { documentId, version: 0, permissions: [] },
    { documentId, version: Number.MAX_SAFE_INTEGER, permissions: [] }
  ])('rejects mismatched or unusable snapshots', async snapshot => {
    requestMock.mockResolvedValueOnce({ visibilityMode: 'restricted', ...snapshot });
    await expect(getDocumentPermissionSnapshot(documentId)).rejects.toThrow();
  });
});
