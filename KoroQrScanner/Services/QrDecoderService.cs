using System.Runtime.InteropServices;
using OpenCvSharp;
using ZXing;
using ZXing.Common;

namespace KoroQrScanner.Services;

public sealed record DecodedBarcode(string Text, string Format);

/// <summary>
/// Wraps ZXing.Net BarcodeReaderGeneric with multi-pass OpenCV preprocessing
/// for reliable QR &amp; barcode reading from webcam frames (including phone screens).
/// </summary>
public sealed class QrDecoderService
{
    private readonly BarcodeReaderGeneric _reader;
    private int _frameCounter;

    public QrDecoderService()
    {
        _reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions
            {
                TryHarder = true,
                TryInverted = true,
                PureBarcode = false,
                PossibleFormats =
                [
                    BarcodeFormat.QR_CODE,
                    BarcodeFormat.CODE_128,
                    BarcodeFormat.CODE_39,
                    BarcodeFormat.EAN_13,
                    BarcodeFormat.EAN_8,
                    BarcodeFormat.UPC_A,
                    BarcodeFormat.ITF,
                    BarcodeFormat.PDF_417,
                    BarcodeFormat.DATA_MATRIX,
                    BarcodeFormat.AZTEC
                ]
            }
        };
    }

    public DecodedBarcode? DecodeFrame(Mat bgrFrame, bool allowEnhancedPass = true)
    {
        if (bgrFrame.Empty())
        {
            return null;
        }

        _frameCounter++;

        // Pass 1: Raw BGR24 frame (fast path)
        var rawResult = DecodeBgrMat(bgrFrame);
        if (rawResult is not null)
        {
            return rawResult;
        }

        if (!allowEnhancedPass || (_frameCounter % 2 != 0))
        {
            return null;
        }

        // Pass 2: Grayscale + CLAHE contrast enhancement for glare/low-contrast slips
        using var gray = new Mat();
        Cv2.CvtColor(bgrFrame, gray, ColorConversionCodes.BGR2GRAY);

        using var clahe = Cv2.CreateCLAHE(clipLimit: 2.5, tileGridSize: new OpenCvSharp.Size(8, 8));
        using var enhanced = new Mat();
        clahe.Apply(gray, enhanced);

        using var enhancedBgr = new Mat();
        Cv2.CvtColor(enhanced, enhancedBgr, ColorConversionCodes.GRAY2BGR);

        return DecodeBgrMat(enhancedBgr);
    }

    private DecodedBarcode? DecodeBgrMat(Mat bgrMat)
    {
        using Mat contiguous = bgrMat.IsContinuous() ? bgrMat.Clone() : bgrMat.Clone();
        int width = contiguous.Width;
        int height = contiguous.Height;
        int byteCount = width * height * 3;
        byte[] buffer = new byte[byteCount];
        Marshal.Copy(contiguous.Data, buffer, 0, byteCount);

        var luminance = new RGBLuminanceSource(buffer, width, height, RGBLuminanceSource.BitmapFormat.BGR24);
        Result? result = _reader.Decode(luminance);
        if (result is null || string.IsNullOrWhiteSpace(result.Text))
        {
            return null;
        }

        return new DecodedBarcode(result.Text, result.BarcodeFormat.ToString());
    }
}
