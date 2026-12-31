using System.Security.Cryptography;
using System.Text;
using PersonalOfficeSuite.Storage;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static async Task ExpectAsync<TException>(Func<Task> action, string message)
    where TException : Exception
{
    try { await action(); }
    catch (TException) { return; }
    throw new InvalidOperationException(message);
}

static MemoryStream Stream(string value) => new(Encoding.UTF8.GetBytes(value));

var root = Path.Combine(Path.GetTempPath(), "pos-storage-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var store = new LocalResourceStore(root);
    var firstBytes = Encoding.UTF8.GetBytes("version one");
    var first = await store.PutVersionAsync(
        "workspace-a", "document-1", "word-document", new MemoryStream(firstBytes),
        "report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "user-a", expectedVersion: null, idempotencyKey: "request-create-001");

    Require(first.Version == 1, "A new resource must start at version 1.");
    Require(first.BlobSha256 == Convert.ToHexString(SHA256.HashData(firstBytes)).ToLowerInvariant(),
        "The blob key must equal the lowercase SHA-256 content hash.");

    var duplicate = await store.PutVersionAsync(
        "workspace-a", "document-1", "word-document", Stream("version one"),
        "report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "user-a", expectedVersion: null, idempotencyKey: "request-create-001");
    Require(duplicate.Version == 1, "A retry with the same idempotency key and content must not create another version.");

    await ExpectAsync<IdempotencyConflictException>(
        () => store.PutVersionAsync(
            "workspace-a", "document-1", "word-document", Stream("different content"),
            "report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "user-a", expectedVersion: null, idempotencyKey: "request-create-001"),
        "Reusing an idempotency key with different content must be rejected.");

    var second = await store.PutVersionAsync(
        "workspace-a", "document-1", "word-document", Stream("version two"),
        "report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "user-a", expectedVersion: 1, idempotencyKey: "request-update-002");
    Require(second.Version == 2, "The next successful mutation must increment the resource version.");

    await ExpectAsync<ResourceVersionConflictException>(
        () => store.PutVersionAsync(
            "workspace-a", "document-1", "word-document", Stream("stale update"),
            "report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "user-a", expectedVersion: 1),
        "A stale expected version must not overwrite the latest version.");

    var history = await store.GetVersionsAsync("workspace-a", "document-1");
    Require(history.Count == 2, "Resource history must contain the two committed versions.");
    Require(history[0].BlobSha256 == first.BlobSha256, "Historical version metadata must remain immutable.");

    var latest = await store.ReadVersionAsync("workspace-a", "document-1");
    Require(latest.Version.Version == 2, "ReadLatest must select the current version.");
    Require(Encoding.UTF8.GetString(latest.Content) == "version two", "Latest content must round-trip.");
    var original = await store.ReadVersionAsync("workspace-a", "document-1", version: 1);
    Require(Encoding.UTF8.GetString(original.Content) == "version one", "An older immutable version must remain readable.");

    await ExpectAsync<ResourceNotFoundException>(
        () => store.ReadVersionAsync("workspace-b", "document-1"),
        "Resources must not be visible from another workspace.");

    await ExpectAsync<ResourceStoreException>(
        () => store.PutVersionAsync(
            "workspace-a", "../escape", "word-document", Stream("unsafe"),
            "report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "user-a", expectedVersion: null),
        "Path traversal identifiers must be rejected.");

    await ExpectAsync<ResourceStoreException>(
        () => store.PutVersionAsync(
            "workspace-a", "document-2", "word-document", Stream("unsafe"),
            "../report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "user-a", expectedVersion: null),
        "File names must not contain path segments.");

    var smallStore = new LocalResourceStore(
        Path.Combine(root, "small-limit"),
        new LocalResourceStoreOptions(MaximumBlobBytes: 8));
    await ExpectAsync<ResourceStoreException>(
        () => smallStore.PutVersionAsync(
            "workspace-a", "too-large", "binary", Stream("123456789"),
            "large.bin", "application/octet-stream", "user-a", expectedVersion: null),
        "Configured maximum blob size must be enforced during streaming.");

    var concurrentRoot = Path.Combine(root, "concurrency");
    var concurrentStore = new LocalResourceStore(concurrentRoot);
    var baseline = await concurrentStore.PutVersionAsync(
        "workspace-a", "shared", "binary", Stream("base"),
        "shared.bin", "application/octet-stream", "user-a", expectedVersion: null);

    var attempts = new[]
    {
        concurrentStore.PutVersionAsync(
            "workspace-a", "shared", "binary", Stream("concurrent-a"),
            "shared.bin", "application/octet-stream", "user-a", baseline.Version),
        concurrentStore.PutVersionAsync(
            "workspace-a", "shared", "binary", Stream("concurrent-b"),
            "shared.bin", "application/octet-stream", "user-b", baseline.Version)
    };
    var outcomes = await Task.WhenAll(attempts.Select(async task =>
    {
        try { await task; return "committed"; }
        catch (ResourceVersionConflictException) { return "conflict"; }
    }));
    Require(outcomes.Count(outcome => outcome == "committed") == 1,
        "Exactly one concurrent update using the same expected version may commit.");
    Require(outcomes.Count(outcome => outcome == "conflict") == 1,
        "The losing concurrent update must receive a version conflict.");
    Require((await concurrentStore.GetVersionsAsync("workspace-a", "shared")).Count == 2,
        "Concurrent updates must not create duplicate or skipped version numbers.");

    Console.WriteLine("PASS: content-addressed blobs, immutable version history and read-after-write round-trip.");
    Console.WriteLine("PASS: optimistic concurrency, idempotency, workspace isolation and path/input limits.");
    Console.WriteLine("PASS: two concurrent writers using one expected version produce one commit and one conflict.");
}
finally
{
    try { Directory.Delete(root, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
