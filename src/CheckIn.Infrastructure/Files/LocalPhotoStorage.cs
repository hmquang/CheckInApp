using CheckIn.Application;
using CheckIn.Domain;

namespace CheckIn.Infrastructure.Files;

public sealed class LocalPhotoStorage : IPhotoStorage
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private readonly string _root;

    public LocalPhotoStorage(string root) => Directory.CreateDirectory(_root = root);

    public async Task<string> SaveAsync(Stream content)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer);
        if (buffer.Length > MaxBytes) throw new DomainException("Ảnh quá lớn (tối đa 8 MB).");
        var b = buffer.ToArray();
        // Kiểm tra nội dung thật của file, không tin vào tên hay Content-Type
        var ext = b is [0xFF, 0xD8, 0xFF, ..] ? ".jpg"
            : b is [0x89, 0x50, 0x4E, 0x47, ..] ? ".png"
            : throw new DomainException("Chỉ nhận ảnh JPG hoặc PNG.");
        var name = Guid.NewGuid().ToString("N") + ext;
        await File.WriteAllBytesAsync(Path.Combine(_root, name), b);
        return name;
    }

    public (Stream Content, string ContentType)? Open(string name)
    {
        var path = Path.Combine(_root, Path.GetFileName(name));
        if (!File.Exists(path)) return null;
        return (File.OpenRead(path), name.EndsWith(".png") ? "image/png" : "image/jpeg");
    }

    public void Delete(string name) => File.Delete(Path.Combine(_root, Path.GetFileName(name)));
}
