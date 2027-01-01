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

    var manifest = await store.GetMetadataAsync("workspace-a", "document-1");
    Require(manifest.ResourceType == "word-document" && manifest.CurrentVersion == 2,
        "Metadata inspection must return the validated current resource manifest.");
    Require(manifest.Versions.Count == 2 && manifest.WorkspaceId == "workspace-a",
        "The manifest must expose workspace-scoped version history without reading blob contents.");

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

    await ExpectAsync<ResourceStoreException>(
        () => store.PutVersionAsync(
            "workspace-a", "bad-media", "binary", Stream("invalid"),
            "bad.bin", "application/", "user-a", expectedVersion: null),
        "Media types with an empty subtype must be rejected.");

    var symlinkRoot = Path.Combine(root, "symlink-store");
    var symlinkTarget = Path.Combine(root, "symlink-target");
    Directory.CreateDirectory(symlinkTarget);
    var symlinkCreated = false;
    try
    {
        Directory.CreateSymbolicLink(symlinkRoot, symlinkTarget);
        symlinkCreated = true;
    }
    catch (UnauthorizedAccessException) { }
    catch (PlatformNotSupportedException) { }
    catch (IOException) { }

    if (symlinkCreated)
    {
        var rejected = false;
        try { _ = new LocalResourceStore(symlinkRoot); }
        catch (ResourceStoreException) { rejected = true; }
        Require(rejected, "A storage root that is a symbolic link must be rejected.");
    }

    var smallStore = new LocalResourceStore(
        Path.Combine(root, "small-limit"),
        new LocalResourceStoreOptions(MaximumBlobBytes: 8));
    await ExpectAsync<ResourceSizeLimitException>(
        () => smallStore.PutVersionAsync(
            "workspace-a", "too-large", "binary", Stream("123456789"),
            "large.bin", "application/octet-stream", "user-a", expectedVersion: null),
        "Configured maximum blob size must be enforced during streaming.");
    await ExpectAsync<ResourceNotFoundException>(
        () => smallStore.GetMetadataAsync("workspace-a", "too-large"),
        "An over-limit upload must not create a resource manifest.");
    Require(
        !Directory.EnumerateFiles(Path.Combine(root, "small-limit", ".staging")).Any(),
        "A rejected over-limit upload must remove its staging file.");

    var nestedLinkStoreRoot = Path.Combine(root, "nested-symlink-store");
    var nestedLinkStore = new LocalResourceStore(nestedLinkStoreRoot);
    var resourceParent = Path.Combine(
        nestedLinkStoreRoot, "workspaces", "workspace-a", "resources");
    Directory.CreateDirectory(resourceParent);
    var outsideResourceDirectory = Path.Combine(root, "outside-resource");
    Directory.CreateDirectory(outsideResourceDirectory);
    var nestedLinkPath = Path.Combine(resourceParent, "linked-resource");
    var nestedLinkCreated = false;
    try
    {
        Directory.CreateSymbolicLink(nestedLinkPath, outsideResourceDirectory);
        nestedLinkCreated = true;
    }
    catch (UnauthorizedAccessException) { }
    catch (PlatformNotSupportedException) { }
    catch (IOException) { }

    if (nestedLinkCreated)
    {
        await ExpectAsync<ResourceStoreException>(
            () => nestedLinkStore.PutVersionAsync(
                "workspace-a", "linked-resource", "binary", Stream("must not escape"),
                "link.bin", "application/octet-stream", "user-a", expectedVersion: null),
            "A resource directory that resolves through a symbolic link must be rejected.");
    }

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

    var replayAfterNewVersion = await store.PutVersionAsync(
        "workspace-a", "document-1", "word-document", Stream("version one"),
        "report.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "user-a", expectedVersion: null, idempotencyKey: "request-create-001");
    Require(replayAfterNewVersion.Version == 1,
        "An idempotent retry must resolve to the original version even after later versions have been committed.");

    await ExpectAsync<ResourceStoreException>(
        () => store.PutVersionAsync(
            "workspace-a", "document-1", "binary", Stream("wrong type"),
            "report.bin", "application/octet-stream", "user-a", expectedVersion: 2),
        "Resource type must not change after the first committed version.");

    var limitedRoot = Path.Combine(root, "history-limit");
    var limitedStore = new LocalResourceStore(
        limitedRoot,
        new LocalResourceStoreOptions(MaximumVersionsPerResource: 1));
    await limitedStore.PutVersionAsync(
        "workspace-a", "limited", "binary", Stream("original"),
        "limited.bin", "application/octet-stream", "user-a", expectedVersion: null);
    await ExpectAsync<ResourceStoreException>(
        () => limitedStore.PutVersionAsync(
            "workspace-a", "limited", "binary", Stream("overflow"),
            "limited.bin", "application/octet-stream", "user-a", expectedVersion: 1),
        "Configured resource history limit must reject further versions.");
    Require((await limitedStore.GetVersionsAsync("workspace-a", "limited")).Count == 1,
        "Rejected history-limit updates must leave the existing manifest unchanged.");

    var tamperedStore = new LocalResourceStore(Path.Combine(root, "tamper"));
    var tamperedBytes = Encoding.UTF8.GetBytes("immutable payload");
    var tamperedVersion = await tamperedStore.PutVersionAsync(
        "workspace-a", "tamper-me", "binary", new MemoryStream(tamperedBytes),
        "payload.bin", "application/octet-stream", "user-a", expectedVersion: null);
    var blobPath = Path.Combine(
        root, "tamper", "blobs", "sha256",
        tamperedVersion.BlobSha256[..2], tamperedVersion.BlobSha256);
    await File.WriteAllTextAsync(blobPath, "altered payload!!");
    await ExpectAsync<ResourceIntegrityException>(
        () => tamperedStore.ReadVersionAsync("workspace-a", "tamper-me"),
        "A blob modified after storage must fail SHA-256 verification.");

    var corruptMetadataStore = new LocalResourceStore(Path.Combine(root, "corrupt-metadata"));
    await corruptMetadataStore.PutVersionAsync(
        "workspace-a", "bad-manifest", "binary", Stream("valid"),
        "valid.bin", "application/octet-stream", "user-a", expectedVersion: null);
    var metadataPath = Path.Combine(
        root, "corrupt-metadata", "workspaces", "workspace-a",
        "resources", "bad-manifest", "resource.json");
    var validMetadata = await File.ReadAllTextAsync(metadataPath);
    await File.WriteAllTextAsync(metadataPath, validMetadata.Replace(
        "\"resourceType\":\"binary\"",
        "\"resourceType\": null",
        StringComparison.Ordinal));
    await ExpectAsync<ResourceIntegrityException>(
        () => corruptMetadataStore.ReadVersionAsync("workspace-a", "bad-manifest"),
        "Malformed or null resource metadata must fail closed with a storage integrity error.");

    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        await ExpectAsync<OperationCanceledException>(
            () => store.PutVersionAsync(
                "workspace-a", "cancelled", "binary", Stream("never commit"),
                "cancel.bin", "application/octet-stream", "user-a",
                expectedVersion: null, cancellationToken: cancelled.Token),
            "Cancelled writes must propagate cancellation.");
    }
    Require(!Directory.EnumerateFiles(Path.Combine(root, ".staging")).Any(),
        "Cancelled staging writes must remove temporary upload files.");

    Console.WriteLine("PASS: content-addressed blobs, immutable version history, manifest inspection and read-after-write round-trip.");
    Console.WriteLine("PASS: optimistic concurrency, idempotency, workspace isolation and path/input limits.");
    Console.WriteLine("PASS: two concurrent writers using one expected version produce one commit and one conflict.");
    Console.WriteLine("PASS: history limits, immutable resource type, post-version idempotent retries and cancellation cleanup.");
    Console.WriteLine("PASS: over-limit uploads use a typed 413 error, create no manifest and remove staging bytes.");
    Console.WriteLine("PASS: tampered blob and malformed metadata are rejected by integrity verification.");
}
finally
{
    try { Directory.Delete(root, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}
