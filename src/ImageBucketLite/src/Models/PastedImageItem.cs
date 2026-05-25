using System.Globalization;
using System.IO;
using Avalonia.Media.Imaging;

namespace ImageBucketLite.Models;

public sealed class PastedImageItem : IDisposable
{
    public PastedImageItem(
        int sequence,
        Bitmap image,
        string sourceName,
        string filePath,
        string contentHash,
        bool reusedExisting,
        DateTimeOffset pastedAt)
    {
        Sequence = sequence;
        Image = image;
        SourceName = sourceName;
        FilePath = filePath;
        ContentHash = contentHash;
        ReusedExisting = reusedExisting;
        PastedAt = pastedAt;
    }

    public int Sequence { get; }

    public Bitmap Image { get; }

    public string SourceName { get; }

    public string FilePath { get; }

    public string ContentHash { get; }

    public bool ReusedExisting { get; }

    public DateTimeOffset PastedAt { get; }

    public string Title => $"Image {Sequence:000}";

    public string FileName => Path.GetFileName(FilePath);

    public string Dimensions => $"{Image.PixelSize.Width} x {Image.PixelSize.Height}";

    public string PastedAtLabel => PastedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        Image.Dispose();
    }
}
