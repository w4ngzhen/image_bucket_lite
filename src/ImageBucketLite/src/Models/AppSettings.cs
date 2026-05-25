namespace ImageBucketLite.Models;

public sealed record AppSettings(
    LocalBucketLocationMode LocalBucketLocationMode,
    string CustomBucketDirectory)
{
    public static AppSettings Default { get; } = new(
        LocalBucketLocationMode.SystemTemp,
        string.Empty);
}
