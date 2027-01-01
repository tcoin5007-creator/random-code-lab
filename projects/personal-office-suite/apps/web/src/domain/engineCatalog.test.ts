import { describe, expect, it } from 'vitest';
import {
  filterEngines,
  isEngineId,
  summarizeEngines,
  type EngineDescriptor,
} from './engineCatalog';

const engines: EngineDescriptor[] = [
  {
    id: 'word',
    displayName: 'Word Engine',
    lifecycleStatus: 'partial',
    contractVersion: '0.1',
    description: 'DOCX document authoring subset.',
  },
  {
    id: 'excel',
    displayName: 'Excel Engine',
    lifecycleStatus: 'partial',
    contractVersion: '0.1',
    description: 'XLSX workbook and formula subset.',
  },
  {
    id: 'access',
    displayName: 'Access Engine',
    lifecycleStatus: 'planned',
    contractVersion: '0.1',
    description: 'Relational database engine.',
  },
];

describe('engine catalog', () => {
  it('returns all entries for a blank query', () => {
    expect(filterEngines(engines, '  ')).toHaveLength(3);
  });

  it('filters by engine ID, name, lifecycle or description', () => {
    expect(filterEngines(engines, 'EXCEL').map((item) => item.id)).toEqual(['excel']);
    expect(filterEngines(engines, 'partial').map((item) => item.id)).toEqual([
      'word',
      'excel',
    ]);
    expect(filterEngines(engines, 'relational').map((item) => item.id)).toEqual([
      'access',
    ]);
  });

  it('summarizes lifecycle counts without inventing ready engines', () => {
    expect(summarizeEngines(engines)).toEqual({
      total: 3,
      partial: 2,
      verified: 0,
      planned: 1,
    });
  });

  it('accepts only the six registered engine IDs', () => {
    expect(isEngineId('word')).toBe(true);
    expect(isEngineId('onenote')).toBe(true);
    expect(isEngineId('not-an-engine')).toBe(false);
  });
});
