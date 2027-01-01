namespace PersonalOfficeSuite.Api;

/// <summary>
/// Replays a small prefix already read from a non-seekable request body, then
/// continues from the original stream without buffering the complete upload.
/// </summary>
public sealed class PrefixReplayStream(
    byte[] prefix,
    Stream source) : Stream
{
    private readonly byte[] prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
    private readonly Stream source = source ?? throw new ArgumentNullException(nameof(source));
    private int offset;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public static async Task<byte[]> ReadPrefixAsync(
        Stream source,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (maximumBytes is < 1 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        }

        var buffer = new byte[maximumBytes];
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await source.ReadAsync(
                buffer.AsMemory(offset, buffer.Length - offset),
                cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            offset += read;
        }

        return buffer.AsSpan(0, offset).ToArray();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (offset < 0 || count < 0 || buffer.Length - offset < count)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        var copied = CopyPrefix(buffer.AsSpan(offset, count));
        return copied > 0 ? copied : source.Read(buffer, offset, count);
    }

    public override int Read(Span<byte> buffer)
    {
        var copied = CopyPrefix(buffer);
        return copied > 0 ? copied : source.Read(buffer);
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        var copied = CopyPrefix(buffer.Span);
        return copied > 0
            ? copied
            : await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
    }

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken)
    {
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override int ReadByte()
    {
        if (offset < prefix.Length)
        {
            return prefix[offset++];
        }

        return source.ReadByte();
    }

    private int CopyPrefix(Span<byte> destination)
    {
        if (destination.IsEmpty || offset >= prefix.Length)
        {
            return 0;
        }

        var count = Math.Min(destination.Length, prefix.Length - offset);
        prefix.AsSpan(offset, count).CopyTo(destination);
        offset += count;
        return count;
    }

    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        // The request body is owned by ASP.NET Core and must not be disposed here.
        base.Dispose(disposing);
    }
}
