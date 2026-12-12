using System.Runtime.InteropServices;
using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace twodog.tests.Windowed;

/// <summary>
/// The stock windowed fixture, started the way consumers' rendering suites start it: on the 2dog test thread.
/// On macOS, AppKit aborts the process when a window server connection is set up off the main thread, so a
/// regression here shows as a crashed test run rather than a failed assertion.
/// </summary>
[Collection<RenderingCollection>]
public class WindowedFixtureTests(Fixture godot)
{
    private const int GwlExStyle = -20;
    private const long WsExAppWindow = 0x00040000L;
    private const uint GwOwner = 4;

    [Fact]
    public void StartsWithAWindowAndRendersFrames()
    {
        Assert.NotEqual("headless", DisplayServer.GetName());
        Assert.True(godot.Tree.Root.Size is { X: > 0, Y: > 0 });
        Assert.Null(godot.Tree.CurrentScene);
        Assert.Empty(godot.Tree.Root.GetChildren());

        for (var frame = 0; frame < 10; frame++)
            godot.Engine.Update();

        Assert.True(Godot.Engine.GetFramesDrawn() > 0);
    }

    [Fact]
    public void OmitsWindowFromWindowsTaskbarWhileKeepingItVisible()
    {
        if (!OperatingSystem.IsWindows()) return;

        var hwnd = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        Assert.NotEqual(0, hwnd);
        Assert.True(IsWindowVisible(hwnd));

        var exStyle = GetWindowLongPtr(hwnd, GwlExStyle);
        Assert.Equal(0, exStyle & WsExAppWindow);

        var owner = GetWindow(hwnd, GwOwner);
        Assert.NotEqual(0, owner);
        Assert.False(IsWindowVisible(owner));
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint hwnd, uint cmd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint hwnd);
}
