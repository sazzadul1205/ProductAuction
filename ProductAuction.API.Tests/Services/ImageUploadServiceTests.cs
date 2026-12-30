using Microsoft.AspNetCore.Hosting;
using Moq;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class ImageUploadServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _uploadsDir;
    private readonly ImageUploadService _service;

    public ImageUploadServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"pa-img-tests-{Guid.NewGuid():N}");
        _uploadsDir = Path.Combine(_tempRoot, "uploads");
        Directory.CreateDirectory(_uploadsDir);

        var env = new Mock<IWebHostEnvironment>();
        env.Setup(e => e.WebRootPath).Returns(_tempRoot);
        _service = new ImageUploadService(env.Object);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public async Task UploadImageAsync_NullOrEmptyFile_ThrowsArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.UploadImageAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.UploadImageAsync(TestFiles.CreateFile("a.jpg", Array.Empty<byte>())));
    }

    [Fact]
    public async Task UploadImageAsync_FileExceeds5Mb_ThrowsArgumentException()
    {
        var oversized = new byte[5 * 1024 * 1024 + 1];
        await Assert.ThrowsAsync<ArgumentException>(() => _service.UploadImageAsync(TestFiles.CreateFile("big.jpg", oversized)));
    }

    [Theory]
    [InlineData("doc.txt")]
    [InlineData("app.exe")]
    [InlineData("anim.gif")]
    public async Task UploadImageAsync_UnsupportedExtension_ThrowsArgumentException(string fileName)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.UploadImageAsync(TestFiles.CreateFile(fileName)));
    }

    [Theory]
    [InlineData("photo.jpg", ".jpg")]
    [InlineData("photo.JPEG", ".jpeg")]
    [InlineData("photo.png", ".png")]
    [InlineData("photo.webp", ".webp")]
    public async Task UploadImageAsync_ValidImage_WritesFileAndReturnsRelativeUrl(string fileName, string expectedExt)
    {
        var bytes = new byte[] { 10, 20, 30, 40 };
        var url = await _service.UploadImageAsync(TestFiles.CreateFile(fileName, bytes));

        Assert.StartsWith("/uploads/", url);
        Assert.EndsWith(expectedExt, url);

        var savedPath = Path.Combine(_uploadsDir, Path.GetFileName(url));
        Assert.True(File.Exists(savedPath));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(savedPath));
    }

    [Fact]
    public async Task DeleteImageAsync_HandlesEmptyMissingAndExistingFiles()
    {
        Assert.False(await _service.DeleteImageAsync(""));
        Assert.False(await _service.DeleteImageAsync(null!));
        Assert.False(await _service.DeleteImageAsync("/uploads/nonexistent.jpg"));

        var uploadedUrl = await _service.UploadImageAsync(TestFiles.CreateFile("del.png", new byte[] { 1, 2, 3 }));
        var savedPath = Path.Combine(_uploadsDir, Path.GetFileName(uploadedUrl));
        Assert.True(File.Exists(savedPath));

        Assert.True(await _service.DeleteImageAsync(uploadedUrl));
        Assert.False(File.Exists(savedPath));
    }

    [Fact]
    public async Task UploadImageAsync_CreatesUploadsDirectoryIfMissing()
    {
        Directory.Delete(_uploadsDir, recursive: true);
        Assert.False(Directory.Exists(_uploadsDir));

        var url = await _service.UploadImageAsync(TestFiles.CreateFile("fresh.png", new byte[] { 1, 2, 3 }));

        Assert.True(Directory.Exists(_uploadsDir));
        Assert.True(File.Exists(Path.Combine(_uploadsDir, Path.GetFileName(url))));
    }
}
