using System;
using System.Linq;
using BolaoBigode.Services.Extrato;

namespace BolaoBigode.Tests;

/// <summary>
/// Texto no formato que o OCR devolve para o "Extrato por período" da CAIXA,
/// com os ruídos observados na prática. Nomes e valores fictícios.
/// </summary>
public class ExtratoCaixaParserTests
{
    private static readonly string[] Extrato =
    {
        "CAI Xa HPESSOAL",
        "Extrato por período",
        "Cliente FULANO DE TAL",
        "Período dos lançamentos 10/11/2026 até 28/11/2026",
        "SALDO ANTERIOR R$492,91 C",
        "Lançamentos Nr. Doc Histórico/Complemento Favorecido CPF/CNPJ Valor Saldo",
        "27/11/2026 - 00:00:00 000000 SALDO DIA 0,00 € 230,83 €",
        "27/11/2026 - 20:27:47 272027 CRED PIX CHAVE Ana Exemplo da Sil + 111.222%%% 50,00 C 230,83 C",
        "27/11/2026 - 14:14:06 271414 PIX RECEBIDO DADOS CONTA Bruno Teste *k D11.333%%% 30,00 C 180,83 €C",
        "27/11/2026 - 11:30:48 271130 CRED PIX CHAVE Carla Modelo Souza ek 444.555%%% 10,00 C 150,83 C",
        "25/11/2026 - 00:00:00 000000 SALDO DIA 0,00 C 140,83 C",
        "25/11/2026 - 07:33:13 250733 CRED PIX CHAVE Diego Ficticio + 666.777%* 10,00 C 140,83 €",
        "24/11/2026 - 12:00:00 241200 CRED PIX CHAVE Diego Ficticio + 666.777%* 10,00 C 130,83 C",
        "24/11/2026 - 09:34:55 240934 DEB PIX CHAVE Fulano De Tal D + 888.999%* 145,00 D 120,83 €",
        "21/11/2026 - 13:37:15 211337 DEB PIX QR COD EST Loja Exemplo **123.456/0*%* 44,80 D 265,83 C",
        "15/11/2026 - 18:04:55 151804 DEB PIX QR COD DIN Instituicao d **654.321/0%* 18228D 310,63 C",
        "Alô CAIXA: 4004 0104 (Capitais e Regiões Metropolitanas)"
    };

    private static ExtratoLido Ler() => ExtratoCaixaParser.Interpretar(Extrato);

    [Fact]
    public void Le_cabecalho_e_saldo_anterior()
    {
        var extrato = Ler();

        Assert.Equal("FULANO DE TAL", extrato.Cliente);
        Assert.Equal("10/11/2026 até 28/11/2026", extrato.Periodo);
        Assert.Equal(492.91m, extrato.SaldoAnterior);
        Assert.Empty(extrato.LinhasNaoReconhecidas);
        Assert.Equal(10, extrato.Lancamentos.Count);
    }

    [Fact]
    public void Separa_somente_os_pix_recebidos()
    {
        var pix = Ler().PixRecebidos.ToList();

        Assert.Equal(5, pix.Count);
        Assert.Equal(110m, pix.Sum(p => p.Valor));
        Assert.All(pix, p => Assert.True(p.Credito));
        Assert.DoesNotContain(pix, p => p.Historico.StartsWith("DEB") || p.Historico == "SALDO DIA");
    }

    [Fact]
    public void Le_data_documento_historico_e_valor()
    {
        var primeiro = Ler().PixRecebidos.First();

        Assert.Equal(new DateTime(2026, 11, 27, 20, 27, 47), primeiro.DataHora);
        Assert.Equal("272027", primeiro.Documento);
        Assert.Equal("CRED PIX CHAVE", primeiro.Historico);
        Assert.Equal(50m, primeiro.Valor);
    }

    [Theory]
    [InlineData("272027", "Ana Exemplo da Sil")]   // nome cortado em 18 caracteres
    [InlineData("271414", "Bruno Teste")]          // "*k" do CPF não entra no nome
    [InlineData("271130", "Carla Modelo Souza")]   // "ek" (asteriscos lidos como letras) é removido
    [InlineData("250733", "Diego Ficticio")]
    public void Separa_o_nome_do_ruido_do_cpf(string documento, string nome)
    {
        Assert.Equal(nome, Ler().Lancamentos.Single(l => l.Documento == documento).Nome);
    }

    [Fact]
    public void Reconhece_historico_de_pix_por_dados_da_conta()
    {
        Assert.Equal("PIX RECEBIDO DADOS CONTA", Ler().Lancamentos.Single(l => l.Documento == "271414").Historico);
    }

    [Fact]
    public void Recupera_valor_sem_virgula_e_confere_todos_pelo_saldo()
    {
        var extrato = Ler();

        Assert.Equal(182.28m, extrato.Lancamentos.Single(l => l.Documento == "151804").Valor);
        Assert.All(extrato.Lancamentos, l => Assert.True(l.SaldoConfere, $"Saldo não confere em {l.Documento}"));
    }

    [Fact]
    public void Valor_lido_errado_nao_confere_com_o_saldo()
    {
        // OCR leu 80,00 no lugar de 50,00.
        var linhas = Extrato.Select(l => l.Replace("+ 111.222%%% 50,00 C", "+ 111.222%%% 80,00 C")).ToArray();

        var pix = ExtratoCaixaParser.Interpretar(linhas).Lancamentos.Single(l => l.Documento == "272027");

        Assert.Equal(80m, pix.Valor);
        Assert.False(pix.SaldoConfere);
    }

    [Fact]
    public void Linha_com_data_ilegivel_e_informada()
    {
        var linhas = Extrato.Append("26/11/2026 - 10:00:00 ??? texto ilegível").ToArray();

        Assert.Single(ExtratoCaixaParser.Interpretar(linhas).LinhasNaoReconhecidas);
    }
}
