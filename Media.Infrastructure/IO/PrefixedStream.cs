using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Infrastructure.IO;

/// <summary>
/// Reads bytes followed by the content of a stream, which is disposed with this stream.
/// </summary>
/// <param name="prefix">The bytes read first.</param>
/// <param name="content">The seekable stream read afterwards.</param>
public class PrefixedStream(byte[] prefix, Stream content) : Stream
{
  private long position;

  /// <inheritdoc />
  public override bool CanRead => true;

  /// <inheritdoc />
  public override bool CanSeek => true;

  /// <inheritdoc />
  public override bool CanWrite => false;

  /// <inheritdoc />
  public override long Length => prefix.Length + content.Length;

  /// <inheritdoc />
  public override long Position
  {
    get => position;
    set
    {
      position = value;
      content.Position = Math.Max(0, value - prefix.Length);
    }
  }

  /// <inheritdoc />
  public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

  /// <inheritdoc />
  public override int Read(Span<byte> buffer) => Advance(position < prefix.Length ? ReadPrefix(buffer) : content.Read(buffer));

  /// <inheritdoc />
  public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
    ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

  /// <inheritdoc />
  public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
    Advance(position < prefix.Length ? ReadPrefix(buffer.Span) : await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

  /// <inheritdoc />
  public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
  {
    SeekOrigin.Current => position + offset,
    SeekOrigin.End => Length + offset,
    _ => offset,
  };

  /// <inheritdoc />
  public override void Flush()
  {
  }

  /// <inheritdoc />
  public override void SetLength(long value) => throw new NotSupportedException();

  /// <inheritdoc />
  public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

  /// <inheritdoc />
  protected override void Dispose(bool disposing)
  {
    if (disposing)
    {
      content.Dispose();
    }

    base.Dispose(disposing);
  }

  private int ReadPrefix(Span<byte> buffer)
  {
    var count = Math.Min(buffer.Length, prefix.Length - (int)position);
    prefix.AsSpan((int)position, count).CopyTo(buffer);
    return count;
  }

  private int Advance(int read)
  {
    position += read;
    return read;
  }
}
