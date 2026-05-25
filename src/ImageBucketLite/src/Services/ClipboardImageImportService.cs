using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using ImageBucketLite.Models;

namespace ImageBucketLite.Services;

public sealed class ClipboardImageImportService
{
    public static readonly IReadOnlySet<string> SupportedImageExtensions = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".webp",
        ".gif",
        ".bmp"
    };

    private static readonly BinaryImageFormat[] BinaryFormatPriority =
    [
        new("png", ".png", ["image/png", "PNG", "public.png", "com.apple.png"], IsPng),
        new("jpeg", ".jpg", ["image/jpeg", "JPEG", "JPG", "JFIF", "public.jpeg"], IsJpeg),
        new("webp", ".webp", ["image/webp", "WEBP", "public.webp", "org.webmproject.webp"], IsWebp),
        new("gif", ".gif", ["image/gif", "GIF", "public.gif"], IsGif),
        new("bmp", ".bmp", ["image/bmp", "image/x-bmp", "BMP", "public.bmp"], IsBmp)
    ];

    public async Task<ClipboardImageImportResult> ImportAsync(IClipboard clipboard, string bucketDirectory)
    {
        Directory.CreateDirectory(bucketDirectory);

        var localImage = await TryImportLocalImageAsync(clipboard, bucketDirectory);
        if (localImage.Image is not null)
        {
            return ClipboardImageImportResult.Imported(localImage.Image);
        }

        var binaryImage = await TryImportBinaryImageAsync(clipboard, bucketDirectory);
        if (binaryImage.Image is not null)
        {
            return ClipboardImageImportResult.Imported(binaryImage.Image);
        }

        return localImage.HasClipboardData || binaryImage.HasClipboardData
            ? ClipboardImageImportResult.UnsupportedData()
            : ClipboardImageImportResult.Empty();
    }

    private static async Task<ImageImportAttempt> TryImportLocalImageAsync(IClipboard clipboard, string bucketDirectory)
    {
        var hasClipboardData = false;
        var files = await clipboard.TryGetFilesAsync();
        if (files is not null)
        {
            var fileItems = files.ToList();
            hasClipboardData = fileItems.Count > 0;
            try
            {
                foreach (var file in fileItems.OfType<IStorageFile>())
                {
                    var localPath = file.Path?.IsFile == true ? file.Path.LocalPath : null;
                    if (IsSupportedImagePath(localPath) && File.Exists(localPath))
                    {
                        return new ImageImportAttempt(ImportLocalFile(localPath, bucketDirectory), HasClipboardData: true);
                    }

                    if (SupportedImageExtensions.Contains(Path.GetExtension(file.Name)))
                    {
                        await using var stream = await file.OpenReadAsync();
                        var bytes = await ReadAllBytesAsync(stream);
                        var binaryFormat = DetectBinaryFormat(bytes, Path.GetExtension(file.Name));
                        if (binaryFormat is not null)
                        {
                            return new ImageImportAttempt(
                                ImportBinaryBytes(bytes, binaryFormat, bucketDirectory, file.Name),
                                HasClipboardData: true);
                        }
                    }
                }
            }
            finally
            {
                foreach (var file in fileItems)
                {
                    file.Dispose();
                }
            }
        }

        var text = await clipboard.TryGetTextAsync();
        if (!string.IsNullOrWhiteSpace(text))
        {
            hasClipboardData = true;
        }

        foreach (var candidatePath in EnumerateLocalPathCandidates(text))
        {
            if (IsSupportedImagePath(candidatePath) && File.Exists(candidatePath))
            {
                return new ImageImportAttempt(ImportLocalFile(candidatePath, bucketDirectory), HasClipboardData: true);
            }
        }

        return new ImageImportAttempt(null, hasClipboardData);
    }

    private static async Task<ImageImportAttempt> TryImportBinaryImageAsync(IClipboard clipboard, string bucketDirectory)
    {
        var hasClipboardData = false;
        using var dataTransfer = await clipboard.TryGetDataAsync();
        if (dataTransfer is not null)
        {
            hasClipboardData = dataTransfer.Items.Any(item => item.Formats.Any());
            foreach (var binaryFormat in BinaryFormatPriority)
            {
                var bytes = await TryGetFormatBytesAsync(dataTransfer, binaryFormat);
                if (bytes is not null && binaryFormat.Matches(bytes))
                {
                    return new ImageImportAttempt(
                        ImportBinaryBytes(bytes, binaryFormat, bucketDirectory, $"Clipboard {binaryFormat.Name}"),
                        HasClipboardData: true);
                }
            }
        }

        var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null)
        {
            return new ImageImportAttempt(null, hasClipboardData);
        }

        await using var stream = new MemoryStream();
        bitmap.Save(stream);
        bitmap.Dispose();

        var pngBytes = stream.ToArray();
        return new ImageImportAttempt(
            ImportBinaryBytes(pngBytes, BinaryFormatPriority[0], bucketDirectory, "Clipboard bitmap"),
            HasClipboardData: true);
    }

    private static ImportedImage ImportLocalFile(string sourcePath, string bucketDirectory)
    {
        var contentHash = ComputeFileHash(sourcePath);
        var existingPath = FindExistingImageByHash(bucketDirectory, contentHash);
        if (existingPath is not null)
        {
            return CreateImportedImage(existingPath, sourcePath, contentHash, reusedExisting: true);
        }

        var destinationPath = GetAvailableCopyPath(bucketDirectory, sourcePath);
        File.Copy(sourcePath, destinationPath);

        return CreateImportedImage(destinationPath, sourcePath, contentHash, reusedExisting: false);
    }

    private static ImportedImage ImportBinaryBytes(
        byte[] bytes,
        BinaryImageFormat binaryFormat,
        string bucketDirectory,
        string sourceName)
    {
        var contentHash = ComputeBytesHash(bytes);
        var existingPath = FindExistingImageByHash(bucketDirectory, contentHash);
        if (existingPath is not null)
        {
            return CreateImportedImage(existingPath, sourceName, contentHash, reusedExisting: true);
        }

        var destinationPath = Path.Combine(bucketDirectory, $"{contentHash}{binaryFormat.Extension}");
        if (File.Exists(destinationPath))
        {
            destinationPath = GetAvailableHashPath(bucketDirectory, contentHash, binaryFormat.Extension);
        }

        File.WriteAllBytes(destinationPath, bytes);
        return CreateImportedImage(destinationPath, sourceName, contentHash, reusedExisting: false);
    }

    private static ImportedImage CreateImportedImage(
        string filePath,
        string sourceName,
        string contentHash,
        bool reusedExisting)
    {
        return new ImportedImage(
            new Bitmap(filePath),
            filePath,
            sourceName,
            contentHash,
            reusedExisting);
    }

    private static async Task<byte[]?> TryGetFormatBytesAsync(
        IAsyncDataTransfer dataTransfer,
        BinaryImageFormat binaryFormat)
    {
        foreach (var item in dataTransfer.Items)
        {
            foreach (var format in item.Formats)
            {
                if (!binaryFormat.Identifiers.Contains(format.Identifier))
                {
                    continue;
                }

                var value = await item.TryGetRawAsync(format);
                if (value is byte[] bytes)
                {
                    return bytes;
                }

                if (value is Stream stream)
                {
                    return await ReadAllBytesAsync(stream);
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> EnumerateLocalPathCandidates(string? clipboardText)
    {
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            yield break;
        }

        var lines = clipboardText
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => value.Trim('"', '\''));

        foreach (var line in lines)
        {
            if (Uri.TryCreate(line, UriKind.Absolute, out var uri) && uri.IsFile)
            {
                yield return uri.LocalPath;
                continue;
            }

            yield return line;
        }
    }

    private static BinaryImageFormat? DetectBinaryFormat(byte[] bytes, string extension)
    {
        return BinaryFormatPriority.FirstOrDefault(format =>
            format.Matches(bytes) ||
            string.Equals(format.Extension, extension, StringComparison.OrdinalIgnoreCase) ||
            format.Extension == ".jpg" && string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSupportedImagePath(string? path)
    {
        return !string.IsNullOrWhiteSpace(path) && SupportedImageExtensions.Contains(Path.GetExtension(path));
    }

    private static string? FindExistingImageByHash(string bucketDirectory, string contentHash)
    {
        if (!Directory.Exists(bucketDirectory))
        {
            return null;
        }

        foreach (var filePath in Directory.EnumerateFiles(bucketDirectory))
        {
            if (!SupportedImageExtensions.Contains(Path.GetExtension(filePath)))
            {
                continue;
            }

            try
            {
                if (string.Equals(ComputeFileHash(filePath), contentHash, StringComparison.OrdinalIgnoreCase))
                {
                    return filePath;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private static string GetAvailableCopyPath(string bucketDirectory, string sourcePath)
    {
        var sourceName = Path.GetFileNameWithoutExtension(sourcePath);
        var extension = Path.GetExtension(sourcePath);
        var destinationPath = Path.Combine(bucketDirectory, $"{sourceName} (copy){extension}");
        var index = 2;

        while (File.Exists(destinationPath))
        {
            destinationPath = Path.Combine(bucketDirectory, $"{sourceName} (copy {index}){extension}");
            index++;
        }

        return destinationPath;
    }

    private static string GetAvailableHashPath(string bucketDirectory, string contentHash, string extension)
    {
        var index = 2;
        var destinationPath = Path.Combine(bucketDirectory, $"{contentHash}-{index}{extension}");

        while (File.Exists(destinationPath))
        {
            index++;
            destinationPath = Path.Combine(bucketDirectory, $"{contentHash}-{index}{extension}");
        }

        return destinationPath;
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream)
    {
        await using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream);
        return memoryStream.ToArray();
    }

    private static string ComputeFileHash(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return ComputeHash(stream);
    }

    private static string ComputeBytesHash(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return ComputeHash(stream);
    }

    private static string ComputeHash(Stream stream)
    {
        var hash = MD5.HashData(stream);
        return Convert.ToHexString(hash).ToLower(CultureInfo.InvariantCulture);
    }

    private static bool IsPng(byte[] bytes)
    {
        return bytes.Length >= 8 &&
            bytes[0] == 0x89 &&
            bytes[1] == 0x50 &&
            bytes[2] == 0x4E &&
            bytes[3] == 0x47 &&
            bytes[4] == 0x0D &&
            bytes[5] == 0x0A &&
            bytes[6] == 0x1A &&
            bytes[7] == 0x0A;
    }

    private static bool IsJpeg(byte[] bytes)
    {
        return bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
    }

    private static bool IsWebp(byte[] bytes)
    {
        return bytes.Length >= 12 &&
            bytes[0] == 0x52 &&
            bytes[1] == 0x49 &&
            bytes[2] == 0x46 &&
            bytes[3] == 0x46 &&
            bytes[8] == 0x57 &&
            bytes[9] == 0x45 &&
            bytes[10] == 0x42 &&
            bytes[11] == 0x50;
    }

    private static bool IsGif(byte[] bytes)
    {
        return bytes.Length >= 6 &&
            bytes[0] == 0x47 &&
            bytes[1] == 0x49 &&
            bytes[2] == 0x46 &&
            bytes[3] == 0x38 &&
            (bytes[4] == 0x37 || bytes[4] == 0x39) &&
            bytes[5] == 0x61;
    }

    private static bool IsBmp(byte[] bytes)
    {
        return bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4D;
    }

    private sealed record BinaryImageFormat(
        string Name,
        string Extension,
        IReadOnlySet<string> Identifiers,
        Func<byte[], bool> Matches)
    {
        public BinaryImageFormat(
            string name,
            string extension,
            IEnumerable<string> identifiers,
            Func<byte[], bool> matches)
            : this(
                name,
                extension,
                new HashSet<string>(identifiers, StringComparer.OrdinalIgnoreCase),
                matches)
        {
        }
    }

    private sealed record ImageImportAttempt(
        ImportedImage? Image,
        bool HasClipboardData);
}

public enum ClipboardImageImportStatus
{
    Imported,
    Empty,
    UnsupportedData
}

public sealed record ClipboardImageImportResult(
    ImportedImage? Image,
    ClipboardImageImportStatus Status)
{
    public static ClipboardImageImportResult Imported(ImportedImage image)
    {
        return new ClipboardImageImportResult(image, ClipboardImageImportStatus.Imported);
    }

    public static ClipboardImageImportResult Empty()
    {
        return new ClipboardImageImportResult(null, ClipboardImageImportStatus.Empty);
    }

    public static ClipboardImageImportResult UnsupportedData()
    {
        return new ClipboardImageImportResult(null, ClipboardImageImportStatus.UnsupportedData);
    }
}
