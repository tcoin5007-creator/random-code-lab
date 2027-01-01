# Access Engine — first native relational database slice

## Status

**Lifecycle:** PARTIAL. The first relational database slice is under review in PR #26.

**Native file format:** .posdb (Personal Office Suite SQLite-backed database)  
**Implementation:** src/PersonalOfficeSuite.Access/AccessDatabaseService.cs  
**Acceptance tests:** tests/PersonalOfficeSuite.Access.Tests/Program.cs  
**Provider:** Microsoft.Data.Sqlite 11.0.1 on .NET 10.

## Important compatibility boundary

This first slice is **not** a Microsoft Access file engine. It does not read or write Microsoft .accdb or legacy .mdb files, does not use the ACE/Jet database engine and does not claim Access SQL, forms, reports, macros or UI compatibility. The engine writes its own SQLite-backed .posdb format. The Access product name describes the intended relational database application domain, not binary compatibility with Microsoft Access.

The provider uses the ADO.NET API and SQLite storage. Its SQL transaction semantics and type mappings follow SQLite behavior; they are not automatically equivalent to Access/ACE behavior. See the [Microsoft.Data.Sqlite 11.0.1 package metadata](https://www.nuget.org/packages/Microsoft.Data.Sqlite/11.0.1) and [transaction documentation](https://learn.microsoft.com/dotnet/standard/data/sqlite/transactions).

## Delivered capability

- Create a new .posdb file with a database title, format version and application identifier.
- Define bounded tables and columns using typed definitions: Text, Integer, Real, Decimal, Boolean, DateTime and Blob.
- Support a single-column primary key, integer auto-increment, unique constraints, nullability and column-level foreign keys with explicit delete actions.
- Validate schema definitions before creating a file, including duplicate names, unsafe identifiers, unknown references, invalid auto-increment declarations and non-unique foreign-key targets.
- Inspect database/table/column metadata, primary-key and unique flags, and foreign-key targets.
- Insert a bounded batch with parameterized values inside one SQLite transaction; any constraint failure rolls the entire batch back.
- Read bounded pages of rows; all dynamic data values are parameters and all identifiers pass strict validation and quoting.
- Enforce foreign keys for opened connections and provide SQLite integrity_check plus foreign_key_check.
- Bound database file, table, column, row-batch, page, text and BLOB sizes.
- Reject symbolic-link/reparse-point input files and unsupported file extensions.
- Create files at a same-directory temporary path and promote only after schema creation and integrity validation.
- Reject overwrite by default and preserve the original database bytes on a rejected no-overwrite operation.

## Data type mapping

| Domain type | SQLite storage type | Notes |
|---|---|---|
| Text | TEXT | UTF-8 text, bounded to one million characters |
| Integer | INTEGER | Signed integer values |
| Real | REAL | Floating-point values |
| Decimal | TEXT | Text storage is used to avoid coercing decimal values into binary floating point |
| Boolean | INTEGER | Values are normalized to 0/1 and constrained by a CHECK clause |
| DateTime | TEXT | ISO 8601 round-trip representation |
| Blob | BLOB | Bounded byte arrays |

SQLite uses dynamic typing and a limited set of primitive storage classes; this engine adds typed schema metadata and input validation above those SQLite primitives. It does not claim Access-specific coercion or storage equivalence.

## Acceptance coverage

The executable acceptance suite exercises:

1. Create a .posdb database with two linked tables and metadata.
2. Reopen and inspect title, format version, tables, columns, unique constraints and foreign-key metadata.
3. Insert a Unicode/special-character value that resembles SQL injection and prove it remains ordinary data.
4. Insert related records and round-trip identity values.
5. Read rows using offset/limit pagination.
6. Fail a multi-row insert on a foreign-key violation and prove earlier rows in the transaction are rolled back.
7. Reject duplicate unique values.
8. Reject unknown columns, unsafe identifiers and invalid paging.
9. Run integrity_check and foreign_key_check.
10. Reject overwriting an existing database and compare SHA-256 hashes to prove the source bytes remain unchanged.
11. Reject .accdb creation and unknown foreign-key targets without leaving partial files.
12. Reject a corrupt/non-SQLite file.

## Explicitly not supported

- Opening, editing or converting .accdb / .mdb, ACE/Jet or Access-specific binary structures.
- Full Access SQL semantics, query optimizer parity, saved queries, crosstabs, expressions, VBA or macros.
- Composite primary/foreign keys, arbitrary CHECK/default expressions, triggers, views, stored procedures or migration tooling.
- Table designer UI, query designer, forms, subforms, report designer, printing/PDF, controls/events and layout rendering.
- ODBC, SQL Server, PostgreSQL, external data refresh, linked tables or multi-user client/server database hosting.
- Access-specific data types, collation, date serials, replication, record locking or compatibility with Microsoft Access.
- Authentication, authorization, encryption-at-rest/key lifecycle, backup/restore, audit logging or concurrent multi-tenant service.
- UI, accessibility, localization, offline sync and application packaging.

## Security and operational boundary

SQL values are bound as parameters. Identifiers are restricted to letters/digits/underscore, begin with a letter or underscore, are bounded and quoted. No caller-supplied SQL is executed by this API. Foreign keys are enabled on each connection. Batch mutations use one transaction and rely on SQLite rollback on any failed row. The database file is never opened through a symbolic link/reparse point by the service.

This is a local database file engine, not a database server. SQLite's write-locking/concurrency model applies. It must not be exposed as a multi-tenant service until identity, authorization, file locking, quotas, backups, encryption, audit and operational recovery are delivered and tested.

## Next Access delivery gates

- Add table alteration, safe schema migrations, indexes, composite constraints and referential-action fixtures.
- Add a bounded SQL parser and safe query AST; do not expose arbitrary raw SQL in the public API.
- Add deterministic query tests for joins, grouping, aggregates, null semantics, parameters and query plans.
- Add relationship diagram model and schema diff.
- Add form/control model with event contracts, validation and safe data binding.
- Add report model, grouping, sorting, calculated fields, pagination and PDF rendering.
- Add import/export fixtures for CSV/JSON/SQLite and explicitly reported conversion losses.
- Add backup/restore, integrity recovery, file locking, concurrent reader/writer and crash-recovery tests.
- Add access-control integration, audit events, quotas and database encryption/key management.
- Research public specifications for .accdb/.mdb and maintain a separate versioned interoperability matrix before implementing any such adapter.
- Build the Access UI and API only after the database, query, form and report contracts stabilize.

The Access Engine remains PARTIAL until its full feature catalog and applicable release gates have evidence.
