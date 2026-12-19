using System.Text.RegularExpressions;
using FindBack.Application.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FindBack.Infrastructure.Storage;

public sealed class StorageOptions
{
    public const string Section = "Storage";
    /// <summary>"Local" for development/single-server. For several servers, implement IImageStorage for an object store.</summary>
    public string Provider { get; set; } = "Local";
    /// <summary>Directory OUTSIDE any web root. Images are served only through the authorised /api/images endpoint.</summary>
    public string LocalRoot { get; set; } = "App_Data/images";
}

/// <summary>
/// Stores images under random, server-generated names (never user-supplied paths) in a directory that is not
/// publicly served. Keys are validated on read/delete to prevent path traversal.
/// </summary>
public sealed partial class LocalFileImageStorage(IOptions<StorageOptions> options, IHostEnvironment env) : IImageStorage
{
    private string Root
    {
        get
        {
            var root = options.Value.LocalRoot;
            return Path.GetFullPath(Path.IsPathRooted(root) ? root : Path.Combine(env.ContentRootPath, root));
        }
    }

    [GeneratedRegex("^[0-9]{6}/[a-f0-9]{32}\\.(jpg|png)$")]
    private static partial Regex KeyPattern();

    public async Task<StoredImage> SaveAsync(byte[] content, string extension, CancellationToken ct)
    {
        if (extension is not (".jpg" or ".png")) throw new ArgumentException("Unsupported extension", nameof(extension));
        var key = $"{DateTime.UtcNow:yyyyMM}/{Guid.NewGuid():N}{extension}";
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, ct);
        return new StoredImage(key, content.LongLength);
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        if (!KeyPattern().IsMatch(storageKey)) return Task.FromResult<Stream?>(null);
        var path = Resolve(storageKey);
        return Task.FromResult<Stream?>(File.Exists(path) ? File.OpenRead(path) : null);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct)
    {
        if (!KeyPattern().IsMatch(storageKey)) return Task.CompletedTask;
        var path = Resolve(storageKey);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private string Resolve(string key)
    {
        var root = Root;
        var full = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid storage key.");
        return full;
    }
}

/// <summary>Default push sender: disabled. In-app notifications remain fully functional.</summary>
public sealed class DisabledPushNotificationSender : IPushNotificationSender
{
    public bool IsEnabled => false;
    public Task SendAsync(Guid userId, string title, string body, CancellationToken ct) => Task.CompletedTask;
}
