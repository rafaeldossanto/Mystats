using System.Globalization;
using System.Text;

namespace Mystats.Core.Payments;

/// <summary>How a bill is paid.</summary>
public enum PaymentMethod
{
    /// <summary>A Pix "copia e cola" code.</summary>
    Pix,

    /// <summary>The typed line of a boleto.</summary>
    Boleto,
}

/// <summary>A payment code the owner pasted, already checked against its own check digits.</summary>
/// <param name="Method">What kind of code it is.</param>
/// <param name="Text">The code, as the provider takes it. Never log it: it carries an amount and who receives it.</param>
public sealed record PaymentCode(PaymentMethod Method, string Text)
{
    /// <summary>Only the kind: a log line or an interpolation cannot leak the code.</summary>
    public override string ToString() => Method.ToString();
}

/// <summary>
/// Reads a pasted payment code. The check digits catch a code cut short or changed on the way before anything is asked of the
/// provider. Pure rules, no clock and no network.
/// </summary>
public static class PaymentCodes
{
    private const int BoletoLength = 47;
    private const int UtilityLength = 48;

    /// <summary>The code in a text, or <c>null</c> with what is wrong with it, in Portuguese.</summary>
    public static PaymentCode? Read(string? text, out string problem)
    {
        problem = string.Empty;
        string code = string.Concat((text ?? string.Empty).Where(c => c is not ('\r' or '\n' or '\t'))).Trim();
        if (code.Length == 0)
        {
            problem = "Cole o código da fatura.";
            return null;
        }

        if (code.StartsWith("000201", StringComparison.Ordinal))
        {
            if (code.Contains("br.gov.bcb.pix", StringComparison.OrdinalIgnoreCase) && HasValidCrc(code))
            {
                return new PaymentCode(PaymentMethod.Pix, code);
            }

            problem = "Este Pix copia e cola veio incompleto ou alterado. Copie de novo no app do banco.";
            return null;
        }

        if (code.All(c => char.IsAsciiDigit(c) || c is ' ' or '.' or '-'))
        {
            string digits = string.Concat(code.Where(char.IsAsciiDigit));
            switch (digits.Length)
            {
                case BoletoLength when IsValidBoleto(digits):
                    return new PaymentCode(PaymentMethod.Boleto, digits);
                case BoletoLength:
                    problem = "A linha digitável não confere. Copie de novo no app do banco.";
                    return null;
                case UtilityLength:
                    problem = "Este boleto é de conta de consumo ou imposto. Aqui entram só faturas de cartão.";
                    return null;
            }
        }

        problem = "Isto não parece um Pix copia e cola nem a linha digitável de um boleto (47 números).";
        return null;
    }

    // The last field of a Pix code is a CRC-16 of everything before it, its own "6304" included.
    private static bool HasValidCrc(string code)
    {
        const int Digits = 4;
        if (code.Length < Digits * 2 || !code.AsSpan(code.Length - (Digits * 2), Digits).SequenceEqual("6304"))
        {
            return false;
        }

        int crc = 0xFFFF;
        foreach (byte value in Encoding.UTF8.GetBytes(code[..^Digits]))
        {
            crc ^= value << 8;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x1021) & 0xFFFF : (crc << 1) & 0xFFFF;
            }
        }

        return string.Equals(crc.ToString("X4", CultureInfo.InvariantCulture), code[^Digits..], StringComparison.OrdinalIgnoreCase);
    }

    // Three fields with a digit of their own, then the digit of the whole barcode, the due date and the amount.
    private static bool IsValidBoleto(string line)
    {
        string barcodeWithoutDigit = line[..4] + line[33..] + line[4..9] + line[10..20] + line[21..31];
        return Mod10(line[..9]) == line[9] && Mod10(line[10..20]) == line[20] && Mod10(line[21..31]) == line[31]
            && Mod11(barcodeWithoutDigit) == line[32];
    }

    private static char Mod10(string digits)
    {
        int sum = 0;
        for (int i = 0; i < digits.Length; i++)
        {
            int product = (digits[^(i + 1)] - '0') * (i % 2 == 0 ? 2 : 1);
            sum += (product / 10) + (product % 10);
        }

        return (char)('0' + ((10 - (sum % 10)) % 10));
    }

    private static char Mod11(string digits)
    {
        int sum = 0;
        for (int i = 0; i < digits.Length; i++)
        {
            sum += (digits[^(i + 1)] - '0') * ((i % 8) + 2);
        }

        int digit = 11 - (sum % 11);
        return (char)('0' + (digit is 0 or 10 or 11 ? 1 : digit));
    }
}
