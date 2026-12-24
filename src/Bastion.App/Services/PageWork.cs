using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Microsoft.UI.Xaml;

namespace Bastion.App.Services;

/// <summary>
/// Ties a <see cref="ViewLifetime"/> to a control: it starts when the control is loaded and
/// stops when it is unloaded, so icon loading and other background work never touch a
/// control that has left the screen.
/// </summary>
public static class PageWork
{
    #region Static Methods
    /// <summary>
    /// <paramref name="shown"/> runs each time the control is loaded, after the lifetime has
    /// started, so work skipped while it was off screen can start then.
    /// </summary>
    public static ViewLifetime Attach(FrameworkElement element, Action shown)
    {
        ViewLifetime lifetime = new ViewLifetime(App.GetService<IUiDispatcher>());

        element.Loaded += (sender, e) =>
        {
            lifetime.Start();
            shown();
        };

        // A control moved within the tree can be unloaded after it was loaded again.
        element.Unloaded += (sender, e) =>
        {
            if (!element.IsLoaded)
                lifetime.Stop();
        };

        return lifetime;
    }
    #endregion
}
