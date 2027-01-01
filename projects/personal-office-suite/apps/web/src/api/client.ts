import type { EngineDescriptor } from '../domain/engineCatalog';

export interface SystemStatus {
  productName: string;
  serviceName: string;
  phase: string;
  apiVersion: string;
  engines?: EngineDescriptor[];
}

export class ApiError extends Error {
  constructor(
    message: string,
    public readonly status?: number,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

async function getJson<T>(path: string, signal: AbortSignal): Promise<T> {
  let response: Response;

  try {
    response = await fetch(path, {
      method: 'GET',
      headers: { Accept: 'application/json' },
      credentials: 'same-origin',
      cache: 'no-store',
      signal,
    });
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error;
    throw new ApiError('The Personal Office Suite API could not be reached.');
  }

  if (!response.ok) {
    throw new ApiError(
      `The API returned HTTP ${response.status} for ${path}.`,
      response.status,
    );
  }

  const contentType = response.headers.get('content-type') ?? '';
  if (!contentType.toLowerCase().includes('application/json')) {
    throw new ApiError('The API returned an unexpected response format.');
  }

  try {
    return (await response.json()) as T;
  } catch {
    throw new ApiError('The API returned invalid JSON.');
  }
}

function readString(
  source: Record<string, unknown>,
  keys: readonly string[],
  fallback: string,
): string {
  for (const key of keys) {
    const value = source[key];
    if (typeof value === 'string' && value.trim()) return value.trim();
  }
  return fallback;
}

export async function getSystemStatus(signal: AbortSignal): Promise<SystemStatus> {
  const raw = await getJson<Record<string, unknown>>('/api/v1/system/status', signal);
  const engines = Array.isArray(raw.engines)
    ? (raw.engines as EngineDescriptor[])
    : undefined;

  return {
    productName: readString(raw, ['productName', 'product', 'applicationName'], 'Personal Office Suite'),
    serviceName: readString(raw, ['serviceName', 'service', 'name'], 'API'),
    phase: readString(raw, ['phase', 'status', 'lifecycleStatus'], '—'),
    apiVersion: readString(raw, ['apiVersion', 'version'], '—'),
    engines,
  };
}

export function getEngines(signal: AbortSignal): Promise<EngineDescriptor[]> {
  return getJson<EngineDescriptor[]>('/api/v1/engines', signal);
}
