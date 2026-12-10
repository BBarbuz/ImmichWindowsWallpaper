using System.Runtime.InteropServices;

namespace ImmichWindowsWallpaper.Platform;

// Windows Imaging Component (wincodec.h). Kolejność metod musi odpowiadać tablicom vtable; metody, których aplikacja
// nie wywołuje, są tylko zaślepkami zajmującymi miejsce w tablicy (ich sygnatura nie ma znaczenia).
#pragma warning disable CA1711, IDE1006, SA1300 // Nazwy jak w wincodec.h.

internal static class WicGuids
{
    public static readonly Guid ClsidImagingFactory = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
    public static readonly Guid ContainerFormatJpeg = new("19e4a5aa-5662-4fc5-a0c0-1758028e1057");
    public static readonly Guid PixelFormat24bppBgr = new("6fddc324-4e03-4bfe-b185-3d77768dc90c");
}

internal enum WicDecodeOptions
{
    MetadataCacheOnDemand = 0,
}

internal enum WicBitmapEncoderCacheOption
{
    NoCache = 2,
}

internal enum WicBitmapDitherType
{
    None = 0,
}

internal enum WicBitmapPaletteType
{
    Custom = 0,
}

[ComImport]
[Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICImagingFactory
{
    IWICBitmapDecoder CreateDecoderFromFilename([MarshalAs(UnmanagedType.LPWStr)] string fileName, IntPtr vendor, uint desiredAccess, WicDecodeOptions options);

    void CreateDecoderFromStream();

    void CreateDecoderFromFileHandle();

    void CreateComponentInfo();

    void CreateDecoder();

    IWICBitmapEncoder CreateEncoder([In] ref Guid containerFormat, IntPtr vendor);

    void CreatePalette();

    IWICFormatConverter CreateFormatConverter();
}

[ComImport]
[Guid("9edde9e7-8dee-47ea-99df-e6faf2ed44bf")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapDecoder
{
    void QueryCapability();

    void Initialize();

    void GetContainerFormat();

    void GetDecoderInfo();

    void CopyPalette();

    void GetMetadataQueryReader();

    void GetPreview();

    void GetColorContexts();

    void GetThumbnail();

    uint GetFrameCount();

    IWICBitmapSource GetFrame(uint index);
}

[ComImport]
[Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapSource
{
    void GetSize(out uint width, out uint height);
}

[ComImport]
[Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICFormatConverter
{
    void GetSize(out uint width, out uint height);

    void GetPixelFormat();

    void GetResolution();

    void CopyPalette();

    void CopyPixels();

    void Initialize(
        IWICBitmapSource source,
        [In] ref Guid destinationFormat,
        WicBitmapDitherType dither,
        IntPtr palette,
        double alphaThresholdPercent,
        WicBitmapPaletteType paletteTranslate);
}

[ComImport]
[Guid("00000103-a8f2-4877-ba0a-fd2b6645fb94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapEncoder
{
    void Initialize(IntPtr stream, WicBitmapEncoderCacheOption cacheOption);

    void GetContainerFormat();

    void GetEncoderInfo();

    void SetColorContexts();

    void SetPalette();

    void SetThumbnail();

    void SetPreview();

    void CreateNewFrame(out IWICBitmapFrameEncode frame, IntPtr encoderOptions);

    void Commit();
}

[ComImport]
[Guid("00000105-a8f2-4877-ba0a-fd2b6645fb94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapFrameEncode
{
    void Initialize(IntPtr encoderOptions);

    void SetSize(uint width, uint height);

    void SetResolution(double dpiX, double dpiY);

    void SetPixelFormat(ref Guid pixelFormat);

    void SetColorContexts();

    void SetPalette();

    void SetThumbnail();

    void WritePixels();

    void WriteSource(IWICBitmapSource source, IntPtr rect);

    void Commit();
}

internal static partial class ShlwapiInterop
{
    public const uint StgmWrite = 0x00000001;
    public const uint StgmShareExclusive = 0x00000010;
    public const uint StgmCreate = 0x00001000;
    public const uint FileAttributeNormal = 0x00000080;

    [LibraryImport("shlwapi.dll", EntryPoint = "SHCreateStreamOnFileEx", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHCreateStreamOnFileEx(string file, uint mode, uint attributes, [MarshalAs(UnmanagedType.Bool)] bool create, IntPtr template, out IntPtr stream);
}
#pragma warning restore CA1711, IDE1006, SA1300
