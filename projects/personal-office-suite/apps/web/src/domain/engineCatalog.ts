export type EngineId =
  | 'word'
  | 'excel'
  | 'powerpoint'
  | 'outlook'
  | 'onenote'
  | 'access';

export type EngineLifecycle = 'planned' | 'partial' | 'verified';

export interface EngineDescriptor {
  id: string;
  displayName: string;
  lifecycleStatus: string;
  contractVersion: string;
  description: string;
}

export interface EngineExperience {
  fileFormat: string;
  verified: readonly string[];
  unavailable: readonly string[];
  boundary: string;
}

const knownEngineIds = new Set<EngineId>([
  'word',
  'excel',
  'powerpoint',
  'outlook',
  'onenote',
  'access',
]);

export const engineExperience: Record<EngineId, EngineExperience> = {
  word: {
    fileFormat: '.docx',
    verified: [
      'Controlled DOCX create, inspect, append and reopen flows',
      'Rich paragraph and run formatting subset',
      'Bounded tables, inline images, fields and review/comment slices',
    ],
    unavailable: [
      'General preservation of arbitrary third-party DOCX packages',
      'Complete pagination, field recalculation and all Word layout semantics',
      'ODT, RTF, legacy DOC and full PDF round-trip compatibility',
      'Interactive document editor and collaborative editing',
    ],
    boundary:
      'The verified Word feature set is limited to the controlled DOCX fixtures and operations listed in the feature catalog.',
  },
  excel: {
    fileFormat: '.xlsx',
    verified: [
      'Workbook and cell package round-trip plus bounded formula calculation',
      'Worksheet lifecycle, styles, validation metadata and native tables',
      'Table operations, exact-value AutoFilter metadata, native column and line charts',
    ],
    unavailable: [
      'Complete Excel formula and function compatibility',
      'Executing filters with row visibility and full sorting semantics',
      'PivotTables, dynamic arrays, broad chart families and rendering parity',
      'Interactive grid, multi-cell editing and collaboration',
    ],
    boundary:
      'Filters store bounded metadata rather than executing worksheet row filtering; chart support is currently limited to native column and line charts.',
  },
  powerpoint: {
    fileFormat: '.pptx',
    verified: [
      'Native PPTX creation with presentation, master, blank layout and theme',
      'Slide title/body text, ordered inspection, append and remove',
      'Open XML validation and independent LibreOffice Impress PDF render smoke',
    ],
    unavailable: [
      'Editing arbitrary third-party presentations with preservation guarantees',
      'General shape geometry, tables, media, diagrams and editable charts',
      'Custom masters/layouts, notes, comments, transitions and animations',
      'Presentation editor, export suite and Microsoft PowerPoint rendering parity',
    ],
    boundary:
      'The current PPTX engine is a controlled native presentation and slide-text lifecycle, not a full PowerPoint editor.',
  },
  outlook: {
    fileFormat: '.eml',
    verified: [
      'RFC 5322/MIME EML create and inspect',
      'To, Cc, Bcc, Unicode subjects and multipart plain-text/HTML bodies',
      'Bounded attachments with decoded-byte round-trip',
    ],
    unavailable: [
      'Outlook, Exchange or Microsoft Graph account connectivity',
      'IMAP/SMTP transport, mailbox folders, threading, sync and rules',
      'Calendar, meetings, contacts, tasks and reminders',
      'Phishing workflows, S/MIME and full mail-client UI',
    ],
    boundary:
      'This is a local EML message-file engine. It does not connect to or send messages through a mailbox provider.',
  },
  onenote: {
    fileFormat: '.posnote',
    verified: [
      'Native notebook package with sections, pages and versioned manifest',
      'Heading, Text and ToDo blocks with persisted checkbox state',
      'Attachment byte round-trip, SHA-256 integrity and atomic page mutations',
    ],
    unavailable: [
      'Microsoft OneNote .one/.onepkg import/export',
      'Free-form canvas, positioned containers, ink and handwriting recognition',
      'Tags, search/OCR, audio capture, sharing and synchronization',
      'Notebook editor and collaborative UI',
    ],
    boundary:
      'The .posnote package is an independent Personal Office Suite format, not a Microsoft OneNote file format.',
  },
  access: {
    fileFormat: '.posdb',
    verified: [
      'Native SQLite-backed database with typed table and column schema',
      'Primary, unique and foreign-key constraints with explicit delete actions',
      'Parameterized inserts, batch rollback, paged reads and integrity checks',
    ],
    unavailable: [
      'Microsoft Access .accdb/.mdb and ACE/Jet compatibility',
      'Access SQL parity, saved query designer and composite key support',
      'Forms, reports, macros, ODBC and multi-user database hosting',
      'Database designer and reporting UI',
    ],
    boundary:
      'The .posdb format is a native SQLite-backed Personal Office Suite database, not a Microsoft Access database.',
  },
};

export function isEngineId(value: string): value is EngineId {
  return knownEngineIds.has(value as EngineId);
}

export function filterEngines(
  engines: readonly EngineDescriptor[],
  query: string,
): EngineDescriptor[] {
  const normalized = query.trim().toLocaleLowerCase();
  if (!normalized) return [...engines];

  return engines.filter((engine) =>
    [
      engine.id,
      engine.displayName,
      engine.lifecycleStatus,
      engine.description,
    ].some((value) => value.toLocaleLowerCase().includes(normalized)),
  );
}

export function summarizeEngines(engines: readonly EngineDescriptor[]) {
  return {
    total: engines.length,
    partial: engines.filter((engine) => engine.lifecycleStatus === 'partial').length,
    verified: engines.filter((engine) => engine.lifecycleStatus === 'verified').length,
    planned: engines.filter((engine) => engine.lifecycleStatus === 'planned').length,
  };
}
