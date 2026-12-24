using Bastion.Presentation.Interfaces;
using Microsoft.Windows.ApplicationModel.Resources;

namespace Bastion.App.Services;

/// <summary>
/// Reads strings from Strings/&lt;language&gt;/Resources.resw through the Windows App SDK
/// resource loader.
/// </summary>
public sealed class ResourceLoaderStrings : ILocalizedStrings
{
    #region Fields
    private readonly ResourceLoader resourceLoader;
    #endregion

    public ResourceLoaderStrings()
    {
        resourceLoader = new ResourceLoader();
    }

    #region Public Methods
    public string GetString(string key)
    {
        string value = resourceLoader.GetString(key);

        if (string.IsNullOrEmpty(value))
            return key;

        return value;
    }
    #endregion
}
