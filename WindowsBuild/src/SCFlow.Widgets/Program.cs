using System.Runtime.InteropServices;
using Microsoft.Windows.Widgets.Providers;
using WinRT;

namespace SCFlow.Widgets;

internal static class Program
{
    public const string ProviderClsid = "6B0B1F0E-7C55-4B0B-9C3D-5C1F0A7E2D41";

    [MTAThread]
    private static int Main(string[] args)
    {
        if (!args.Contains("-RegisterProcessAsComServer")) return 0;
        ComWrappersSupport.InitializeComWrappers();
        Board.Recover();
        Marshal.ThrowExceptionForHR(CoRegisterClassObject(new Guid(ProviderClsid), new ProviderFactory(), ClsctxLocalServer, RegclsMultipleUse, out uint cookie));
        Board.Empty.WaitOne();
        _ = CoRevokeClassObject(cookie);
        return 0;
    }

    private const uint ClsctxLocalServer = 0x4, RegclsMultipleUse = 0x1;

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject([MarshalAs(UnmanagedType.LPStruct)] Guid clsid,
        [MarshalAs(UnmanagedType.IUnknown)] object factory, uint context, uint flags, out uint cookie);
    [DllImport("ole32.dll")] private static extern int CoRevokeClassObject(uint cookie);
}

[ComImport, ComVisible(false), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("00000001-0000-0000-C000-000000000046")]
internal interface IClassFactory
{
    [PreserveSig] int CreateInstance(IntPtr outer, ref Guid iid, out IntPtr instance);
    [PreserveSig] int LockServer([MarshalAs(UnmanagedType.Bool)] bool doLock);
}

[ComVisible(true)]
internal sealed class ProviderFactory : IClassFactory
{
    private const int NoAggregation = unchecked((int)0x80040110);

    public int CreateInstance(IntPtr outer, ref Guid iid, out IntPtr instance)
    {
        instance = IntPtr.Zero;
        if (outer != IntPtr.Zero) return NoAggregation;
        IntPtr provider = MarshalInspectable<IWidgetProvider>.FromManaged(new WidgetProvider());
        try { return Marshal.QueryInterface(provider, in iid, out instance); }
        finally { Marshal.Release(provider); }
    }

    public int LockServer(bool doLock) => 0;
}
