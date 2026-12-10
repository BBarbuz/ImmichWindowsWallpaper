using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// DL-2: konwersja do JPEG dekoderami wbudowanymi w Windows (WIC), bez dodatkowych bibliotek. WebP, HEIF czy AVIF
/// dekodują się, jeśli Windows ma odpowiedni kodek (WebP jest w Windows 10 1809+ i 11); w przeciwnym razie zdjęcie
/// jest pomijane i logowane.
/// </summary>
internal sealed class WicImageConverter(IAppLog log) : IImageConverter
{
    private const uint GenericRead = 0x80000000;

    public bool TryConvertToJpeg(string sourcePath, string destinationPath)
    {
        IWICImagingFactory? factory = null;
        IWICBitmapDecoder? decoder = null;
        IWICBitmapSource? frame = null;
        IWICFormatConverter? converter = null;
        IWICBitmapEncoder? encoder = null;
        IWICBitmapFrameEncode? frameEncode = null;
        var stream = IntPtr.Zero;
        try
        {
            factory = (IWICImagingFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(WicGuids.ClsidImagingFactory, throwOnError: true)!)!;
            decoder = factory.CreateDecoderFromFilename(sourcePath, IntPtr.Zero, GenericRead, WicDecodeOptions.MetadataCacheOnDemand);
            if (decoder.GetFrameCount() == 0)
            {
                return false;
            }

            frame = decoder.GetFrame(0);
            frame.GetSize(out var width, out var height);
            if (width == 0 || height == 0)
            {
                return false;
            }

            converter = factory.CreateFormatConverter();
            var bgr = WicGuids.PixelFormat24bppBgr;
            converter.Initialize(frame, ref bgr, WicBitmapDitherType.None, IntPtr.Zero, 0, WicBitmapPaletteType.Custom);

            Marshal.ThrowExceptionForHR(ShlwapiInterop.SHCreateStreamOnFileEx(
                destinationPath,
                ShlwapiInterop.StgmCreate | ShlwapiInterop.StgmWrite | ShlwapiInterop.StgmShareExclusive,
                ShlwapiInterop.FileAttributeNormal,
                create: true,
                IntPtr.Zero,
                out stream));

            var jpeg = WicGuids.ContainerFormatJpeg;
            encoder = factory.CreateEncoder(ref jpeg, IntPtr.Zero);
            encoder.Initialize(stream, WicBitmapEncoderCacheOption.NoCache);
            encoder.CreateNewFrame(out frameEncode, IntPtr.Zero);
            frameEncode.Initialize(IntPtr.Zero);
            frameEncode.SetSize(width, height);
            var format = bgr;
            frameEncode.SetPixelFormat(ref format);
            frameEncode.WriteSource((IWICBitmapSource)converter, IntPtr.Zero);
            frameEncode.Commit();
            encoder.Commit();
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            log.Warn($"Image cannot be converted to JPEG (no Windows codec for this format?): {ex.Message}");
            return false;
        }
        finally
        {
            Release(frameEncode);
            Release(encoder);
            if (stream != IntPtr.Zero)
            {
                Marshal.Release(stream);
            }

            Release(converter);
            Release(frame);
            Release(decoder);
            Release(factory);
        }
    }

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
        {
            Marshal.FinalReleaseComObject(com);
        }
    }
}
