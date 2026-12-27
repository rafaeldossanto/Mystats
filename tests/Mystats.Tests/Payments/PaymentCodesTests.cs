using Mystats.Core.Payments;

namespace Mystats.Tests.Payments;

public class PaymentCodesTests
{
    [Fact]
    public void A_pix_code_is_taken_as_it_is_and_line_breaks_of_the_paste_are_dropped()
    {
        string pasted = "  " + SampleCodes.Pix[..40] + "\r\n" + SampleCodes.Pix[40..] + "\n";

        Assert.Equal(new PaymentCode(PaymentMethod.Pix, SampleCodes.Pix), PaymentCodes.Read(pasted, out string problem));
        Assert.Empty(problem);
    }

    [Theory]
    [InlineData(SampleCodes.Boleto, "03399777792990000000004751101017181510000002990")]
    [InlineData("23793369089519200016448005645600411990000034130", "23793369089519200016448005645600411990000034130")]
    public void A_boleto_line_is_taken_with_or_without_its_marks(string line, string digits)
    {
        Assert.Equal(new PaymentCode(PaymentMethod.Boleto, digits), PaymentCodes.Read(line, out _));
    }

    [Theory]
    [InlineData(null, "Cole o código")]
    [InlineData("  \n", "Cole o código")]
    [InlineData("https://example.com/fatura", "não parece")]
    [InlineData("1234", "não parece")]
    [InlineData("836600000010843013800741190025511000106018131234", "conta de consumo")]
    [InlineData("000201010212", "incompleto")]
    public void Anything_else_says_what_is_wrong(string? text, string expected)
    {
        Assert.Null(PaymentCodes.Read(text, out string problem));
        Assert.Contains(expected, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void One_changed_character_is_caught()
    {
        for (int i = 6; i < SampleCodes.Pix.Length; i++)
        {
            char[] changed = SampleCodes.Pix.ToCharArray();
            changed[i] = changed[i] == '7' ? '8' : '7';
            Assert.Null(PaymentCodes.Read(new string(changed), out _));
        }

        // A line whose general digit is not 1: that one stands for three remainders, so it lets some changes through, and there
        // the provider and the owner, who sees the amount, are what is left.
        const string line = "23793369089519200016448005645600411990000034130";
        Assert.NotNull(PaymentCodes.Read(line, out _));
        for (int i = 0; i < line.Length; i++)
        {
            char[] changed = line.ToCharArray();
            changed[i] = changed[i] == '9' ? '0' : (char)(changed[i] + 1);
            Assert.Null(PaymentCodes.Read(new string(changed), out _));
        }
    }

    [Fact]
    public void A_code_never_shows_itself()
    {
        Assert.Equal("Pix", PaymentCodes.Read(SampleCodes.Pix, out _)!.ToString());
    }
}
