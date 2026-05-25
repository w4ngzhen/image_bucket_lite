# ImageBucketLite

Avalonia desktop starter project with a small MVVM layout.

## Stack

- .NET 10
- Avalonia 12
- CommunityToolkit.Mvvm
- Central package management

## Structure

```text
src/ImageBucketLite/
  ImageBucketLite.csproj
  app.manifest
  src/
    Models/        Domain models
    Services/      App services and data providers
    Styles/        Shared Avalonia styles
    ViewModels/    MVVM view models
    Views/         Avalonia windows and views
```

## Run

```bash
dotnet restore
dotnet build
dotnet run --project src/ImageBucketLite/ImageBucketLite.csproj
```

## Config

Settings are stored as JSON:

- macOS: `~/Library/Application Support/ImageBucketLite/settings.json`
- Windows: `%APPDATA%\ImageBucketLite\settings.json`
- Linux: `$XDG_CONFIG_HOME/imagebucket-lite/settings.json`, or `~/.config/imagebucket-lite/settings.json`
