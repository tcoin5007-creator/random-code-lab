using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace PersonalOfficeSuite.Access;

public enum AccessFieldType
{
    Text,
    Integer,
    Real,
    Decimal,
    Boolean,
    DateTime,
    Blob
}

public enum AccessReferentialAction
{
    NoAction,
    Restrict,
    Cascade,
    SetNull,
    SetDefault
}

public sealed record AccessColumnDefinition(
    string Name,
    AccessFieldType Type,
    bool IsNullable = true,
    bool IsPrimaryKey = false,
    bool IsUnique = false,
    bool IsAutoIncrement = false,
    string? ReferencesTable = null,
    string? ReferencesColumn = null,
    AccessReferentialAction OnDelete = AccessReferentialAction.NoAction);

public sealed record AccessTableDefinition(
    string Name,
    IReadOnlyList<AccessColumnDefinition> Columns);

public sealed record AccessDatabaseDefinition(
    string Title,
    IReadOnlyList<AccessTableDefinition> Tables);

public sealed record AccessColumnSnapshot(
    string Name,
    string DataType,
    bool IsNullable,
    bool IsPrimaryKey,
    bool IsUnique,
    string? ReferencesTable,
    string? ReferencesColumn);

public sealed record AccessTableSnapshot(
    string Name,
    IReadOnlyList<AccessColumnSnapshot> Columns);

public sealed record AccessDatabaseSnapshot(
    string Title,
    int FormatVersion,
    IReadOnlyList<AccessTableSnapshot> Tables);

public sealed record AccessIntegritySnapshot(
    bool IsValid,
    IReadOnlyList<string> IntegrityMessages,
    IReadOnlyList<string> ForeignKeyViolations);

public sealed class AccessDatabaseException : Exception
{
    public AccessDatabaseException(string message) : base(message) { }
    public AccessDatabaseException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Bounded relational database engine for the Personal Office Suite's native
/// SQLite-backed .posdb format. This is not an ACE/Jet engine and does not read
/// or write Microsoft Access .accdb/.mdb files.
/// </summary>
public sealed class AccessDatabaseService
{
    private const int FormatVersion = 1;
    private const int ApplicationId = 0x50534F53; // "PSOS"
    private const long MaximumDatabaseBytes = 256L * 1024 * 1024;
    private const int MaximumTables = 256;
    private const int MaximumColumnsPerTable = 128;
    private const int MaximumRowsPerTransaction = 5_000;
    private const int MaximumReadPageSize = 5_000;
    private const int MaximumIdentifierLength = 63;
    private const int MaximumTextValueLength = 1_000_000;
    private const int MaximumBlobValueBytes = 16 * 1024 * 1024;
    private const int BusyTimeoutSeconds = 5;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "sqlite_master", "sqlite_schema", "sqlite_temp_master", "sqlite_temp_schema",
        "sqlite_sequence", "_pos_database_info"
    };

    public void Create(
        string destinationPath,
        AccessDatabaseDefinition definition,
        bool overwrite = false)
    {
        ValidateDefinition(definition);
        var destination = NormalizeDestination(destinationPath);
        var directory = Path.GetDirectoryName(destination)
            ?? throw new AccessDatabaseException("The database destination directory is invalid.");
        Directory.CreateDirectory(directory);

        if (File.Exists(destination) && !overwrite)
            throw new AccessDatabaseException("The destination already exists. Set overwrite=true to replace it.");

        var temporary = CreateTemporaryPath(destination);
        try
        {
            using (var connection = OpenConnection(temporary, create: true))
            {
                ConfigureConnection(connection);
                using (var transaction = connection.BeginTransaction())
                {
                    Execute(connection, transaction, $"PRAGMA application_id={ApplicationId};");
                    Execute(connection, transaction, $"PRAGMA user_version={FormatVersion};");

                    Execute(
                        connection,
                        transaction,
                        """
                        CREATE TABLE "_pos_database_info" (
                            "Key" TEXT NOT NULL PRIMARY KEY,
                            "Value" TEXT NOT NULL
                        );
                        """);

                    InsertMetadata(connection, transaction, "Title", definition.Title);
                    InsertMetadata(connection, transaction, "FormatVersion", FormatVersion.ToString(CultureInfo.InvariantCulture));
                    InsertMetadata(connection, transaction, "CreatedUtc", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));

                    foreach (var table in definition.Tables)
                        Execute(connection, transaction, BuildCreateTableSql(table));

                    transaction.Commit();
                }
            }

            var integrity = CheckIntegrity(temporary);
            if (!integrity.IsValid)
                throw new AccessDatabaseException("New database failed integrity validation: " +
                    string.Join(" | ", integrity.IntegrityMessages.Concat(integrity.ForeignKeyViolations)));

            var info = new FileInfo(temporary);
            if (info.Length is <= 0 || info.Length > MaximumDatabaseBytes)
                throw new AccessDatabaseException("The generated database exceeds the supported file-size limit.");

            File.Move(temporary, destination, overwrite);
        }
        catch (AccessDatabaseException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or SqliteException
                or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new AccessDatabaseException(
                "The relational database could not be created; the destination was not replaced.",
                exception);
        }
        finally { TryDelete(temporary); }
    }

    public AccessDatabaseSnapshot Inspect(string databasePath)
    {
        var source = NormalizeExisting(databasePath);
        try
        {
            using var connection = OpenConnection(source, create: false);
            ConfigureConnection(connection);

            var applicationId = ExecuteScalarInt(connection, "PRAGMA application_id;");
            var formatVersion = ExecuteScalarInt(connection, "PRAGMA user_version;");
            if (applicationId != ApplicationId || formatVersion != FormatVersion)
                throw new AccessDatabaseException("The file is not a supported Personal Office Suite .posdb database.");

            var title = ReadMetadata(connection, "Title")
                ?? throw new AccessDatabaseException("Database title metadata is missing.");

            var tables = new List<AccessTableSnapshot>();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' " +
                "AND name <> '_pos_database_info' ORDER BY name COLLATE NOCASE;";

            using var reader = command.ExecuteReader();
            var tableNames = new List<string>();
            while (reader.Read())
                tableNames.Add(reader.GetString(0));
            reader.Close();

            if (tableNames.Count > MaximumTables)
                throw new AccessDatabaseException("The database contains more tables than the supported limit.");

            foreach (var tableName in tableNames)
                tables.Add(InspectTable(connection, tableName));

            return new AccessDatabaseSnapshot(title, formatVersion, tables);
        }
        catch (AccessDatabaseException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or SqliteException
                or InvalidOperationException or ArgumentException)
        {
            throw new AccessDatabaseException("The relational database could not be inspected.", exception);
        }
    }

    public IReadOnlyList<long> InsertRowsTransactionally(
        string databasePath,
        string tableName,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        if (rows is null || rows.Count is < 1 or > MaximumRowsPerTransaction)
            throw new AccessDatabaseException(
                $"A transaction must contain between 1 and {MaximumRowsPerTransaction} rows.");
        ValidateIdentifier(tableName, "table");

        var source = NormalizeExisting(databasePath);
        try
        {
            using var connection = OpenConnection(source, create: false);
            ConfigureConnection(connection);
            EnsureDatabaseFormat(connection);

            var columns = GetTableColumns(connection, tableName);
            if (columns.Count == 0)
                throw new AccessDatabaseException($"Table '{tableName}' does not exist.");

            using var transaction = connection.BeginTransaction();
            var insertedIds = new List<long>(rows.Count);

            foreach (var row in rows)
            {
                if (row is null)
                    throw new AccessDatabaseException("A row cannot be null.");

                var normalized = NormalizeRow(row, columns);
                if (normalized.Count == 0)
                {
                    using var command = connection.CreateCommand();
                    command.Transaction = transaction;
                    command.CommandText = $"INSERT INTO {QuoteIdentifier(tableName)} DEFAULT VALUES;";
                    command.ExecuteNonQuery();
                }
                else
                {
                    var names = normalized.Keys.ToArray();
                    var parameters = names.Select((_, index) => $"$p{index}").ToArray();
                    var sql = new StringBuilder();
                    sql.Append("INSERT INTO ")
                        .Append(QuoteIdentifier(tableName))
                        .Append(" (")
                        .Append(string.Join(", ", names.Select(QuoteIdentifier)))
                        .Append(") VALUES (")
                        .Append(string.Join(", ", parameters))
                        .Append(");");

                    using var command = connection.CreateCommand();
                    command.Transaction = transaction;
                    command.CommandText = sql.ToString();
                    for (var index = 0; index < names.Length; index++)
                    {
                        var parameter = command.CreateParameter();
                        parameter.ParameterName = parameters[index];
                        parameter.Value = NormalizeValue(normalized[names[index]]);
                        command.Parameters.Add(parameter);
                    }
                    command.ExecuteNonQuery();
                }

                insertedIds.Add(ExecuteScalarLong(connection, transaction, "SELECT last_insert_rowid();"));
            }

            transaction.Commit();
            return insertedIds;
        }
        catch (AccessDatabaseException) { throw; }
        catch (SqliteException exception)
        {
            throw new AccessDatabaseException(
                "The insert transaction failed; all row changes in the transaction were rolled back.",
                exception);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException
                or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new AccessDatabaseException("The insert transaction could not be completed.", exception);
        }
    }

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> ReadRows(
        string databasePath,
        string tableName,
        int offset = 0,
        int limit = 100)
    {
        ValidateIdentifier(tableName, "table");
        if (offset < 0)
            throw new AccessDatabaseException("Offset must be zero or greater.");
        if (limit is < 1 or > MaximumReadPageSize)
            throw new AccessDatabaseException($"Page size must be between 1 and {MaximumReadPageSize}.");

        var source = NormalizeExisting(databasePath);
        try
        {
            using var connection = OpenConnection(source, create: false);
            ConfigureConnection(connection);
            EnsureDatabaseFormat(connection);
            if (GetTableColumns(connection, tableName).Count == 0)
                throw new AccessDatabaseException($"Table '{tableName}' does not exist.");

            using var command = connection.CreateCommand();
            command.CommandText =
                $"SELECT * FROM {QuoteIdentifier(tableName)} ORDER BY rowid LIMIT $limit OFFSET $offset;";
            command.Parameters.AddWithValue("$limit", limit);
            command.Parameters.AddWithValue("$offset", offset);

            using var reader = command.ExecuteReader();
            var results = new List<IReadOnlyDictionary<string, object?>>();
            while (reader.Read())
            {
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var index = 0; index < reader.FieldCount; index++)
                    values[reader.GetName(index)] = reader.IsDBNull(index) ? null : reader.GetValue(index);
                results.Add(values);
            }
            return results;
        }
        catch (AccessDatabaseException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or SqliteException
                or InvalidOperationException or ArgumentException)
        {
            throw new AccessDatabaseException("Database rows could not be read.", exception);
        }
    }

    public AccessIntegritySnapshot CheckIntegrity(string databasePath)
    {
        var source = NormalizeExisting(databasePath, validateExtension: false);
        try
        {
            using var connection = OpenConnection(source, create: false);
            ConfigureConnection(connection);

            var integrityMessages = new List<string>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA integrity_check;";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                    integrityMessages.Add(reader.GetString(0));
            }

            var foreignKeyViolations = new List<string>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA foreign_key_check;";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    var table = reader.GetString(0);
                    var rowId = reader.IsDBNull(1) ? "NULL" : reader.GetValue(1).ToString();
                    var parent = reader.GetString(2);
                    foreignKeyViolations.Add($"table={table}; rowid={rowId}; parent={parent}");
                }
            }

            var valid = integrityMessages.Count == 1
                && string.Equals(integrityMessages[0], "ok", StringComparison.OrdinalIgnoreCase)
                && foreignKeyViolations.Count == 0;

            return new AccessIntegritySnapshot(valid, integrityMessages, foreignKeyViolations);
        }
        catch (AccessDatabaseException) { throw; }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or SqliteException
                or InvalidOperationException or ArgumentException)
        {
            throw new AccessDatabaseException("The database integrity check could not be completed.", exception);
        }
    }

    private static AccessTableSnapshot InspectTable(SqliteConnection connection, string tableName)
    {
        var columnSnapshots = new List<AccessColumnSnapshot>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA table_info({QuoteIdentifierForPragma(tableName)});";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                columnSnapshots.Add(new AccessColumnSnapshot(
                    Name: reader.GetString(1),
                    DataType: reader.GetString(2),
                    IsNullable: reader.GetInt32(3) == 0 && reader.GetInt32(5) == 0,
                    IsPrimaryKey: reader.GetInt32(5) > 0,
                    IsUnique: reader.GetInt32(5) > 0,
                    ReferencesTable: null,
                    ReferencesColumn: null));
            }
        }

        var foreignKeys = new Dictionary<string, (string Table, string Column)>(StringComparer.OrdinalIgnoreCase);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA foreign_key_list({QuoteIdentifierForPragma(tableName)});";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var from = reader.GetString(3);
                var to = reader.GetString(4);
                foreignKeys[from] = (reader.GetString(2), to);
            }
        }

        var uniqueColumns = GetUniqueColumns(connection, tableName);
        var finalColumns = columnSnapshots
            .Select(column =>
            {
                foreignKeys.TryGetValue(column.Name, out var reference);
                return column with
                {
                    IsUnique = uniqueColumns.Contains(column.Name),
                    ReferencesTable = reference.Table,
                    ReferencesColumn = reference.Column
                };
            })
            .ToArray();

        return new AccessTableSnapshot(tableName, finalColumns);
    }

    private static HashSet<string> GetUniqueColumns(SqliteConnection connection, string tableName)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var listCommand = connection.CreateCommand();
        listCommand.CommandText = $"PRAGMA index_list({QuoteIdentifierForPragma(tableName)});";

        using var listReader = listCommand.ExecuteReader();
        var indexNames = new List<string>();
        while (listReader.Read())
        {
            if (listReader.GetInt32(2) == 1)
                indexNames.Add(listReader.GetString(1));
        }
        listReader.Close();

        foreach (var indexName in indexNames)
        {
            using var infoCommand = connection.CreateCommand();
            infoCommand.CommandText = $"PRAGMA index_info({QuoteIdentifierForPragma(indexName)});";
            using var infoReader = infoCommand.ExecuteReader();
            while (infoReader.Read())
            {
                if (!infoReader.IsDBNull(2))
                    result.Add(infoReader.GetString(2));
            }
        }
        return result;
    }

    private static IReadOnlyList<string> GetTableColumns(SqliteConnection connection, string tableName)
    {
        var columns = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name=$name;";
        command.Parameters.AddWithValue("$name", tableName);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            return columns;

        reader.Close();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = $"PRAGMA table_info({QuoteIdentifierForPragma(tableName)});";
        using var pragmaReader = pragma.ExecuteReader();
        while (pragmaReader.Read())
            columns.Add(pragmaReader.GetString(1));
        return columns;
    }

    private static Dictionary<string, object?> NormalizeRow(
        IReadOnlyDictionary<string, object?> row,
        IReadOnlyList<string> tableColumns)
    {
        var available = tableColumns.ToDictionary(
            column => column,
            column => column,
            StringComparer.OrdinalIgnoreCase);

        var normalized = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in row)
        {
            ValidateIdentifier(item.Key, "column");
            if (!available.TryGetValue(item.Key, out var canonical))
                throw new AccessDatabaseException($"Column '{item.Key}' does not exist in the target table.");
            if (!normalized.TryAdd(canonical, item.Value))
                throw new AccessDatabaseException($"Column '{item.Key}' was supplied more than once.");
            _ = NormalizeValue(item.Value);
        }
        return normalized;
    }

    private static object NormalizeValue(object? value)
    {
        if (value is null)
            return DBNull.Value;
        return value switch
        {
            string text when text.Length <= MaximumTextValueLength => text,
            string => throw new AccessDatabaseException("Text cell exceeds the supported length limit."),
            byte[] bytes when bytes.Length <= MaximumBlobValueBytes => bytes,
            byte[] => throw new AccessDatabaseException("BLOB value exceeds the supported size limit."),
            bool boolean => boolean ? 1L : 0L,
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
            TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
            Guid guid => guid.ToString("D"),
            byte or sbyte or short or ushort or int or uint or long or float or double or decimal => value,
            _ => throw new AccessDatabaseException(
                $"Value type '{value.GetType().FullName}' is not supported by the bounded database API.")
        };
    }

    private static string BuildCreateTableSql(AccessTableDefinition table)
    {
        var clauses = new List<string>();
        foreach (var column in table.Columns)
        {
            var clause = new StringBuilder();
            clause.Append(QuoteIdentifier(column.Name))
                .Append(' ')
                .Append(ToSqlType(column.Type));

            if (column.IsPrimaryKey)
                clause.Append(" PRIMARY KEY");
            if (column.IsAutoIncrement)
                clause.Append(" AUTOINCREMENT");
            if (!column.IsNullable && !column.IsPrimaryKey)
                clause.Append(" NOT NULL");
            if (column.IsUnique && !column.IsPrimaryKey)
                clause.Append(" UNIQUE");
            if (column.Type == AccessFieldType.Boolean)
                clause.Append(" CHECK (")
                    .Append(QuoteIdentifier(column.Name))
                    .Append(" IN (0, 1))");

            if (column.ReferencesTable is not null)
            {
                clause.Append(" REFERENCES ")
                    .Append(QuoteIdentifier(column.ReferencesTable))
                    .Append(" (")
                    .Append(QuoteIdentifier(column.ReferencesColumn!))
                    .Append(") ON DELETE ")
                    .Append(ToSqlReferentialAction(column.OnDelete));
            }

            clauses.Add(clause.ToString());
        }

        return $"CREATE TABLE {QuoteIdentifier(table.Name)} ({string.Join(", ", clauses)});";
    }

    private static string ToSqlType(AccessFieldType type) => type switch
    {
        AccessFieldType.Text => "TEXT",
        AccessFieldType.Integer => "INTEGER",
        AccessFieldType.Real => "REAL",
        AccessFieldType.Decimal => "TEXT",
        AccessFieldType.Boolean => "INTEGER",
        AccessFieldType.DateTime => "TEXT",
        AccessFieldType.Blob => "BLOB",
        _ => throw new AccessDatabaseException($"Unsupported field type: {type}.")
    };

    private static string ToSqlReferentialAction(AccessReferentialAction action) => action switch
    {
        AccessReferentialAction.NoAction => "NO ACTION",
        AccessReferentialAction.Restrict => "RESTRICT",
        AccessReferentialAction.Cascade => "CASCADE",
        AccessReferentialAction.SetNull => "SET NULL",
        AccessReferentialAction.SetDefault => "SET DEFAULT",
        _ => throw new AccessDatabaseException($"Unsupported referential action: {action}.")
    };

    private static void ValidateDefinition(AccessDatabaseDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (string.IsNullOrWhiteSpace(definition.Title)
            || definition.Title.Length > 255
            || definition.Title.Any(char.IsControl))
            throw new AccessDatabaseException("Database title must be non-empty, bounded and free of control characters.");

        ArgumentNullException.ThrowIfNull(definition.Tables);
        if (definition.Tables.Count is < 1 or > MaximumTables)
            throw new AccessDatabaseException($"Database must contain between 1 and {MaximumTables} tables.");

        var tables = new Dictionary<string, AccessTableDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in definition.Tables)
        {
            ArgumentNullException.ThrowIfNull(table);
            ValidateIdentifier(table.Name, "table");
            if (ReservedNames.Contains(table.Name))
                throw new AccessDatabaseException($"Table name '{table.Name}' is reserved.");
            if (!tables.TryAdd(table.Name, table))
                throw new AccessDatabaseException($"Duplicate table name '{table.Name}'.");
            ArgumentNullException.ThrowIfNull(table.Columns);
            if (table.Columns.Count is < 1 or > MaximumColumnsPerTable)
                throw new AccessDatabaseException($"Table '{table.Name}' must contain between 1 and {MaximumColumnsPerTable} columns.");

            var columns = new Dictionary<string, AccessColumnDefinition>(StringComparer.OrdinalIgnoreCase);
            var primaryKeys = 0;
            foreach (var column in table.Columns)
            {
                ArgumentNullException.ThrowIfNull(column);
                ValidateIdentifier(column.Name, "column");
                if (!columns.TryAdd(column.Name, column))
                    throw new AccessDatabaseException($"Duplicate column '{column.Name}' in table '{table.Name}'.");
                if (!Enum.IsDefined(column.Type) || !Enum.IsDefined(column.OnDelete))
                    throw new AccessDatabaseException($"Column '{column.Name}' uses an unsupported type or referential action.");
                if (column.IsPrimaryKey)
                    primaryKeys++;
                if (column.IsAutoIncrement
                    && (!column.IsPrimaryKey || column.Type != AccessFieldType.Integer))
                    throw new AccessDatabaseException("AUTOINCREMENT requires an INTEGER PRIMARY KEY column.");
                if ((column.ReferencesTable is null) != (column.ReferencesColumn is null))
                    throw new AccessDatabaseException("A foreign key must declare both a referenced table and column.");
                if (column.OnDelete == AccessReferentialAction.SetNull && !column.IsNullable)
                    throw new AccessDatabaseException("ON DELETE SET NULL requires a nullable column.");
                if (column.ReferencesTable is not null)
                {
                    ValidateIdentifier(column.ReferencesTable, "referenced table");
                    ValidateIdentifier(column.ReferencesColumn!, "referenced column");
                }
            }
            if (primaryKeys > 1)
                throw new AccessDatabaseException("Only a single-column primary key is supported in this first slice.");
        }

        foreach (var table in tables.Values)
        foreach (var column in table.Columns.Where(item => item.ReferencesTable is not null))
        {
            if (!tables.TryGetValue(column.ReferencesTable!, out var parent))
                throw new AccessDatabaseException($"Referenced table '{column.ReferencesTable}' does not exist.");
            var referencedColumn = parent.Columns.FirstOrDefault(item =>
                string.Equals(item.Name, column.ReferencesColumn, StringComparison.OrdinalIgnoreCase));
            if (referencedColumn is null)
                throw new AccessDatabaseException($"Referenced column '{column.ReferencesColumn}' does not exist.");
            if (!referencedColumn.IsPrimaryKey && !referencedColumn.IsUnique)
                throw new AccessDatabaseException(
                    $"Referenced column '{column.ReferencesColumn}' must be a primary key or unique column.");
        }
    }

    private static void EnsureDatabaseFormat(SqliteConnection connection)
    {
        var applicationId = ExecuteScalarInt(connection, "PRAGMA application_id;");
        var formatVersion = ExecuteScalarInt(connection, "PRAGMA user_version;");
        if (applicationId != ApplicationId || formatVersion != FormatVersion)
            throw new AccessDatabaseException("The file is not a supported Personal Office Suite .posdb database.");
    }

    private static void ConfigureConnection(SqliteConnection connection)
    {
        Execute(connection, null, "PRAGMA foreign_keys=ON;");
        Execute(connection, null, $"PRAGMA busy_timeout={BusyTimeoutSeconds * 1_000};");
    }

    private static SqliteConnection OpenConnection(string path, bool create)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
            Cache = SqliteCacheMode.Private,
            Pooling = false,
            ForeignKeys = true,
            DefaultTimeout = BusyTimeoutSeconds
        };
        var connection = new SqliteConnection(builder.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void InsertMetadata(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string key,
        string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO \"_pos_database_info\" (\"Key\", \"Value\") VALUES ($key, $value);";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private static string? ReadMetadata(SqliteConnection connection, string key)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"Value\" FROM \"_pos_database_info\" WHERE \"Key\"=$key;";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    private static void Execute(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long ExecuteScalarLong(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static int ExecuteScalarInt(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static string QuoteIdentifierForPragma(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string QuoteIdentifier(string value)
    {
        ValidateIdentifier(value, "identifier");
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static void ValidateIdentifier(string value, string kind)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > MaximumIdentifierLength
            || !char.IsLetter(value[0]) && value[0] != '_'
            || value.Any(character => !(char.IsLetterOrDigit(character) || character == '_')))
            throw new AccessDatabaseException(
                $"Invalid {kind} identifier '{value}'. Use 1–{MaximumIdentifierLength} letters, digits or underscores, starting with a letter or underscore.");
    }

    private static string NormalizeDestination(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".posdb", StringComparison.OrdinalIgnoreCase))
            throw new AccessDatabaseException("Destination must use the native .posdb extension. .accdb/.mdb compatibility is not supported.");
        try { return Path.GetFullPath(path); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new AccessDatabaseException("Database destination path is invalid.", exception);
        }
    }

    private static string NormalizeExisting(string path, bool validateExtension = true)
    {
        var fullPath = validateExtension
            ? NormalizeDestination(path)
            : Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new AccessDatabaseException("The database file does not exist.");
        var info = new FileInfo(fullPath);
        if (info.Length is <= 0 || info.Length > MaximumDatabaseBytes)
            throw new AccessDatabaseException($"Database file must be between 1 byte and {MaximumDatabaseBytes} bytes.");
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new AccessDatabaseException("Symbolic-link or reparse-point database files are not supported.");
        return fullPath;
    }

    private static string CreateTemporaryPath(string destination) =>
        Path.Combine(
            Path.GetDirectoryName(destination)!,
            "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp.posdb");

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
