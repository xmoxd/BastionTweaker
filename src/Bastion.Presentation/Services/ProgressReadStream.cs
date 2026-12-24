namespace Bastion.Presentation.Services;

/// <summary>
/// Passes reads through to another stream and reports how many bytes have been read, so
/// a large file's encryption can show its progress. It only counts; the bytes are never
/// kept.
/// </summary>
public sealed class ProgressReadStream : Stream
{
    #region Fields
    private readonly Stream inner;
    private readonly Action<long> report;
    private long read;
    #endregion

    #region Properties
    public override bool CanRead
    {
        get
        {
            return true;
        }
    }

    public override bool CanSeek
    {
        get
        {
            return false;
        }
    }

    public override bool CanWrite
    {
        get
        {
            return false;
        }
    }

    public override long Length
    {
        get
        {
            return inner.Length;
        }
    }

    public override long Position
    {
        get
        {
            return read;
        }
        set
        {
            throw new NotSupportedException();
        }
    }
    #endregion

    public ProgressReadStream(Stream inner, Action<long> report)
    {
        this.inner = inner;
        this.report = report;
    }

    #region Override Methods
    public override int Read(byte[] buffer, int offset, int count)
    {
        return Count(inner.Read(buffer, offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        return Count(inner.Read(buffer));
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return Count(await inner.ReadAsync(buffer, cancellationToken));
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return Count(await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken));
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            inner.Dispose();

        base.Dispose(disposing);
    }
    #endregion

    #region Private Methods
    private int Count(int bytes)
    {
        read += bytes;
        report(read);
        return bytes;
    }
    #endregion
}
