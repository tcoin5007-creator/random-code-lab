using System.Security.Cryptography;
using System.Text;
using PersonalOfficeSuite.Access;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectAccessException(Action action, string message)
{
    try { action(); }
    catch (AccessDatabaseException) { return; }
    throw new InvalidOperationException(message);
}

static byte[] HashFile(string path) => SHA256.HashData(File.ReadAllBytes(path));

var root = Path.Combine(Path.GetTempPath(), "pos-access-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var databasePath = Path.Combine(root, "catalog.posdb");
    var service = new AccessDatabaseService();

    var definition = new AccessDatabaseDefinition(
        "Inventory — FY2027",
        [
            new AccessTableDefinition(
                "Authors",
                [
                    new AccessColumnDefinition("Id", AccessFieldType.Integer, IsPrimaryKey: true, IsAutoIncrement: true),
                    new AccessColumnDefinition("Name", AccessFieldType.Text, IsNullable: false, IsUnique: true),
                    new AccessColumnDefinition("CreatedAt", AccessFieldType.DateTime)
                ]),
            new AccessTableDefinition(
                "Books",
                [
                    new AccessColumnDefinition("Id", AccessFieldType.Integer, IsPrimaryKey: true, IsAutoIncrement: true),
                    new AccessColumnDefinition("AuthorId", AccessFieldType.Integer, IsNullable: false,
                        ReferencesTable: "Authors", ReferencesColumn: "Id", OnDelete: AccessReferentialAction.Restrict),
                    new AccessColumnDefinition("Title", AccessFieldType.Text, IsNullable: false, IsUnique: true),
                    new AccessColumnDefinition("Price", AccessFieldType.Decimal),
                    new AccessColumnDefinition("IsPublished", AccessFieldType.Boolean, IsNullable: false)
                ])
        ]);

    service.Create(databasePath, definition);
    Require(File.Exists(databasePath), "Create must write the .posdb file.");

    var snapshot = service.Inspect(databasePath);
    Require(snapshot.Title == definition.Title, "Database title must round-trip.");
    Require(snapshot.FormatVersion == 1, "Database format version must be recorded.");
    Require(snapshot.Tables.Count == 2, "Both tables must be present.");
    Require(snapshot.Tables.Single(table => table.Name == "Authors").Columns.Count == 3,
        "Authors columns must be present.");
    var booksTable = snapshot.Tables.Single(table => table.Name == "Books");
    Require(booksTable.Columns.Single(column => column.Name == "AuthorId").ReferencesTable == "Authors",
        "Foreign-key metadata must round-trip.");
    Require(booksTable.Columns.Single(column => column.Name == "Title").IsUnique,
        "Unique index metadata must be visible.");

    var authorIds = service.InsertRowsTransactionally(
        databasePath,
        "Authors",
        [
            new Dictionary<string, object?>
            {
                ["Name"] = "Robert'); DROP TABLE Books; --",
                ["CreatedAt"] = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero)
            }
        ]);
    Require(authorIds.Count == 1 && authorIds[0] == 1, "First author insert must return the generated row ID.");

    var bookIds = service.InsertRowsTransactionally(
        databasePath,
        "Books",
        [
            new Dictionary<string, object?>
            {
                ["AuthorId"] = 1L,
                ["Title"] = "Transactional Systems",
                ["Price"] = 29.95m,
                ["IsPublished"] = true
            },
            new Dictionary<string, object?>
            {
                ["AuthorId"] = 1L,
                ["Title"] = "Relational Design",
                ["Price"] = 35.50m,
                ["IsPublished"] = false
            }
        ]);
    Require(bookIds.Count == 2 && bookIds[0] == 1 && bookIds[1] == 2,
        "Batch insert must return sequential row IDs.");

    var authors = service.ReadRows(databasePath, "Authors");
    Require(authors.Count == 1, "Author row must be readable.");
    Require(Equals(authors[0]["Name"], "Robert'); DROP TABLE Books; --"),
        "Parameterized insert must preserve SQL-looking text as data.");

    var firstPage = service.ReadRows(databasePath, "Books", offset: 0, limit: 1);
    var secondPage = service.ReadRows(databasePath, "Books", offset: 1, limit: 1);
    Require(firstPage.Count == 1 && secondPage.Count == 1, "ReadRows must enforce stable bounded pagination.");
    Require(Equals(firstPage[0]["Title"], "Transactional Systems"), "First page must return the first book.");
    Require(Equals(secondPage[0]["Title"], "Relational Design"), "Second page must return the second book.");

    var beforeRollback = service.ReadRows(databasePath, "Books").Count;
    ExpectAccessException(
        () => service.InsertRowsTransactionally(
            databasePath,
            "Books",
            [
                new Dictionary<string, object?>
                {
                    ["AuthorId"] = 1L,
                    ["Title"] = "This row must roll back",
                    ["Price"] = 10m,
                    ["IsPublished"] = true
                },
                new Dictionary<string, object?>
                {
                    ["AuthorId"] = 999L,
                    ["Title"] = "Broken foreign key",
                    ["Price"] = 10m,
                    ["IsPublished"] = true
                }
            ]),
        "Foreign-key failure must reject the complete transaction.");
    Require(service.ReadRows(databasePath, "Books").Count == beforeRollback,
        "All rows in a failed batch must be rolled back.");

    ExpectAccessException(
        () => service.InsertRowsTransactionally(
            databasePath,
            "Books",
            [
                new Dictionary<string, object?>
                {
                    ["AuthorId"] = 1L,
                    ["Title"] = "Transactional Systems",
                    ["Price"] = 1m,
                    ["IsPublished"] = true
                }
            ]),
        "Unique constraints must reject duplicate values.");

    ExpectAccessException(
        () => service.InsertRowsTransactionally(
            databasePath,
            "Books",
            [
                new Dictionary<string, object?>
                {
                    ["AuthorId"] = 1L,
                    ["Title"] = "Unknown column",
                    ["IsPublished"] = true,
                    ["DROP TABLE Books; --"] = "no"
                }
            ]),
        "Unknown columns and SQL-looking identifiers must be rejected.");

    ExpectAccessException(
        () => service.ReadRows(databasePath, "Books", offset: -1),
        "Negative pagination offsets must be rejected.");
    ExpectAccessException(
        () => service.ReadRows(databasePath, "Books", limit: 0),
        "Zero page size must be rejected.");
    ExpectAccessException(
        () => service.ReadRows(databasePath, "Books; DROP TABLE Authors", limit: 1),
        "Unsafe table identifiers must be rejected.");

    var integrity = service.CheckIntegrity(databasePath);
    Require(integrity.IsValid, "Database integrity and foreign-key checks must pass.");
    Require(integrity.IntegrityMessages.SequenceEqual(["ok"]), "Integrity check must report ok.");
    Require(integrity.ForeignKeyViolations.Count == 0, "Foreign-key check must report no violations.");

    var beforeNoOverwrite = HashFile(databasePath);
    ExpectAccessException(
        () => service.Create(databasePath, definition),
        "Existing database must not be overwritten without explicit permission.");
    Require(HashFile(databasePath).SequenceEqual(beforeNoOverwrite),
        "Rejected overwrite must preserve the original database bytes.");

    ExpectAccessException(
        () => service.Create(
            Path.Combine(root, "unsupported.accdb"),
            definition),
        "The native relational engine must reject .accdb to avoid false Access compatibility claims.");
    Require(!File.Exists(Path.Combine(root, "unsupported.accdb")),
        "Rejected .accdb creation must not leave a file.");

    ExpectAccessException(
        () => service.Create(
            Path.Combine(root, "bad-schema.posdb"),
            new AccessDatabaseDefinition(
                "Invalid",
                [
                    new AccessTableDefinition(
                        "Broken",
                        [
                            new AccessColumnDefinition("Id", AccessFieldType.Integer, IsPrimaryKey: true),
                            new AccessColumnDefinition("ParentId", AccessFieldType.Integer,
                                ReferencesTable: "Missing", ReferencesColumn: "Id")
                        ])
                ])),
        "Unknown foreign-key targets must be rejected before creating a file.");
    Require(!File.Exists(Path.Combine(root, "bad-schema.posdb")),
        "Rejected schema creation must not leave a partial file.");

    var corruptPath = Path.Combine(root, "corrupt.posdb");
    File.WriteAllText(corruptPath, "not a sqlite database", Encoding.UTF8);
    ExpectAccessException(
        () => service.Inspect(corruptPath),
        "Non-SQLite files must be rejected.");

    Console.WriteLine("PASS: .posdb create/schema, typed tables, parameterized inserts, FK/unique constraints, atomic batch rollback, pagination, integrity, and safe rejection.");
}
finally
{
    try { Directory.Delete(root, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
