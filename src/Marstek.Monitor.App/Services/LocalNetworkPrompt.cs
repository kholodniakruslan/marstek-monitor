using System.Runtime.InteropServices;

namespace Marstek.Monitor.App.Services;

/// <summary>
/// macOS shows the "find devices on your local network" question only when an app browses Bonjour services (the question is raised by mDNSResponder
/// on behalf of the app). Plain UDP to the station never raises it: the packets are just refused. So the app starts a short Bonjour browse once at
/// launch, which makes macOS ask and then remember the answer. The service type must also be listed in NSBonjourServices in Info.plist.
/// </summary>
public static class LocalNetworkPrompt
{
    public const string ServiceType = "_marstek-monitor._tcp";

    private delegate void BrowseReply(IntPtr sdRef, uint flags, uint interfaceIndex, int errorCode, IntPtr serviceName, IntPtr regType, IntPtr replyDomain, IntPtr context);

    [DllImport("libSystem", EntryPoint = "DNSServiceBrowse")]
    private static extern int DNSServiceBrowse(out IntPtr sdRef, uint flags, uint interfaceIndex, [MarshalAs(UnmanagedType.LPStr)] string regType, [MarshalAs(UnmanagedType.LPStr)] string? domain, BrowseReply callback, IntPtr context);

    [DllImport("libSystem", EntryPoint = "DNSServiceRefDeallocate")]
    private static extern void DNSServiceRefDeallocate(IntPtr sdRef);

    private static readonly BrowseReply Ignore = (_, _, _, _, _, _, _, _) => { };

    /// <summary>Starts a browse and drops it after <paramref name="duration"/>. Safe to call on any OS: does nothing except on macOS.</summary>
    public static void Trigger(TimeSpan duration)
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            if (DNSServiceBrowse(out var sd, 0, 0, ServiceType, null, Ignore, IntPtr.Zero) != 0 || sd == IntPtr.Zero) return;
            _ = Task.Delay(duration).ContinueWith(_ => DNSServiceRefDeallocate(sd));
        }
        catch (Exception) { /* the prompt is a courtesy: never break the app over it */ }
    }
}
