using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using ImageBucketLite.ViewModels;

namespace ImageBucketLite;

public sealed class ViewLocator : IDataTemplate
{
    public Control Build(object? data)
    {
        if (data is null)
        {
            return new TextBlock { Text = "No view model provided." };
        }

        var viewName = data.GetType().FullName?.Replace("ViewModel", "View", StringComparison.Ordinal);
        var viewType = viewName is null ? null : Type.GetType(viewName);

        if (viewType is null)
        {
            return new TextBlock { Text = $"View not found: {viewName}" };
        }

        return (Control)Activator.CreateInstance(viewType)!;
    }

    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }
}
