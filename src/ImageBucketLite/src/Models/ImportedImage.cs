using Avalonia.Media.Imaging;

namespace ImageBucketLite.Models;

public sealed record ImportedImage(
    Bitmap Image,
    string FilePath,
    string SourceName,
    string ContentHash,
    bool ReusedExisting);
