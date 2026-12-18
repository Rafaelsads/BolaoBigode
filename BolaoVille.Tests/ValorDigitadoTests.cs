using BolaoVille.Domain;

namespace BolaoVille.Tests;

/// <summary>Valores em reais digitados nos formulários (PIX, avulso, prêmio, carteira).</summary>
public class ValorDigitadoTests
{
    [Theory]
    [InlineData("10,50", 10.50)]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("1234,5", 1234.5)]
    [InlineData("1.234", 1234)]           // ponto seguido de três dígitos é milhar
    [InlineData("230.000.000", 230000000)]
    [InlineData("10.50", 10.50)]          // ponto com dois dígitos é decimal (o pt-BR padrão leria 1050)
    [InlineData("10.5", 10.5)]
    [InlineData("0", 0)]
    [InlineData(" R$ 1.020,50 ", 1020.50)]
    [InlineData("r$10", 10)]
    [InlineData("-5,25", -5.25)]
    public void Le_o_valor_no_formato_brasileiro(string texto, double esperado)
    {
        Assert.True(ValorDigitado.TryLer(texto, out var valor));
        Assert.Equal((decimal)esperado, valor);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("1O,00")]                 // letra O no lugar do zero
    [InlineData("10,555")]                // mais de duas casas decimais
    [InlineData("1.2.3")]
    [InlineData("12.34.56")]
    [InlineData("1,234.56")]              // formato americano
    [InlineData("1.234.5")]
    [InlineData("10,")]
    [InlineData(",50")]
    [InlineData("10,5,0")]
    public void Recusa_valor_ambiguo_ou_invalido(string? texto)
    {
        Assert.False(ValorDigitado.TryLer(texto, out _));
    }

    [Fact]
    public void Padrao_html_aceita_e_recusa_o_mesmo_que_o_servidor()
    {
        var padrao = new System.Text.RegularExpressions.Regex("^(?:" + ValorDigitado.PadraoHtml + ")$");

        foreach (var valido in new[] { "10,50", "1.234,56", "10.50", "1.234", "R$ 5,00", "0" })
        {
            Assert.True(padrao.IsMatch(valido), valido);
            Assert.True(ValorDigitado.TryLer(valido, out _), valido);
        }

        foreach (var invalido in new[] { "1O,00", "10,555", "1.2.3", "1,234.56", "-5" })
        {
            Assert.False(padrao.IsMatch(invalido), invalido);
        }
    }
}
