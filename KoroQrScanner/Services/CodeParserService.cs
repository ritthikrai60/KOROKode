using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using KoroQrScanner.Models;

namespace KoroQrScanner.Services;

public enum OutputStepKind
{
    Text,
    Key,
    Delay
}

public sealed record OutputStep(OutputStepKind Kind, string? Text = null, Keys Key = Keys.None, int DelayMs = 0);

/// <summary>
/// Parses decoded QR/barcode payloads into structured fields based on format
/// (Thai Bank Slip MiniQR, PromptPay/EMVCo QR, Thai Bill Payment, or Generic)
/// and formats user-defined auto-type templates.
/// </summary>
public static partial class CodeParserService
{
    private static readonly Dictionary<string, (string ShortName, string ThaiName)> ThaiBanks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["002"] = ("BBL", "ธนาคารกรุงเทพ"),
        ["004"] = ("KBANK", "ธนาคารกสิกรไทย"),
        ["006"] = ("KTB", "ธนาคารกรุงไทย"),
        ["011"] = ("TTB", "ธนาคารทหารไทยธนชาต"),
        ["014"] = ("SCB", "ธนาคารไทยพาณิชย์"),
        ["017"] = ("CITI", "ซิตี้แบงก์"),
        ["020"] = ("SCBT", "สแตนดาร์ดชาร์เตอร์ด"),
        ["022"] = ("CIMB", "ธนาคารซีไอเอ็มบี ไทย"),
        ["024"] = ("UOB", "ธนาคารยูโอบี"),
        ["025"] = ("BAY", "ธนาคารกรุงศรีอยุธยา"),
        ["030"] = ("GSB", "ธนาคารออมสิน"),
        ["033"] = ("GHB", "ธนาคารอาคารสงเคราะห์"),
        ["034"] = ("BAAC", "ธ.ก.ส."),
        ["066"] = ("IBANK", "ธนาคารอิสลามแห่งประเทศไทย"),
        ["067"] = ("TISCO", "ธนาคารทิสโก้"),
        ["069"] = ("KKP", "ธนาคารเกียรตินาคินภัทร"),
        ["070"] = ("ICBC", "ธนาคารไอซีบีซี (ไทย)"),
        ["071"] = ("TCRB", "ธนาคารไทยเครดิต"),
        ["073"] = ("LHBANK", "ธนาคารแลนด์ แอนด์ เฮ้าส์")
    };

    public static ParsedCodeResult Parse(string rawText, string barcodeFormat = "QR_CODE")
    {
        string trimmed = (rawText ?? string.Empty).Trim();
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["raw"] = trimmed,
            ["format"] = barcodeFormat,
            ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ["date"] = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["time"] = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
        };

        // 1. Thai Bill Payment Barcode / QR (starts with '|')
        if (trimmed.StartsWith('|'))
        {
            return ParseThaiBillPayment(trimmed, barcodeFormat, fields);
        }

        // 2. EMVCo / TLV-based QR (Thai Bank Slip MiniQR or PromptPay/Merchant QR)
        if (TryParseTlv(trimmed, out var topTlv) && topTlv.Count > 0)
        {
            // Thai Bank Slip MiniQR: Tag 00 contains nested TLV with subtag 00="000001", 01=bankCode, 02=transRef
            if (topTlv.TryGetValue("00", out var tag00) &&
                TryParseTlv(tag00, out var slipSub) &&
                slipSub.TryGetValue("00", out var aid) &&
                aid == "000001" &&
                slipSub.ContainsKey("01") &&
                slipSub.ContainsKey("02"))
            {
                return BuildThaiBankSlipResult(trimmed, barcodeFormat, fields, topTlv, slipSub);
            }

            // PromptPay / EMVCo Merchant QR: starts with 000201
            if (topTlv.TryGetValue("00", out var payloadIndicator) && payloadIndicator == "01")
            {
                return BuildPromptPayResult(trimmed, barcodeFormat, fields, topTlv);
            }
        }

        // 3. Generic QR or 1D Barcode
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            fields["url_host"] = uri.Host;
        }

        fields["type"] = "Generic";
        string shortPreview = trimmed.Length > 48 ? trimmed[..48] + "..." : trimmed;

        return new ParsedCodeResult
        {
            CodeType = "Generic",
            BarcodeFormat = barcodeFormat,
            RawText = trimmed,
            Fields = fields,
            UniqueKey = trimmed,
            Summary = $"{barcodeFormat}: {shortPreview}"
        };
    }

    private static ParsedCodeResult BuildThaiBankSlipResult(
        string raw,
        string barcodeFormat,
        Dictionary<string, string> fields,
        Dictionary<string, string> topTlv,
        Dictionary<string, string> slipSub)
    {
        string bankCode = slipSub.GetValueOrDefault("01", string.Empty);
        string transRef = slipSub.GetValueOrDefault("02", string.Empty);
        string countryCode = topTlv.GetValueOrDefault("51", "TH");
        string crc = topTlv.GetValueOrDefault("91", string.Empty);

        var (shortName, thaiName) = ThaiBanks.TryGetValue(bankCode, out var mapped)
            ? mapped
            : (bankCode, $"Bank {bankCode}");

        fields["type"] = "ThaiBankSlip";
        fields["bank_code"] = bankCode;
        fields["bank_short"] = shortName;
        fields["bank_name"] = thaiName;
        fields["trans_ref"] = transRef;
        fields["country"] = countryCode;
        fields["crc"] = crc;
        fields["crc_valid"] = ValidateCrc16IfPresent(raw, "91") ? "true" : "false";

        return new ParsedCodeResult
        {
            CodeType = "ThaiBankSlip",
            BarcodeFormat = barcodeFormat,
            RawText = raw,
            Fields = fields,
            UniqueKey = $"SLIP:{bankCode}:{transRef}",
            Summary = $"Slip {shortName} ({bankCode}) | Ref: {transRef}"
        };
    }

    private static ParsedCodeResult BuildPromptPayResult(
        string raw,
        string barcodeFormat,
        Dictionary<string, string> fields,
        Dictionary<string, string> topTlv)
    {
        string amount = topTlv.GetValueOrDefault("54", string.Empty);
        string currency = topTlv.GetValueOrDefault("53", "764");
        string merchantName = topTlv.GetValueOrDefault("59", string.Empty);
        string merchantCity = topTlv.GetValueOrDefault("60", string.Empty);
        string promptPayId = string.Empty;
        string ref1 = string.Empty;
        string ref2 = string.Empty;

        if (topTlv.TryGetValue("29", out var tag29) && TryParseTlv(tag29, out var ppSub))
        {
            promptPayId = ppSub.GetValueOrDefault("01", string.Empty);
            if (string.IsNullOrEmpty(promptPayId)) promptPayId = ppSub.GetValueOrDefault("02", string.Empty);
            if (string.IsNullOrEmpty(promptPayId)) promptPayId = ppSub.GetValueOrDefault("03", string.Empty);
            if (string.IsNullOrEmpty(promptPayId)) promptPayId = ppSub.GetValueOrDefault("04", string.Empty);
        }
        else if (topTlv.TryGetValue("30", out var tag30) && TryParseTlv(tag30, out var billSub))
        {
            promptPayId = billSub.GetValueOrDefault("01", string.Empty);
            ref1 = billSub.GetValueOrDefault("02", string.Empty);
            ref2 = billSub.GetValueOrDefault("03", string.Empty);
        }

        fields["type"] = "PromptPayQR";
        fields["promptpay_id"] = promptPayId;
        fields["amount"] = amount;
        fields["currency"] = currency;
        fields["merchant_name"] = merchantName;
        fields["merchant_city"] = merchantCity;
        fields["ref1"] = ref1;
        fields["ref2"] = ref2;
        fields["crc_valid"] = ValidateCrc16IfPresent(raw, "63") ? "true" : "false";

        string amountText = string.IsNullOrEmpty(amount) ? "No amount" : $"{amount} THB";
        return new ParsedCodeResult
        {
            CodeType = "PromptPayQR",
            BarcodeFormat = barcodeFormat,
            RawText = raw,
            Fields = fields,
            UniqueKey = $"PP:{promptPayId}:{ref1}:{amount}",
            Summary = $"PromptPay: {promptPayId} | {amountText}"
        };
    }

    private static ParsedCodeResult ParseThaiBillPayment(
        string raw,
        string barcodeFormat,
        Dictionary<string, string> fields)
    {
        // Standard BOT Bill Payment format: |<13-digit TaxID><2-digit Suffix>\r<Ref1>\r<Ref2>\r<AmountInSatang>
        string body = raw[1..];
        string[] lines = body.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);

        string billerFull = lines.Length > 0 ? lines[0].Trim() : string.Empty;
        string taxId = billerFull.Length >= 13 ? billerFull[..13] : billerFull;
        string suffix = billerFull.Length > 13 ? billerFull[13..] : string.Empty;
        string ref1 = lines.Length > 1 ? lines[1].Trim() : string.Empty;
        string ref2 = lines.Length > 2 ? lines[2].Trim() : string.Empty;
        string rawAmount = lines.Length > 3 ? lines[3].Trim() : string.Empty;

        string formattedAmount = string.Empty;
        if (long.TryParse(rawAmount, NumberStyles.Integer, CultureInfo.InvariantCulture, out long satang) && satang > 0)
        {
            formattedAmount = (satang / 100.0m).ToString("0.00", CultureInfo.InvariantCulture);
        }

        fields["type"] = "ThaiBillPayment";
        fields["tax_id"] = taxId;
        fields["suffix"] = suffix;
        fields["ref1"] = ref1;
        fields["ref2"] = ref2;
        fields["amount"] = formattedAmount;

        string amountText = string.IsNullOrEmpty(formattedAmount) ? "No amount" : $"{formattedAmount} THB";
        return new ParsedCodeResult
        {
            CodeType = "ThaiBillPayment",
            BarcodeFormat = barcodeFormat,
            RawText = raw,
            Fields = fields,
            UniqueKey = $"BILL:{taxId}:{ref1}:{ref2}",
            Summary = $"Bill Payment: {taxId} | Ref1: {ref1} | {amountText}"
        };
    }

    public static bool TryParseTlv(string payload, out Dictionary<string, string> tags)
    {
        tags = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(payload) || payload.Length < 4)
        {
            return false;
        }

        int pos = 0;
        while (pos < payload.Length)
        {
            if (pos + 4 > payload.Length)
            {
                return false;
            }

            string tag = payload.Substring(pos, 2);
            if (!char.IsDigit(tag[0]) || !char.IsDigit(tag[1]))
            {
                return false;
            }

            string lenStr = payload.Substring(pos + 2, 2);
            if (!int.TryParse(lenStr, NumberStyles.None, CultureInfo.InvariantCulture, out int len) || len < 0)
            {
                return false;
            }

            pos += 4;
            if (pos + len > payload.Length)
            {
                return false;
            }

            string value = payload.Substring(pos, len);
            tags[tag] = value;
            pos += len;
        }

        return tags.Count > 0;
    }

    public static bool ValidateCrc16IfPresent(string payload, string crcTag)
    {
        string marker = crcTag + "04";
        int idx = payload.LastIndexOf(marker, StringComparison.Ordinal);
        if (idx < 0 || idx + 8 != payload.Length)
        {
            return false;
        }

        string dataForCrc = payload[..(idx + 4)];
        string expected = payload[(idx + 4)..];
        ushort computed = ComputeCrc16Ccitt(Encoding.ASCII.GetBytes(dataForCrc));
        return string.Equals(computed.ToString("X4", CultureInfo.InvariantCulture), expected, StringComparison.OrdinalIgnoreCase);
    }

    public static ushort ComputeCrc16Ccitt(byte[] bytes)
    {
        ushort crc = 0xFFFF;
        foreach (byte b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0
                    ? (ushort)((crc << 1) ^ 0x1021)
                    : (ushort)(crc << 1);
            }
        }
        return crc;
    }

    /// <summary>
    /// Converts a template such as "{bank_name}{TAB}{trans_ref}{ENTER}" into ordered OutputSteps.
    /// </summary>
    public static List<OutputStep> FormatTemplate(string template, ParsedCodeResult result)
    {
        var steps = new List<OutputStep>();
        if (string.IsNullOrEmpty(template))
        {
            return steps;
        }

        var matches = TokenRegex().Matches(template);
        int lastIndex = 0;
        var textBuffer = new StringBuilder();

        void FlushText()
        {
            if (textBuffer.Length > 0)
            {
                steps.Add(new OutputStep(OutputStepKind.Text, Text: textBuffer.ToString()));
                textBuffer.Clear();
            }
        }

        foreach (Match match in matches)
        {
            if (match.Index > lastIndex)
            {
                textBuffer.Append(template, lastIndex, match.Index - lastIndex);
            }

            string token = match.Groups[1].Value.Trim();
            string upper = token.ToUpperInvariant();

            if (upper == "TAB")
            {
                FlushText();
                steps.Add(new OutputStep(OutputStepKind.Key, Key: Keys.Tab));
            }
            else if (upper == "ENTER" || upper == "RETURN")
            {
                FlushText();
                steps.Add(new OutputStep(OutputStepKind.Key, Key: Keys.Return));
            }
            else if (upper == "ESC" || upper == "ESCAPE")
            {
                FlushText();
                steps.Add(new OutputStep(OutputStepKind.Key, Key: Keys.Escape));
            }
            else if (upper == "SPACE")
            {
                FlushText();
                steps.Add(new OutputStep(OutputStepKind.Key, Key: Keys.Space));
            }
            else if (upper.StartsWith("DELAY:", StringComparison.Ordinal) &&
                     int.TryParse(upper[6..], out int ms) && ms > 0)
            {
                FlushText();
                steps.Add(new OutputStep(OutputStepKind.Delay, DelayMs: Math.Clamp(ms, 10, 5000)));
            }
            else if (result.Fields.TryGetValue(token, out var fieldVal))
            {
                textBuffer.Append(fieldVal);
            }
            // Unknown placeholders resolve to empty string so no broken "{foo}" gets typed.

            lastIndex = match.Index + match.Length;
        }

        if (lastIndex < template.Length)
        {
            textBuffer.Append(template, lastIndex, template.Length - lastIndex);
        }

        FlushText();
        return steps;
    }

    public static string FormatTemplatePreviewText(string template, ParsedCodeResult result)
    {
        var steps = FormatTemplate(template, result);
        var sb = new StringBuilder();
        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case OutputStepKind.Text:
                    sb.Append(step.Text);
                    break;
                case OutputStepKind.Key:
                    sb.Append($"[{step.Key}]");
                    break;
                case OutputStepKind.Delay:
                    sb.Append($"[WAIT {step.DelayMs}ms]");
                    break;
            }
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"\{([^}]+)\}")]
    private static partial Regex TokenRegex();
}
