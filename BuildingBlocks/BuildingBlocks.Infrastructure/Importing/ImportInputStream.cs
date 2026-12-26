using BuildingBlocks.Abstractions.Errors;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Importing;

// Never disposes the caller's stream. Sequential reads probe one byte beyond the limit.
internal sealed class ImportInputStream(Stream input, long limit, bool seekable, CancellationToken cancellationToken, bool rejectNul = false, bool verifyCrc = false) : Stream
{
    private long _position = seekable ? input.Position : 0;
    private readonly System.IO.Hashing.Crc32? _crc = verifyCrc ? new() : null;
    internal uint Crc32 => _crc?.GetCurrentHashAsUInt32() ?? 0;

    public override bool CanRead => input.CanRead;
    public override bool CanSeek => seekable && input.CanSeek;
    public override bool CanWrite => false;
    public override long Length => CanSeek ? input.Length : throw new NotSupportedException();
    public override long Position
    {
        get => CanSeek ? input.Position : throw new NotSupportedException();
        set => Seek(value, SeekOrigin.Begin);
    }

    private int Allowed(int count)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = limit - _position;
        return remaining >= count ? count : (int)(remaining + 1);
    }

    internal long BytesRead => _position;

    private int Count(int read, ReadOnlySpan<byte> buffer)
    {
        if (read > limit - _position)
            throw new ImportStreamException(ImportErrors.LimitExceeded());
        if (rejectNul && buffer[..read].Contains((byte)0))
            throw new ImportStreamException(ImportErrors.MalformedCsv());
        _crc?.Append(buffer[..read]);
        _position += read;
        return read;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public override int Read(Span<byte> buffer) => Count(input.Read(buffer[..Allowed(buffer.Length)]), buffer);
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var read = await input.ReadAsync(buffer[..Allowed(buffer.Length)], cancellationToken).ConfigureAwait(false);
        return Count(read, buffer.Span);
    }
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
        ReadAsync(buffer.AsMemory(offset, count), token).AsTask();

    public override long Seek(long offset, SeekOrigin origin)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanSeek) throw new NotSupportedException();
        var position = input.Seek(offset, origin);
        if (position > limit) throw new ImportStreamException(ImportErrors.LimitExceeded());
        return _position = position;
    }
    public override void Flush() => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}


// Stream's contract cannot return a Result. Only these explicitly classified input
// rejections cross the parser boundary as exceptions; arbitrary I/O failures are not swallowed.
internal sealed class ImportStreamException(Error error) : IOException(error.Message)
{
    internal Error Error { get; } = error;
}
