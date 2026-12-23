using System.Runtime.InteropServices;

namespace Marstek.Monitor.App.Platform;

public sealed record MacMenuEntry(int Tag, string Title, bool Enabled, bool Separator = false);

/// <summary>
/// A native macOS menu bar item with variable width, so text like "74% · 144 W" fits.
/// Avalonia's TrayIcon squeezes any image into a square slot and has no text API (checked on 12.2.2, 2026-12-23).
/// All calls must run on the main (UI) thread.
/// </summary>
public sealed class MacStatusItem : IDisposable
{
    private delegate void ActionImp(IntPtr self, IntPtr sel, IntPtr sender);

    private static readonly ActionImp ActionDelegate = OnAction;
    private static readonly ActionImp StatusActionDelegate = OnStatusAction;      // static: must stay alive for the runtime's lifetime
    private static IntPtr _targetClass;
    private static event Action<int>? Clicked;
    private static event Action<bool>? StatusClicked; // true = secondary click (right button or control-click)

    private readonly IntPtr _statusItem;
    private readonly IntPtr _button;
    private readonly IntPtr _menu;
    private readonly IntPtr _target;
    private readonly Action<int> _onClick;

    public event Action? PrimaryClick;

    public MacStatusItem(IReadOnlyList<MacMenuEntry> entries, Action<int> onMenuClick)
    {
        _onClick = onMenuClick;
        EnsureTargetClass();
        _target = ObjC.Send(ObjC.Send(_targetClass, ObjC.Sel("alloc")), ObjC.Sel("init"));

        var bar = ObjC.Send(ObjC.Cls("NSStatusBar"), ObjC.Sel("systemStatusBar"));
        _statusItem = ObjC.Send(bar, ObjC.Sel("statusItemWithLength:"), -1.0); // NSVariableStatusItemLength
        ObjC.Send(_statusItem, ObjC.Sel("retain"));
        _button = ObjC.Send(_statusItem, ObjC.Sel("button"));

        _menu = ObjC.Send(ObjC.Send(ObjC.Cls("NSMenu"), ObjC.Sel("alloc")), ObjC.Sel("init"));
        ObjC.Send(_menu, ObjC.Sel("setAutoenablesItems:"), false);
        foreach (var e in entries) AddItem(e);
        // No permanent menu: a primary click raises PrimaryClick, a secondary click pops the menu up.
        ObjC.Send(_button, ObjC.Sel("setTarget:"), _target);
        ObjC.Send(_button, ObjC.Sel("setAction:"), ObjC.Sel("statusAction:"));
        ObjC.Send(_button, ObjC.Sel("sendActionOn:"), 4L | 16L); // left mouse up | right mouse up

        // monospaced digits so the text does not jitter on every update
        var font = ObjC.Send(ObjC.Cls("NSFont"), ObjC.Sel("monospacedDigitSystemFontOfSize:weight:"), 13.0, 0.23);
        if (font != IntPtr.Zero) ObjC.Send(_button, ObjC.Sel("setFont:"), font);

        Clicked += HandleClick;
        StatusClicked += HandleStatusClick;
    }

    public void SetTitle(string text) => ObjC.Send(_button, ObjC.Sel("setTitle:"), ObjC.NSString(text));

    public void SetToolTip(string text) => ObjC.Send(_button, ObjC.Sel("setToolTip:"), ObjC.NSString(text));

    /// <summary>Sets an SF Symbol (template image, follows light and dark menu bars). Empty name removes the image.</summary>
    public void SetSymbol(string? symbolName, string description)
    {
        if (string.IsNullOrEmpty(symbolName))
        {
            ObjC.Send(_button, ObjC.Sel("setImage:"), IntPtr.Zero);
            return;
        }
        var image = ObjC.Send(ObjC.Cls("NSImage"), ObjC.Sel("imageWithSystemSymbolName:accessibilityDescription:"),
            ObjC.NSString(symbolName), ObjC.NSString(description));
        ObjC.Send(_button, ObjC.Sel("setImage:"), image);
        ObjC.Send(_button, ObjC.Sel("setImagePosition:"), 2L); // NSImageLeft
    }

    public void SetItemTitle(int tag, string title, bool? enabled = null)
    {
        var item = ObjC.Send(_menu, ObjC.Sel("itemWithTag:"), (long)tag);
        if (item == IntPtr.Zero) return;
        ObjC.Send(item, ObjC.Sel("setTitle:"), ObjC.NSString(title));
        if (enabled is { } en) ObjC.Send(item, ObjC.Sel("setEnabled:"), en);
    }

    private void AddItem(MacMenuEntry e)
    {
        IntPtr item;
        if (e.Separator)
        {
            item = ObjC.Send(ObjC.Cls("NSMenuItem"), ObjC.Sel("separatorItem"));
        }
        else
        {
            item = ObjC.Send(ObjC.Send(ObjC.Cls("NSMenuItem"), ObjC.Sel("alloc")),
                ObjC.Sel("initWithTitle:action:keyEquivalent:"),
                ObjC.NSString(e.Title), ObjC.Sel("menuAction:"), ObjC.NSString(""));
            ObjC.Send(item, ObjC.Sel("setTarget:"), _target);
            ObjC.Send(item, ObjC.Sel("setTag:"), (long)e.Tag);
            ObjC.Send(item, ObjC.Sel("setEnabled:"), e.Enabled);
        }
        ObjC.Send(_menu, ObjC.Sel("addItem:"), item);
    }

    private void HandleClick(int tag) => _onClick(tag);

    private void HandleStatusClick(bool secondary)
    {
        if (!secondary) { PrimaryClick?.Invoke(); return; }
        ObjC.Send(_statusItem, ObjC.Sel("setMenu:"), _menu);
        ObjC.Send(_button, ObjC.Sel("performClick:"), IntPtr.Zero);
        ObjC.Send(_statusItem, ObjC.Sel("setMenu:"), IntPtr.Zero);
    }

    private static void OnStatusAction(IntPtr self, IntPtr sel, IntPtr sender)
    {
        var app = ObjC.Send(ObjC.Cls("NSApplication"), ObjC.Sel("sharedApplication"));
        var ev = ObjC.Send(app, ObjC.Sel("currentEvent"));
        var type = ev == IntPtr.Zero ? 0 : ObjC.SendLong(ev, ObjC.Sel("type"));
        var flags = ev == IntPtr.Zero ? 0 : ObjC.SendLong(ev, ObjC.Sel("modifierFlags"));
        var secondary = type == 4 /* NSEventTypeRightMouseUp */ || (flags & (1L << 18)) != 0 /* control key */;
        StatusClicked?.Invoke(secondary);
    }

    private static void OnAction(IntPtr self, IntPtr sel, IntPtr sender)
        => Clicked?.Invoke((int)ObjC.SendLong(sender, ObjC.Sel("tag")));

    private static void EnsureTargetClass()
    {
        if (_targetClass != IntPtr.Zero) return;
        var cls = ObjC.objc_allocateClassPair(ObjC.Cls("NSObject"), "MarstekMenuTarget", IntPtr.Zero);
        ObjC.class_addMethod(cls, ObjC.Sel("menuAction:"), Marshal.GetFunctionPointerForDelegate(ActionDelegate), "v@:@");
        ObjC.class_addMethod(cls, ObjC.Sel("statusAction:"), Marshal.GetFunctionPointerForDelegate(StatusActionDelegate), "v@:@");
        ObjC.objc_registerClassPair(cls);
        _targetClass = cls;
    }

    public void Dispose()
    {
        Clicked -= HandleClick;
        StatusClicked -= HandleStatusClick;
        var bar = ObjC.Send(ObjC.Cls("NSStatusBar"), ObjC.Sel("systemStatusBar"));
        ObjC.Send(bar, ObjC.Sel("removeStatusItem:"), _statusItem);
    }
}
