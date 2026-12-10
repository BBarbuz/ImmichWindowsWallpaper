using System.Runtime.InteropServices;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// OFF-4: minimalny dostęp do powiadomień Windows (WinRT <c>Windows.UI.Notifications</c>) przez COM, bez projekcji
/// WinRT (+25 MB do pliku .exe). Interfejsy dziedziczą po IInspectable, więc każdy zaczyna się od jego trzech metod.
/// Kolejność metod musi odpowiadać tablicy vtable z windows.ui.notifications.h i windows.data.xml.dom.h.
/// </summary>
internal static partial class ToastInterop
{
    /// <summary>NotificationSetting.Enabled.</summary>
    public const int SettingEnabled = 0;

    /// <summary>HRESULT_FROM_WIN32(ERROR_NOT_FOUND): Windows nie zna jeszcze ustawień tej aplikacji.</summary>
    private const int ElementNotFound = unchecked((int)0x80070490);

    private static readonly Guid IidXmlDocument = new("F7F3A506-1E87-42D6-BCFB-B8C809FA5494");

    /// <summary>Pokazuje powiadomienie z podanym XML. Rzuca COMException, gdy Windows go nie przyjmie.</summary>
    /// <returns>Ustawienie powiadomień aplikacji (0 = włączone); przy innym wartości nic nie jest pokazywane.</returns>
    public static int Show(string appUserModelId, string toastXml)
    {
        var manager = (IToastNotificationManagerStatics)GetActivationFactory("Windows.UI.Notifications.ToastNotificationManager", typeof(IToastNotificationManagerStatics).GUID);
        var factory = (IToastNotificationFactory)GetActivationFactory("Windows.UI.Notifications.ToastNotification", typeof(IToastNotificationFactory).GUID);
        var xml = ActivateInstance("Windows.Data.Xml.Dom.XmlDocument");
        IntPtr notifierPtr = IntPtr.Zero, toastPtr = IntPtr.Zero, xmlDocPtr = IntPtr.Zero;
        try
        {
            using (var content = new HString(toastXml))
            {
                ((IXmlDocumentIO)Marshal.GetObjectForIUnknown(xml)).LoadXml(content.Handle);
            }

            var iid = IidXmlDocument;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(xml, in iid, out xmlDocPtr));
            toastPtr = factory.CreateToastNotification(xmlDocPtr);

            using (var id = new HString(appUserModelId))
            {
                notifierPtr = manager.CreateToastNotifierWithId(id.Handle);
            }

            var notifier = (IToastNotifier)Marshal.GetObjectForIUnknown(notifierPtr);
            int setting;
            try
            {
                setting = notifier.GetSetting();
            }
            catch (COMException ex) when (ex.HResult == ElementNotFound)
            {
                // Aplikacja, która jeszcze nie pokazała żadnego powiadomienia, nie ma wpisu w ustawieniach Windows:
                // odczyt rzuca ERROR_NOT_FOUND, a Show działa (i dopiero tworzy wpis). Wyłączenie przez użytkownika
                // wymaga wpisu, więc tu powiadomienia są włączone.
                setting = SettingEnabled;
            }

            if (setting == SettingEnabled)
            {
                notifier.Show(toastPtr);
            }

            return setting;
        }
        finally
        {
            Release(notifierPtr);
            Release(toastPtr);
            Release(xmlDocPtr);
            Release(xml);
            Marshal.FinalReleaseComObject(manager);
            Marshal.FinalReleaseComObject(factory);
        }
    }

    private static void Release(IntPtr pointer)
    {
        if (pointer != IntPtr.Zero)
        {
            Marshal.Release(pointer);
        }
    }

    private static object GetActivationFactory(string className, Guid iid)
    {
        using var name = new HString(className);
        Marshal.ThrowExceptionForHR(RoGetActivationFactory(name.Handle, in iid, out var factory));
        try
        {
            return Marshal.GetObjectForIUnknown(factory);
        }
        finally
        {
            Marshal.Release(factory);
        }
    }

    private static IntPtr ActivateInstance(string className)
    {
        using var name = new HString(className);
        Marshal.ThrowExceptionForHR(RoActivateInstance(name.Handle, out var instance));
        return instance;
    }

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(IntPtr activatableClassId, in Guid iid, out IntPtr factory);

    [LibraryImport("combase.dll")]
    private static partial int RoActivateInstance(IntPtr activatableClassId, out IntPtr instance);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(IntPtr hstring);

    /// <summary>HSTRING na czas jednego wywołania.</summary>
    private sealed class HString : IDisposable
    {
        public HString(string value)
        {
            Marshal.ThrowExceptionForHR(WindowsCreateString(value, value.Length, out var handle));
            Handle = handle;
        }

        public IntPtr Handle { get; }

        public void Dispose() => _ = WindowsDeleteString(Handle);
    }
}

[ComImport]
[Guid("50AC103F-D235-4598-BBEF-98FE4D1A3AD4")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IToastNotificationManagerStatics
{
    void GetIids(out int count, out IntPtr iids);

    void GetRuntimeClassName(out IntPtr className);

    void GetTrustLevel(out int trustLevel);

    IntPtr CreateToastNotifier();

    IntPtr CreateToastNotifierWithId(IntPtr applicationId);

    IntPtr GetTemplateContent(int type);
}

[ComImport]
[Guid("75927B93-03F3-41EC-91D3-6E5BAC1B38E7")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IToastNotifier
{
    void GetIids(out int count, out IntPtr iids);

    void GetRuntimeClassName(out IntPtr className);

    void GetTrustLevel(out int trustLevel);

    void Show(IntPtr notification);

    void Hide(IntPtr notification);

    int GetSetting();
}

[ComImport]
[Guid("04124B20-82C6-4229-B109-FD9ED4662B53")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IToastNotificationFactory
{
    void GetIids(out int count, out IntPtr iids);

    void GetRuntimeClassName(out IntPtr className);

    void GetTrustLevel(out int trustLevel);

    IntPtr CreateToastNotification(IntPtr content);
}

[ComImport]
[Guid("6CD0E74E-EE65-4489-9EBF-CA43E87BA637")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IXmlDocumentIO
{
    void GetIids(out int count, out IntPtr iids);

    void GetRuntimeClassName(out IntPtr className);

    void GetTrustLevel(out int trustLevel);

    void LoadXml(IntPtr xml);
}
