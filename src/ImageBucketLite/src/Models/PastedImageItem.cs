using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ImageBucketLite.Models;

public sealed class PastedImageItem : ObservableObject, IDisposable
{
    private const int ThumbnailMaxPixelSize = 320;

    private bool _isHighlighted;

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
        OriginalPixelSize = image.PixelSize;
        Image = CreateThumbnail(image);
        if (!ReferenceEquals(Image, image))
        {
            image.Dispose();
        }

        SourceName = sourceName;
        FilePath = filePath;
        ContentHash = contentHash;
        ReusedExisting = reusedExisting;
        PastedAt = pastedAt;
    }

    public int Sequence { get; }

    public Bitmap Image { get; }

    public PixelSize OriginalPixelSize { get; }

    public string SourceName { get; }

    public string FilePath { get; }

    public string ContentHash { get; }

    public bool ReusedExisting { get; }

    public DateTimeOffset PastedAt { get; }

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set => SetProperty(ref _isHighlighted, value);
    }

    public string Title => $"Image {Sequence:000}";

    public string FileName => Path.GetFileName(FilePath);

    public string DisplayName
    {
        get
        {
            var sourceFileName = Path.GetFileName(SourceName);
            return string.IsNullOrWhiteSpace(sourceFileName) ? FileName : sourceFileName;
        }
    }

    public string Dimensions => $"{OriginalPixelSize.Width} x {OriginalPixelSize.Height}";

    public string PastedAtLabel => PastedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        Image.Dispose();
    }

    private static Bitmap CreateThumbnail(Bitmap image)
    {
        var pixelSize = image.PixelSize;
        var maxPixelSize = Math.Max(pixelSize.Width, pixelSize.Height);
        if (maxPixelSize <= 0 || maxPixelSize <= ThumbnailMaxPixelSize)
        {
            return image;
        }

        var scale = (double)ThumbnailMaxPixelSize / maxPixelSize;
        var thumbnailSize = new PixelSize(
            Math.Max(1, (int)Math.Round(pixelSize.Width * scale)),
            Math.Max(1, (int)Math.Round(pixelSize.Height * scale)));

        return image.CreateScaledBitmap(thumbnailSize, BitmapInterpolationMode.HighQuality);
    }
}
