using KoroQrScanner.Models;
using KoroQrScanner.Services;
using Xunit;

namespace KoroQrScanner.Tests;

public class CameraDiscoveryServiceTests
{
    [Fact]
    public void SelectPrimaryCamera_PrefersPhysicalCameraOverVirtualCameras()
    {
        var cameras = new List<CameraDeviceInfo>
        {
            CameraDiscoveryService.ClassifyCamera(0, "OBS Virtual Camera", @"\\?\root#obs#0"),
            CameraDiscoveryService.ClassifyCamera(1, "DroidCam Source 3", @"\\?\root#droidcam#1"),
            CameraDiscoveryService.ClassifyCamera(2, "2M USB Camera", @"\\?\usb#vid_0a0a&pid_247c&mi_00#6&80783a3"),
        };

        var selected = CameraDiscoveryService.SelectPrimaryCamera(cameras, preferredDevicePath: null);

        Assert.NotNull(selected);
        Assert.Equal(2, selected!.Index);
        Assert.Equal("USB Webcam", selected.DeviceType);
        Assert.False(selected.IsVirtual);
    }

    [Fact]
    public void SelectPrimaryCamera_PrefersIntegratedOverUsbWhenNoPreferenceSet()
    {
        var cameras = new List<CameraDeviceInfo>
        {
            CameraDiscoveryService.ClassifyCamera(0, "2M USB Camera", @"\\?\usb#vid_0a0a&pid_247c"),
            CameraDiscoveryService.ClassifyCamera(1, "Integrated Webcam", @"\\?\usb#vid_0c45&pid_671e"),
        };

        var selected = CameraDiscoveryService.SelectPrimaryCamera(cameras, preferredDevicePath: null);

        Assert.NotNull(selected);
        Assert.Equal(1, selected!.Index);
        Assert.Equal("Integrated", selected.DeviceType);
    }

    [Fact]
    public void SelectPrimaryCamera_UsesPreferredDevicePathWhenConnected_AndFallsBackWhenDisconnected()
    {
        var usbCam = CameraDiscoveryService.ClassifyCamera(0, "2M USB Camera", @"\\?\usb#vid_0a0a&pid_247c");
        var obsCam = CameraDiscoveryService.ClassifyCamera(1, "OBS Virtual Camera", @"\\?\root#obs#0");

        var selectedPreferred = CameraDiscoveryService.SelectPrimaryCamera([usbCam, obsCam], obsCam.DevicePath);
        Assert.NotNull(selectedPreferred);
        Assert.Equal(obsCam.DevicePath, selectedPreferred!.DevicePath);

        // Simulate preferred camera unplugged -> falls back to physical USB camera
        var fallback = CameraDiscoveryService.SelectPrimaryCamera([usbCam], @"\\?\usb#vid_9999&pid_0001");
        Assert.NotNull(fallback);
        Assert.Equal(usbCam.DevicePath, fallback!.DevicePath);
    }
}
