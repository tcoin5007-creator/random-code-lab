import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, getSystemStatus } from './client';

const jsonResponse = (body: unknown, status = 200, contentType = 'application/json') =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  });

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('workspace API client', () => {
  it('normalizes the system status aliases returned by the API', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse({
        product: 'Personal Office Suite',
        service: 'workspace-api',
        status: 'running',
        version: '0.1.0',
      }),
    );
    vi.stubGlobal('fetch', fetchMock);

    const result = await getSystemStatus(new AbortController().signal);

    expect(result).toEqual({
      productName: 'Personal Office Suite',
      serviceName: 'workspace-api',
      phase: 'running',
      apiVersion: '0.1.0',
      engines: undefined,
    });
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/system/status',
      expect.objectContaining({
        method: 'GET',
        credentials: 'same-origin',
        cache: 'no-store',
      }),
    );
  });

  it('rejects a non-JSON API response', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(
      new Response('<html>login</html>', {
        status: 200,
        headers: { 'Content-Type': 'text/html' },
      }),
    ));

    await expect(getSystemStatus(new AbortController().signal))
      .rejects.toThrow('unexpected response format');
  });

  it('surfaces HTTP authorization failures without treating them as empty data', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(
      jsonResponse({ title: 'Unauthorized' }, 401),
    ));

    await expect(getSystemStatus(new AbortController().signal))
      .rejects.toMatchObject<ApiError>({ status: 401 });
  });
});
