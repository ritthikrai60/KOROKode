using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using KoroQrScanner.Models;
using OpenCvSharp;

namespace KoroQrScanner.Services;

/// <summary>
/// Enumerates Windows video capture devices via DirectShow COM in exact index order
/// and selects the primary physical webcam reliably across different machines.
/// </summary>
public static class CameraDiscoveryService
{
    private static readonly Guid ClsidSystemDeviceEnum = new("62BE5D10-60EB-11d0-BD3B-00A0C911CE86");
    private static readonly Guid ClsidVideoInputDeviceCategory = new("860BB310-5D01-11d0-BD3B-00A0C911CE86");

    private static readonly string[] VirtualCameraKeywords =
    [
        "obs",
        "virtual",
        "snap camera",
        "manycam",
        "droidcam",
        "iriun",
        "splitcam",
        "xsplit",
        "nvidia broadcast",
        "youcam",
        "logi capture",
        "camo",
        "epoccam",
        "vcam",
        "reincubate"
    ];

    private static readonly string[] IntegratedKeywords =
    [
        "integrated",
        "built-in",
        "internal",
        "facetime",
        "hd webcam",
        "ir camera",
        "hp truevision",
        "hp wide vision",
        "lenovo easycamera",
        "asus",
        "acer"
    ];

    public static IReadOnlyList<CameraDeviceInfo> EnumerateCameras()
    {
        var results = new List<CameraDeviceInfo>();

        Type? comType = Type.GetTypeFromCLSID(ClsidSystemDeviceEnum);
        if (comType is null)
        {
            return results;
        }

        object? devEnumObj = null;
        IEnumMoniker? enumMoniker = null;

        try
        {
            devEnumObj = Activator.CreateInstance(comType);
            if (devEnumObj is not ICreateDevEnum devEnum)
            {
                return results;
            }

            Guid category = ClsidVideoInputDeviceCategory;
            int hr = devEnum.CreateClassEnumerator(ref category, out enumMoniker, 0);
            if (hr != 0 || enumMoniker is null)
            {
                return results;
            }

            var monikers = new IMoniker[1];
            int index = 0;
            while (enumMoniker.Next(1, monikers, IntPtr.Zero) == 0 && monikers[0] is not null)
            {
                IMoniker moniker = monikers[0];
                try
                {
                    string name = ReadProperty(moniker, "FriendlyName") ?? $"Camera #{index}";
                    string devicePath = ReadProperty(moniker, "DevicePath") ?? $"directshow://{index}/{name}";
                    results.Add(ClassifyCamera(index, name, devicePath));
                    index++;
                }
                finally
                {
                    Marshal.ReleaseComObject(moniker);
                    monikers[0] = null!;
                }
            }
        }
        catch
        {
            // Return whatever was enumerated safely.
        }
        finally
        {
            if (enumMoniker is not null)
            {
                Marshal.ReleaseComObject(enumMoniker);
            }
            if (devEnumObj is not null)
            {
                Marshal.ReleaseComObject(devEnumObj);
            }
        }

        return results;
    }

    public static CameraDeviceInfo ClassifyCamera(int index, string name, string devicePath)
    {
        string lowerName = name.ToLowerInvariant();
        string lowerPath = devicePath.ToLowerInvariant();

        bool isVirtual = VirtualCameraKeywords.Any(k => lowerName.Contains(k) || lowerPath.Contains(k));
        bool isIntegrated = !isVirtual && IntegratedKeywords.Any(k => lowerName.Contains(k));
        bool isUsb = !isVirtual && (lowerPath.Contains("usb#") || lowerPath.Contains("vid_") || lowerName.Contains("usb"));

        string deviceType;
        int priorityScore;

        if (isVirtual)
        {
            deviceType = "Virtual Camera";
            priorityScore = 10;
        }
        else if (isIntegrated)
        {
            deviceType = "Integrated";
            priorityScore = 100;
        }
        else if (isUsb)
        {
            deviceType = "USB Webcam";
            priorityScore = 90;
        }
        else
        {
            deviceType = "Video Device";
            priorityScore = 75;
        }

        return new CameraDeviceInfo
        {
            Index = index,
            Name = name,
            DevicePath = devicePath,
            DeviceType = deviceType,
            IsVirtual = isVirtual,
            PriorityScore = priorityScore
        };
    }

    /// <summary>
    /// Selects the preferred camera if still connected; otherwise selects the highest-priority
    /// physical camera (Integrated &gt; USB Webcam &gt; Video Device &gt; Virtual Camera fallback).
    /// </summary>
    public static CameraDeviceInfo? SelectPrimaryCamera(
        IReadOnlyList<CameraDeviceInfo> cameras,
        string? preferredDevicePath)
    {
        if (cameras.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(preferredDevicePath))
        {
            var preferred = cameras.FirstOrDefault(c =>
                string.Equals(c.DevicePath, preferredDevicePath, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null)
            {
                return preferred;
            }
        }

        return cameras
            .OrderByDescending(c => c.PriorityScore)
            .ThenBy(c => c.Index)
            .First();
    }

    /// <summary>
    /// Opens an OpenCvSharp VideoCapture for the given DirectShow camera index,
    /// falling back from DSHOW to MSMF and ANY if needed.
    /// </summary>
    public static VideoCapture? OpenCapture(int index)
    {
        VideoCaptureAPIs[] backends =
        [
            VideoCaptureAPIs.DSHOW,
            VideoCaptureAPIs.MSMF,
            VideoCaptureAPIs.ANY
        ];

        foreach (var api in backends)
        {
            var capture = new VideoCapture(index, api);
            if (capture.IsOpened())
            {
                capture.Set(VideoCaptureProperties.FrameWidth, 1280);
                capture.Set(VideoCaptureProperties.FrameHeight, 720);
                return capture;
            }
            capture.Dispose();
        }

        return null;
    }

    private static string? ReadProperty(IMoniker moniker, string propertyName)
    {
        object? bagObj = null;
        try
        {
            Guid bagId = typeof(IPropertyBag).GUID;
            moniker.BindToStorage(null!, null!, ref bagId, out bagObj);
            if (bagObj is IPropertyBag bag)
            {
                int hr = bag.Read(propertyName, out object? val, IntPtr.Zero);
                if (hr == 0 && val is string s && !string.IsNullOrWhiteSpace(s))
                {
                    return s.Trim();
                }
            }
        }
        catch
        {
            // Some virtual/driver monikers omit DevicePath.
        }
        finally
        {
            if (bagObj is not null)
            {
                Marshal.ReleaseComObject(bagObj);
            }
        }
        return null;
    }

    [ComImport]
    [Guid("29840822-5B84-11D0-BD3B-00A0C911CE86")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICreateDevEnum
    {
        [PreserveSig]
        int CreateClassEnumerator(
            [In] ref Guid pType,
            [Out] out IEnumMoniker? ppEnumMoniker,
            [In] int dwFlags);
    }

    [ComImport]
    [Guid("55272A00-42CB-11CE-8135-00AA004BB851")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyBag
    {
        [PreserveSig]
        int Read(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPropName,
            [Out, MarshalAs(UnmanagedType.Struct)] out object? pVar,
            [In] IntPtr pErrorLog);

        [PreserveSig]
        int Write(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPropName,
            [In, MarshalAs(UnmanagedType.Struct)] ref object pVar);
    }
}
