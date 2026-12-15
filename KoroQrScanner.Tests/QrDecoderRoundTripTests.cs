using KoroQrScanner.Services;
using OpenCvSharp;
using Xunit;
using ZXing;
using ZXing.Common;

namespace KoroQrScanner.Tests;

public class QrDecoderRoundTripTests
{
    [Fact]
    public void DecodeFrame_GeneratedThaiBankSlipQr_DecodesAndParsesAccurately()
    {
        string subTlv = "000600000101030040215SLIP20261215001";
        string slipPayload = $"00{subTlv.Length:D2}{subTlv}5102TH9104ABCD";

        using var mat = RenderBarcodeToBgrMat(slipPayload, BarcodeFormat.QR_CODE, 360, 360);
        var decoder = new QrDecoderService();

        var decoded = decoder.DecodeFrame(mat);

        Assert.NotNull(decoded);
        Assert.Equal("QR_CODE", decoded!.Format);
        Assert.Equal(slipPayload, decoded.Text);

        var parsed = CodeParserService.Parse(decoded.Text, decoded.Format);
        Assert.Equal("ThaiBankSlip", parsed.CodeType);
        Assert.Equal("KBANK", parsed.Fields["bank_short"]);
        Assert.Equal("SLIP20261215001", parsed.Fields["trans_ref"]);
    }

    [Fact]
    public void DecodeFrame_GeneratedCode128Barcode_DecodesAccurately()
    {
        const string code128Text = "INV-2026-00089";
        using var mat = RenderBarcodeToBgrMat(code128Text, BarcodeFormat.CODE_128, 420, 140);
        var decoder = new QrDecoderService();

        var decoded = decoder.DecodeFrame(mat);

        Assert.NotNull(decoded);
        Assert.Equal("CODE_128", decoded!.Format);
        Assert.Equal(code128Text, decoded.Text);
    }

    private static Mat RenderBarcodeToBgrMat(string content, BarcodeFormat format, int width, int height)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = format,
            Options = new EncodingOptions
            {
                Width = width,
                Height = height,
                Margin = 16
            }
        };

        var pixelData = writer.Write(content);
        // PixelData.Pixels is BGRA32 (4 bytes per pixel)
        using var bgra = Mat.FromPixelData(pixelData.Height, pixelData.Width, MatType.CV_8UC4, pixelData.Pixels);
        var bgr = new Mat();
        Cv2.CvtColor(bgra, bgr, ColorConversionCodes.BGRA2BGR);
        return bgr;
    }
}
