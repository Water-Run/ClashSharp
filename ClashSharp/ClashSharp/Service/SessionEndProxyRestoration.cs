using System;
using ClashSharp.ApplicationModel.Diagnostics;

namespace ClashSharp.Service;

/// <summary>Restores the Clash#-owned system proxy when Windows ends the user session.</summary>
/// <remarks>
/// After WM_ENDSESSION Windows terminates the App without its exit path, and it terminates the windowless
/// recovery helper as well, so neither may get to restore the proxy, and the App-owned core stops with the
/// process. The login restore task, registered by default, repairs WinINet at the next sign-in, but only once
/// Windows runs startup tasks, and not at all when the user turned that option off; until then WinINet points
/// at a loopback port that nothing listens on. The restore is the helper's proven-ownership restore: only
/// fields that still hold the values Clash# wrote change, and a later restore by the helper or the login task
/// is a no-op. It honors the exit preference like an ordinary exit.
/// </remarks>
internal static class SessionEndProxyRestoration
{
    /// <summary>Runs on the window thread while Windows waits; never throws.</summary>
    /// <param name="restoreProxyOnExit">Reads the exit preference; a failed read restores, the safe default.</param>
    /// <param name="restoreOwnedProxy">Restores the proxy fields Clash# still owns.</param>
    /// <param name="report">Records a failure; its own failure is ignored.</param>
    /// <returns>True when the restore ran and completed.</returns>
    internal static bool Run(Func<bool> restoreProxyOnExit, Action restoreOwnedProxy, Action<Exception> report)
    {
        ArgumentNullException.ThrowIfNull(restoreProxyOnExit);
        ArgumentNullException.ThrowIfNull(restoreOwnedProxy);
        ArgumentNullException.ThrowIfNull(report);

        bool restore;
        try
        {
            restore = restoreProxyOnExit();
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            restore = true;
        }

        if (!restore)
        {
            return false;
        }

        try
        {
            restoreOwnedProxy();
            return true;
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            try
            {
                report(exception);
            }
            catch (Exception reportFailure) when (!ExceptionGraphClassifier.IsProcessFatal(reportFailure))
            {
                // The session is ending; there is nowhere left to report to.
            }

            return false;
        }
    }
}
