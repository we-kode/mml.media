using Media.Application.Extensions;
using Media.Infrastructure.IO;
using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Library;

public sealed class CoverLoaderTests : IDisposable
{
  private readonly string folder = Directory.CreateTempSubdirectory("mml-covers-").FullName;

  public void Dispose() => Directory.Delete(folder, recursive: true);

  [Fact]
  public async Task Load_ReadsTheFileOnce()
  {
    byte[] cover = [0xFF, 0xD8, 0xFF, 1];
    var fileName = cover.ToFileName();
    using var loader = new CoverLoader(folder);
    await loader.Save(cover, fileName);

    var first = await loader.Load(fileName);
    var second = await loader.Load(fileName);

    Assert.Equal(cover, first);
    Assert.Same(first, second);
  }

  [Fact]
  public async Task Load_DeletedCover_ReturnsNull()
  {
    byte[] cover = [0xFF, 0xD8, 0xFF, 2];
    var fileName = cover.ToFileName();
    using var loader = new CoverLoader(folder);
    await loader.Save(cover, fileName);
    await loader.Load(fileName);

    loader.Delete(fileName);

    Assert.Null(await loader.Load(fileName));
  }
}
