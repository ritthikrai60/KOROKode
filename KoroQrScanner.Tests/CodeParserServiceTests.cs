using KoroQrScanner.Services;
using Xunit;

namespace KoroQrScanner.Tests;

public class CodeParserServiceTests
{
    [Theory]
    [InlineData("004", "KBANK", "ธนาคารกสิกรไทย", "202612150000123456")]
    [InlineData("014", "SCB", "ธนาคารไทยพาณิชย์", "20261215SCB9876543")]
    [InlineData("002", "BBL", "ธนาคารกรุงเทพ", "20261215BBL1122334")]
    [InlineData("006", "KTB", "ธนาคารกรุงไทย", "20261215KTB5566778")]
    public void Parse_ThaiBankSlipMiniQr_ExtractsBankAndReference(
        string bankCode,
        string expectedShort,
        string expectedThaiName,
        string transRef)
    {
        string subTlv = $"000600000101{bankCode.Length:D2}{bankCode}02{transRef.Length:D2}{transRef}";
        string payload = $"00{subTlv.Length:D2}{subTlv}5102TH9104ABCD";

        var result = CodeParserService.Parse(payload, "QR_CODE");

        Assert.Equal("ThaiBankSlip", result.CodeType);
        Assert.Equal(bankCode, result.Fields["bank_code"]);
        Assert.Equal(expectedShort, result.Fields["bank_short"]);
        Assert.Equal(expectedThaiName, result.Fields["bank_name"]);
        Assert.Equal(transRef, result.Fields["trans_ref"]);
        Assert.Equal("TH", result.Fields["country"]);
    }

    [Fact]
    public void Parse_PromptPayTag29WithAmount_ExtractsPhoneAndAmount()
    {
        string tag29 = "0016A00000067701011101130066812345678";
        string payload = $"00020101021229{tag29.Length:D2}{tag29}53037645406125.505802TH6304ABCD";

        var result = CodeParserService.Parse(payload, "QR_CODE");

        Assert.Equal("PromptPayQR", result.CodeType);
        Assert.Equal("0066812345678", result.Fields["promptpay_id"]);
        Assert.Equal("125.50", result.Fields["amount"]);
    }

    [Fact]
    public void Parse_PromptPayTag30BillPayment_ExtractsBillerAndRefs()
    {
        string tag30 = "0016A00000067701011201150107537000882000208INV001230304REF2";
        string payload = $"00020101021130{tag30.Length:D2}{tag30}5303764540550.005802TH63041234";

        var result = CodeParserService.Parse(payload, "QR_CODE");

        Assert.Equal("PromptPayQR", result.CodeType);
        Assert.Equal("010753700088200", result.Fields["promptpay_id"]);
        Assert.Equal("INV00123", result.Fields["ref1"]);
        Assert.Equal("REF2", result.Fields["ref2"]);
        Assert.Equal("50.00", result.Fields["amount"]);
    }

    [Fact]
    public void Parse_ThaiBillPaymentBarcode_ExtractsTaxIdRefsAndAmount()
    {
        string payload = "|010753700088200\r1234567890\r987654\r15000";

        var result = CodeParserService.Parse(payload, "CODE_128");

        Assert.Equal("ThaiBillPayment", result.CodeType);
        Assert.Equal("010753700088200"[..13], result.Fields["tax_id"]);
        Assert.Equal("00", result.Fields["suffix"]);
        Assert.Equal("1234567890", result.Fields["ref1"]);
        Assert.Equal("987654", result.Fields["ref2"]);
        Assert.Equal("150.00", result.Fields["amount"]);
    }

    [Fact]
    public void Parse_GenericUrl_PopulatesUrlHost()
    {
        var result = CodeParserService.Parse("https://example.com/verify?id=42", "QR_CODE");

        Assert.Equal("Generic", result.CodeType);
        Assert.Equal("example.com", result.Fields["url_host"]);
        Assert.Equal("https://example.com/verify?id=42", result.Fields["raw"]);
    }

    [Fact]
    public void FormatTemplate_ProducesOrderedTextKeyAndDelaySteps()
    {
        string subTlv = "000600000101030040210TX99887766";
        string payload = $"00{subTlv.Length:D2}{subTlv}5102TH9104ABCD";
        var parsed = CodeParserService.Parse(payload, "QR_CODE");

        var steps = CodeParserService.FormatTemplate("{bank_short}{TAB}{trans_ref}{DELAY:50}{ENTER}", parsed);

        Assert.Equal(5, steps.Count);
        Assert.Equal(OutputStepKind.Text, steps[0].Kind);
        Assert.Equal("KBANK", steps[0].Text);
        Assert.Equal(OutputStepKind.Key, steps[1].Kind);
        Assert.Equal(Keys.Tab, steps[1].Key);
        Assert.Equal(OutputStepKind.Text, steps[2].Kind);
        Assert.Equal("TX99887766", steps[2].Text);
        Assert.Equal(OutputStepKind.Delay, steps[3].Kind);
        Assert.Equal(50, steps[3].DelayMs);
        Assert.Equal(OutputStepKind.Key, steps[4].Kind);
        Assert.Equal(Keys.Return, steps[4].Key);
    }
}
